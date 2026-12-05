using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
namespace TrueBench;
public record Dependency(string Workload, bool Present, string Description);
public record PreflightReport(JsonElement? Graphics, string ProbeStatus, ulong? AvailableRamBytes, long? WindowsFreeBytes, Dependency[] Dependencies);
internal static class Preflight {
 [StructLayout(LayoutKind.Sequential)] struct MemoryStatus {public uint Length,Load;public ulong TotalPhys,AvailPhys,TotalPage,AvailPage,TotalVirtual,AvailVirtual,AvailExtended;}
 [DllImport("kernel32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
 public static ulong? AvailableMemory(){var m=new MemoryStatus{Length=(uint)Marshal.SizeOf<MemoryStatus>()};return GlobalMemoryStatusEx(ref m)?m.AvailPhys:null;}
 static Dependency Check(string id, params string[] paths){var missing=paths.Where(p=>!File.Exists(Path.Combine(AppContext.BaseDirectory,p))).ToArray();return new(id,missing.Length==0,missing.Length==0?"Required entry files present":"Missing: "+string.Join(", ",missing));}
 public static async Task<PreflightReport> Read(CancellationToken token){
  var dependencies=new[]{Check("gpu.vulkan",@"Graphics\Vulkan\TrueBench-Vulkan.exe",@"Graphics\Vulkan\TrueBench-Vulkan.pck"),Check("gpu.dx11",@"Graphics\DX11\TrueBench-DX11.exe",@"Graphics\DX11\UnityPlayer.dll",@"Graphics\DX11\TrueBench-DX11_Data\globalgamemanagers"),Check("gpu.dx12.dxr",@"Graphics\DX12\ElectricDreamsEnv.exe"),Check("gpu.workstation.",@"Workstation\TrueBench-Workstation.exe")};
  // Unreal's root executable name is not fixed by the packager.
  var dir=Path.Combine(AppContext.BaseDirectory,"Graphics","DX12");var u=Directory.Exists(dir)&&Directory.GetFiles(dir,"*.exe").Any(x=>Path.GetFileName(x).StartsWith("ElectricDreams",StringComparison.OrdinalIgnoreCase));dependencies[2]=new("gpu.dx12.dxr",u,u?"Unreal entry executable present":"Missing Unreal export executable");
  long? free=null;try{free=new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!).AvailableFreeSpace;}catch{}
  JsonElement? graphics=null;string status="Probe executable missing";
  var exe=Path.Combine(AppContext.BaseDirectory,"Workstation","TrueBench-Probe.exe");if(File.Exists(exe)){try{using var p=Process.Start(new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=System.Text.Encoding.UTF8})??throw new IOException("Cannot launch probe");var output=p.StandardOutput.ReadToEndAsync();var err=p.StandardError.ReadToEndAsync();using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(TimeSpan.FromSeconds(25));try{await p.WaitForExitAsync(deadline.Token);}catch(OperationCanceledException){await ProcessCleanup.StopAsync(p);token.ThrowIfCancellationRequested();throw new TimeoutException("Graphics probe timed out");}using var doc=JsonDocument.Parse(await output);if(p.ExitCode!=0||doc.RootElement.GetProperty("version").GetString()!="probe-0.7.1")throw new IOException("Invalid probe response: "+await err);graphics=doc.RootElement.Clone();status="Completed";}catch(OperationCanceledException){throw;}catch(Exception e) when(!e.Message.StartsWith("Benchmark process did not exit")){status=e.Message;}}
  return new(graphics,status,AvailableMemory(),free,dependencies);
 }
 static bool ExplicitNoDx11(JsonElement a)=>a.GetProperty("dx11_hresult").GetUInt32()==0x887A0004u;
 static bool ExplicitNoDxr(JsonElement a)=>a.GetProperty("dxr_query_hresult").GetUInt32()==0&&a.GetProperty("dxr_tier").GetInt32()==0;
 public static Measurement? Reject(IBenchmark module,PreflightReport report){string id=module.Id;string ver=Orchestrator.WorkloadVersion(id);Measurement Make(string status,string why)=>new(id,null,"",status,ver,why);
  var dep=report.Dependencies.FirstOrDefault(d=>d.Workload==id||(d.Workload.EndsWith('.')&&id.StartsWith(d.Workload)));if(dep is {Present:false})return Make("skipped",dep.Description);
  if(id.StartsWith("storage.")&&report.WindowsFreeBytes is long free&&free<5L*1024*1024*1024)return Make("skipped","Preflight: less than 5 GiB free on Windows volume.");
  if(id.StartsWith("mem.")){long needed=id.StartsWith("mem.latency.")?long.Parse(id.Split('.')[2].TrimEnd('m'))*1048576L*17/16:id.EndsWith(".multi")?(id.Contains("copy")?1024L:512L)*1048576:id=="mem.copy"?256L*1048576:id.StartsWith("mem.cache.")?4L*1048576:128L*1048576; if(AvailableMemory() is ulong avail&&avail<(ulong)needed+256UL*1048576)return Make("skipped","Preflight: insufficient currently available physical memory for fixed working set and reserve.");}
  if(report.Graphics is JsonElement g&&g.TryGetProperty("enumeration_complete",out var complete)&&complete.ValueKind==JsonValueKind.True){var adapters=g.GetProperty("adapters").EnumerateArray().ToArray();if(adapters.Length>0){if((id=="gpu.dx11"||id.StartsWith("gpu.workstation."))&&adapters.All(ExplicitNoDx11))return Make("unsupported","Native probe explicitly rejected DX11 feature level 11_0 on every enumerated hardware adapter.");if(id=="gpu.dx12.dxr"&&adapters.All(ExplicitNoDxr))return Make("unsupported","Native DXR feature query reported no ray-tracing tier on every enumerated hardware adapter.");}}
  return null;
 }
}
