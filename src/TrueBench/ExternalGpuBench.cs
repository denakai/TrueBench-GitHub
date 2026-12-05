using System.Diagnostics;
using System.IO;
using System.Text.Json;
namespace TrueBench;

internal sealed class ExternalGpuBench : IBenchmark {
 public string Id => "gpu.vulkan";
 const string Version = "bistro-0.5.4";
 public async Task<Measurement> RunAsync(CancellationToken token) {
  var exe = Path.Combine(AppContext.BaseDirectory,"Graphics","Vulkan","TrueBench-Vulkan.exe");
  if (!File.Exists(exe)) return new(Id,null,"","skipped",Version,"Export Bistro to publish\\Graphics\\Vulkan\\TrueBench-Vulkan.exe (include its PCK and runtime files).");
  var folder = Path.Combine(Store.Folder,"GpuRuns",Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(folder);
  var result = Path.Combine(folder,"result.json");
  var log = Path.Combine(folder,"godot.log");
  var start = new ProcessStartInfo(exe) { UseShellExecute=false, WorkingDirectory=Path.GetDirectoryName(exe)! };
  foreach(var arg in new[]{"--rendering-method","forward_plus","--rendering-driver","vulkan","--resolution","1920x1080","--windowed","--log-file",log,"--","--truebench-result="+result}) start.ArgumentList.Add(arg);
  token.ThrowIfCancellationRequested();
  using var process=Process.Start(start) ?? throw new InvalidOperationException("Cannot launch Bistro.");
  try { await process.WaitForExitAsync(token); }
  catch(OperationCanceledException) { await ProcessCleanup.StopAsync(process); throw; }
  if(!File.Exists(result)) return new(Id,null,"","failed",Version,$"Bistro exited with code {process.ExitCode} without a result. Log: {log}");
  using var doc=JsonDocument.Parse(await File.ReadAllTextAsync(result,token));
  var r=doc.RootElement;
  string S(string key)=>r.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()??"":"";
  double N(string key)=>r.TryGetProperty(key,out var v)&&v.TryGetDouble(out var n)?n:double.NaN;
  Measurement Fail(string message)=>new(Id,null,"","failed",Version,message+" Log: "+log,r.Clone());
  if(process.ExitCode!=0||S("status")!="completed")return Fail("Bistro failed: "+S("error"));
  if(S("benchmark")!="TrueBench-Vulkan"||S("version")!=Version||S("graphics_api")!="vulkan"||S("renderer")!="forward_plus"||S("gpu")==""||N("width")!=1920||N("height")!=1080||N("render_scale")!=1)return Fail("Result metadata does not match benchmark configuration.");
  var duration=N("duration_seconds");var fps=N("average_fps");var frames=N("frames_rendered");
  if(!double.IsFinite(duration)||duration<45||duration>55||!double.IsFinite(frames)||frames<1||!double.IsFinite(fps)||fps<=0||Math.Abs(fps-frames/duration)>0.01||!r.TryGetProperty("frame_times_ms",out var samples)||samples.ValueKind!=JsonValueKind.Array||samples.GetArrayLength()!=frames)return Fail("Invalid frame measurements.");
  var frameTimes=samples.EnumerateArray().Select(x=>x.GetDouble()).ToArray();
  if(frameTimes.Any(x=>!double.IsFinite(x)||x<=0)||Math.Abs(frameTimes.Sum()/1000-duration)>Math.Max(0.05,duration*0.005))return Fail("Frame timing sum does not match duration.");
  return new(Id,fps,"frames/s","measured",Version,$"{S("gpu")}; Godot {S("engine_version")}; Forward+ Vulkan; 1920x1080; {frames:F0} frames / {duration:F2}s; 1% low {N("one_percent_low"):F2} FPS; 0.1% low {N("point_one_percent_low"):F2} FPS; max draw calls {N("max_draw_calls"):F0}; wall-clock render-loop timing; experimental",r.Clone());
 }
}
