using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text;
namespace TrueBench;
internal sealed class WorkstationGpuBench(string test, string unit, double target) : IBenchmark {
 public string Id => "gpu.workstation."+test;
 public const string Version="workstation-0.6.0";
 public const string PathVersion="pathtrace-0.6.1";
 public const string ViewportVersion="viewport-0.6.2.1";
 private bool IsViewport=>test.StartsWith("viewport_");
 private string ExpectedVersion=>IsViewport?ViewportVersion:test=="pathtrace"?PathVersion:Version;
 public static IBenchmark[] Suite()=>new IBenchmark[]{new WorkstationGpuBench("matrix","GFLOPS",10),new WorkstationGpuBench("image","MPixels/s",10),new WorkstationGpuBench("particle","MUpdates/s",10),new WorkstationGpuBench("read","GB/s",5),new WorkstationGpuBench("write","GB/s",5),new WorkstationGpuBench("copy","GB/s",5),new WorkstationGpuBench("pathtrace","MPaths/s",25),new WorkstationGpuBench("viewport_shaded","frames/s",8),new WorkstationGpuBench("viewport_wire","frames/s",6),new WorkstationGpuBench("viewport_edges","frames/s",6)};
 public async Task<Measurement> RunAsync(CancellationToken token){
  var exe=Path.Combine(AppContext.BaseDirectory,"Workstation","TrueBench-Workstation.exe");
  if(!File.Exists(exe))return new(Id,null,unit,"skipped",ExpectedVersion,"Native workstation executable missing; run Build.ps1.");
  var psi=new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,WorkingDirectory=Path.GetDirectoryName(exe)!};psi.ArgumentList.Add(test);
  string? preview=null;
  if(test=="pathtrace"||IsViewport){var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TrueBench","Previews");Directory.CreateDirectory(dir);preview=Path.Combine(dir,(IsViewport?test+"-":"PathTrace-")+Guid.NewGuid().ToString("N")+".bmp");psi.ArgumentList.Add(preview);}
  token.ThrowIfCancellationRequested();using var p=Process.Start(psi)??throw new InvalidOperationException("Cannot launch workstation test");
  var output=p.StandardOutput.ReadToEndAsync();var error=p.StandardError.ReadToEndAsync();
  try{await p.WaitForExitAsync(token);}catch(OperationCanceledException){await ProcessCleanup.StopAsync(p);throw;}
  var raw=await output;var stderr=await error;JsonDocument doc;
  try{doc=JsonDocument.Parse(raw);}catch(JsonException){return new(Id,null,unit,"failed",ExpectedVersion,$"Native runner exit {p.ExitCode}; malformed result: {raw[..Math.Min(raw.Length,500)]} {stderr[..Math.Min(stderr.Length,500)]}");}
  using(doc){var r=doc.RootElement;string S(string k)=>r.TryGetProperty(k,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()??"":"";double N(string k)=>r.TryGetProperty(k,out var v)&&v.ValueKind==JsonValueKind.Number&&v.TryGetDouble(out var d)?d:double.NaN;
   Measurement Fail(string why)=>new(Id,null,unit,"failed",ExpectedVersion,why,r.Clone());
   if(p.ExitCode==0&&S("status")=="unsupported")return new(Id,null,unit,"failed",ExpectedVersion,"Selected adapter rejected DX11; capability not independently confirmed for every adapter: "+S("error"),r.Clone());
   if(p.ExitCode!=0||S("status")!="completed")return Fail("Native runner: "+S("error"));
   if(S("version")!=ExpectedVersion||S("test")!=test||S("unit")!=unit||S("api")!=(IsViewport?"D3D11 vs_5_0 ps_5_0":"D3D11 cs_5_0")||S("gpu")=="")return Fail("Unexpected workload metadata");
   var secs=N("gpu_seconds");var count=N("dispatches_per_batch");var work=N("work_per_dispatch");var value=N("value");
   if(!double.IsFinite(secs)||secs<target-0.000001||!double.IsFinite(count)||count<1||count>64||!double.IsFinite(work)||work<=0||!double.IsFinite(value)||value<=0||!(N("verified_samples")>0)||!r.TryGetProperty("batch_seconds",out var batches)||batches.ValueKind!=JsonValueKind.Array||batches.GetArrayLength()==0)return Fail("Invalid measurement or missing verification");
   var times=batches.EnumerateArray().Select(x=>x.GetDouble()).ToArray();if(times.Any(x=>!double.IsFinite(x)||x<=0)||Math.Abs(times.Sum()-secs)>0.0001||Math.Abs(work*count*times.Length/secs-value)>Math.Max(0.00001,value*0.00001))return Fail("Inconsistent GPU timestamps or throughput");
   if(test=="pathtrace"&&(N("width")!=320||N("height")!=180||N("samples_per_pixel")!=4||N("max_bounces")!=5||N("verified_samples")!=172800||N("lit_pixels")<=576||!(N("mean_radiance")>0.001)||S("image_hash")==""||!r.TryGetProperty("repeat_verified",out var repeat)||repeat.ValueKind!=JsonValueKind.True||S("preview_version")!="preview-0.6.1.1"||N("preview_target_spp")!=512||!(N("preview_spp")>=4&&N("preview_spp")<=512&&N("preview_spp")%4==0)||!(N("preview_wall_seconds")>0)||!(N("preview_mean_radiance")>0)||preview==null||!File.Exists(preview)||new FileInfo(preview).Length!=172854))return Fail("Path tracing verification or preview failed");
   if(IsViewport){if(test=="viewport_edges"&&(!(N("overlay_changed_pixels")>=100)||!(N("overlay_preserved_pixels")>=9216)))return Fail("Viewport overlay verification failed");var tris=884736*(test=="viewport_edges"?2:1);if(N("width")!=1280||N("height")!=720||N("objects")!=288||N("camera_poses")!=24||times.Length%24!=0||count!=1||work!=1||N("triangles_per_frame")!=tris||N("ia_primitives")!=tris||N("ia_vertices")!=tris*3||N("draw_calls_per_frame")!=288*(test=="viewport_edges"?2:1)||!(N("vs_invocations")>0)||!(N("ps_invocations")>0)||!(N("non_background_pixels")>9216)||N("verified_samples")!=921600||preview==null||!File.Exists(preview)||new FileInfo(preview).Length!=2764854)return Fail("Viewport pipeline or preview verification failed");}
   var mean=times.Average();var cv=100*Math.Sqrt(times.Average(x=>(x-mean)*(x-mean)))/mean;
   return new(Id,value,unit,"measured",ExpectedVersion,$"{S("gpu")}; DX11 SM5; {secs:F2}s GPU time; {times.Length} batches; batch timing CV {cv:F1}%; {N("verified_samples"):N0} values verified; experimental{(test is "read" or "write" or "copy"?" effective buffer bandwidth (copy counts read + write)":IsViewport?$"; {N("triangles_per_frame"):N0} submitted triangles/frame; {preview}":test=="pathtrace"?$"; preview: {N("preview_spp"):F0} spp in {N("preview_wall_seconds"):F2}s; {preview}":"")}",r.Clone());
  }
 }
}
