using System.Diagnostics;
using System.IO;
using System.Text.Json;
namespace TrueBench;
internal sealed class UnrealGpuBench : IBenchmark {
 public string Id => "gpu.dx12.dxr";
 const string Version="electricdreams-0.5.6.2";
 public async Task<Measurement> RunAsync(CancellationToken token){
 var dir=Path.Combine(AppContext.BaseDirectory,"Graphics","DX12");
 var exe=Directory.Exists(dir)?Directory.GetFiles(dir,"*.exe",SearchOption.TopDirectoryOnly).FirstOrDefault(x=>Path.GetFileName(x).StartsWith("ElectricDreams",StringComparison.OrdinalIgnoreCase)):null;
 if(exe==null)return new(Id,null,"","skipped",Version,"Package Electric Dreams and copy the complete Windows export into Graphics\\DX12.");
 var folder=Path.Combine(Store.Folder,"GpuRuns",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
 var result=Path.Combine(folder,"result.json");var log=Path.Combine(folder,"unreal.log");
 var start=new ProcessStartInfo(exe){UseShellExecute=false,WorkingDirectory=dir};
 foreach(var arg in new[]{"/Game/Levels/PCG/ElectricDreams_PCGCloseRange","-truebench","-dx12","-ResX=1920","-ResY=1080","-windowed","-nosound","-unattended","-NoScreenMessages","-truebench-result="+result,"-abslog="+log})start.ArgumentList.Add(arg);
 token.ThrowIfCancellationRequested(); using var process=Process.Start(start)??throw new InvalidOperationException("Cannot launch Electric Dreams.");
 using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);timeout.CancelAfter(TimeSpan.FromMinutes(5));
 try{await process.WaitForExitAsync(timeout.Token);}catch(OperationCanceledException){await ProcessCleanup.StopAsync(process); token.ThrowIfCancellationRequested();return new(Id,null,"","failed",Version,"Unreal timed out. Log: "+log);}
 if(!File.Exists(result))return new(Id,null,"","failed",Version,$"Unreal exited {process.ExitCode} without results. Log: {log}");
 using var doc=JsonDocument.Parse(await File.ReadAllTextAsync(result,token));var r=doc.RootElement;
 string S(string key)=>r.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()??"":"";
 double N(string key)=>r.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.Number&&v.TryGetDouble(out var n)?n:double.NaN;
 Measurement Fail(string message)=>new(Id,null,"","failed",Version,message+" Log: "+log,r.Clone());
 // Explicit runtime capability rejection only; configuration failures remain failures.
 if(S("benchmark")=="TrueBench-DX12"&&S("version")==Version&&S("status")=="failed"&&S("error")=="Hardware ray tracing unavailable or disabled in this runtime"&&r.TryGetProperty("ray_tracing_capability",out var capability)&&capability.ValueKind==JsonValueKind.False)
  return new(Id,null,"","failed",Version,"Hardware ray tracing unavailable in selected runtime; hardware/driver capability not independently confirmed. Log: "+log,r.Clone());
 if(process.ExitCode!=0||S("status")!="completed")return Fail("Unreal failed: "+S("error"));
 if(S("benchmark")!="TrueBench-DX12"||S("version")!=Version||!(S("graphics_api").Contains("D3D12",StringComparison.OrdinalIgnoreCase)||S("graphics_api").Contains("DirectX 12",StringComparison.OrdinalIgnoreCase))||S("gpu")==""||N("width")!=1920||N("height")!=1080||N("screen_percentage")!=100||N("dynamic_resolution")!=0||N("ray_tracing")!=1||N("lumen_hardware_ray_tracing")!=1||N("nanite")!=1||!r.TryGetProperty("ray_tracing_capability",out var rt)||rt.ValueKind!=JsonValueKind.True)return Fail("Result configuration does not match DX12 DXR requirements.");
  if(!r.TryGetProperty("pso_ready_at_start",out var ready)||ready.ValueKind!=JsonValueKind.True)return Fail("PSO readiness was not confirmed.");
 var duration=N("duration_seconds");var fps=N("average_fps");var frames=N("frames_rendered");
  if(!double.IsFinite(duration)||duration<45||duration>55||!double.IsFinite(frames)||frames<1||!double.IsFinite(fps)||fps<=0||Math.Abs(fps-frames/duration)>0.01||!r.TryGetProperty("frame_times_ms",out var samples)||samples.ValueKind!=JsonValueKind.Array||samples.GetArrayLength()!=frames)return Fail("Invalid frame measurements.");
 var frameTimes=samples.EnumerateArray().Select(x=>x.GetDouble()).ToArray();
  if(frameTimes.Any(x=>!double.IsFinite(x)||x<=0)||Math.Abs(frameTimes.Sum()/1000-duration)>Math.Max(0.05,duration*0.005))return Fail("Frame timing sum does not match duration.");
  return new(Id,fps,"frames/s","measured",Version,$"{S("gpu")}; Unreal {S("engine_version")}; DX12 / hardware RT configured; {frames:F0} frames / {duration:F2}s; 1% low {N("one_percent_low"):F2} FPS; 0.1% low {N("point_one_percent_low"):F2} FPS; world tick wall-clock timing; PSO peak during measurement {N("peak_pending_pso_during"):F0}; experimental",r.Clone());
 }
}
