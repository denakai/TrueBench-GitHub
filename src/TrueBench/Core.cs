using System.Management;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using System.IO;
namespace TrueBench;
public record Hardware(string Cpu, string[] Gpus, double RamGiB, string[] Memory, string[] Disks, string Os, string Board, DeviceDetails[]? Extended=null);
public record Measurement(string Id, double? Value, string Unit, string Status, string Version, string? Note=null, JsonElement? Details=null);
public record Run(string Id, DateTimeOffset Timestamp, Hardware Hardware, List<Measurement> Measurements, string SuiteVersion, string Status, double? ElapsedSeconds=null, PreflightReport? Preflight=null, ScoreReport? ScoreSnapshot=null, string? RunKind=null);
public static class Inventory {
 static List<Dictionary<string,string>> Query(string q) { using var search=new ManagementObjectSearcher(q); using var rows=search.Get(); var result=new List<Dictionary<string,string>>(); foreach(ManagementObject row in rows) { using(row){ var d=new Dictionary<string,string>(); foreach(PropertyData p in row.Properties) d[p.Name]=p.Value?.ToString()??"Unknown"; result.Add(d); } } return result; }
 static string Get(Dictionary<string,string> d,string k)=>d.GetValueOrDefault(k,"Unknown");
 static string[] StorageInventory(){try{using var search=new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage","SELECT FriendlyName,Size,BusType,MediaType FROM MSFT_PhysicalDisk");using var rows=search.Get();var list=new List<string>();foreach(ManagementObject row in rows){using(row){var bus=Convert.ToInt32(row["BusType"]);var media=Convert.ToInt32(row["MediaType"]);list.Add($"{row["FriendlyName"]} · {Convert.ToDouble(row["Size"])/1e12:0.##} TB · {bus switch{17=>"NVMe",11=>"SATA",8=>"RAID",7=>"USB",10=>"SAS",1=>"SCSI",_=>"Bus "+bus}} · {media switch{3=>"HDD",4=>"SSD",5=>"SCM",_=>"Media unknown"}}");}}return list.ToArray();}catch{return Array.Empty<string>();}}
 static string PrimaryVolume(){
  var root=Path.GetPathRoot(Environment.SystemDirectory)??"";
  try{
   var letter=root.TrimEnd('\\');
   using var volume=new ManagementObject($"Win32_LogicalDisk.DeviceID='{letter}'");
   using var partitions=volume.GetRelated("Win32_DiskPartition","Win32_LogicalDiskToPartition",null,null,null,null,false,null);
   var disks=new HashSet<string>();
   foreach(ManagementObject part in partitions){using(part){using var drives=part.GetRelated("Win32_DiskDrive","Win32_DiskDriveToDiskPartition",null,null,null,null,false,null);foreach(ManagementObject drive in drives){using(drive){disks.Add($"Disk {drive["Index"]}: {drive["Model"]}");}}}}
   return $"Windows volume: {root} · "+(disks.Count>0?string.Join("; ",disks):"disk mapping unavailable");
  }catch{return $"Windows volume: {root} · disk mapping unavailable";}
 }
 public static Hardware Read(){var cpu=Query("SELECT Name,NumberOfCores,NumberOfLogicalProcessors,L2CacheSize,L3CacheSize,MaxClockSpeed FROM Win32_Processor"); var gpu=Query("SELECT Name,DriverVersion FROM Win32_VideoController"); var ram=Query("SELECT Capacity,ConfiguredClockSpeed,Speed FROM Win32_PhysicalMemory"); var disk=Query("SELECT Model,Size,InterfaceType FROM Win32_DiskDrive"); var dxgi=GpuInventory.Read(); var physical=StorageInventory(); var board=Query("SELECT Manufacturer,Product FROM Win32_BaseBoard"); return new(string.Join("; ",cpu.Select(d=>$"{Get(d,"Name")} ({Get(d,"NumberOfCores")}C/{Get(d,"NumberOfLogicalProcessors")}T) · L2 {Get(d,"L2CacheSize")} KiB · L3 {Get(d,"L3CacheSize")} KiB · rated {Get(d,"MaxClockSpeed")} MHz")),gpu.Select(d=>$"{Get(d,"Name")} · driver {Get(d,"DriverVersion")}").Concat(dxgi).ToArray(),ram.Sum(d=>double.TryParse(Get(d,"Capacity"),out var x)?x:0)/Math.Pow(1024,3),ram.Select(d=>$"{(double.TryParse(Get(d,"Capacity"),out var x)?x/Math.Pow(1024,3):0):0.#} GiB · configured {Get(d,"ConfiguredClockSpeed")} (WMI)").ToArray(),(physical.Length>0?physical:disk.Select(d=>$"{Get(d,"Model")} · {(double.TryParse(Get(d,"Size"),out var x)?x/1e12:0):0.##} TB · {Get(d,"InterfaceType")}").ToArray()).Append(PrimaryVolume()).ToArray(),Environment.OSVersion.VersionString,string.Join(" ",board.Select(d=>$"{Get(d,"Manufacturer")} {Get(d,"Product")}")),HardwareDetails.Collect()); }
}
public interface IBenchmark { string Id {get;} Task<Measurement> RunAsync(CancellationToken token); }
public sealed class InventoryCheck : IBenchmark { public string Id=>"inventory.check"; public Task<Measurement> RunAsync(CancellationToken token){token.ThrowIfCancellationRequested();return Task.FromResult(new Measurement(Id,null,"","not_scored","0.1","Inventory only; performance workload not implemented."));} }
public record RunProgress(int Completed,int Total,string Current,double EstimatedRemainingSeconds);
public static class Orchestrator {
 public const string Version="0.9.0.11";
 public static string WorkloadVersion(string id)=>id switch {
  "gpu.vulkan"=>"bistro-0.5.4", "gpu.dx11"=>"garden-0.5.5.2", "gpu.dx12.dxr"=>"electricdreams-0.5.6.2",
  "gpu.workstation.pathtrace"=>WorkstationGpuBench.PathVersion, "inventory.check"=>"0.1",
  _ when id.StartsWith("gpu.workstation.viewport_")=>WorkstationGpuBench.ViewportVersion,
  _ when id.StartsWith("gpu.workstation.")=>WorkstationGpuBench.Version,
  _ when id.StartsWith("cpu.")=>"cpu-0.2.0", _ when id.StartsWith("mem.")=>"mem-0.3.0",
  _ when id.StartsWith("storage.")=>"storage-0.4.0", _=>"unknown"};
 public static double Estimate(string id)=>id switch {
  "cpu.render.single"=>16,"cpu.render.multi"=>26,"cpu.physics"=>21,
  "gpu.vulkan" or "gpu.dx11"=>65,"gpu.dx12.dxr"=>80,
  "gpu.workstation.pathtrace"=>33,"gpu.workstation.viewport_shaded"=>12,
  "gpu.workstation.viewport_wire" or "gpu.workstation.viewport_edges"=>10,
  "gpu.workstation.matrix" or "gpu.workstation.image" or "gpu.workstation.particle"=>14,
  _ when id.StartsWith("cpu.")=>11, _ when id.StartsWith("mem.latency.")=>5,
  _ when id.StartsWith("mem.")=>6, _ when id.StartsWith("storage.")=>13,
  _ when id.StartsWith("gpu.workstation.")=>9,_=>1};
 public static async Task<Run> Execute(Hardware hardware,IEnumerable<IBenchmark> modules,IProgress<RunProgress> progress,CancellationToken token,string? runKind=null){
  var plan=modules.ToArray();var run=new Run(Guid.NewGuid().ToString(),DateTimeOffset.UtcNow,hardware,new(),Version,"running",RunKind:runKind);
  var watch=System.Diagnostics.Stopwatch.StartNew();Store.Save(run);bool partial=false;
  progress.Report(new(0,plan.Length,"Checking hardware and dependencies",plan.Sum(m=>Estimate(m.Id))));
  try{run=run with{Preflight=await Preflight.Read(token),ElapsedSeconds=watch.Elapsed.TotalSeconds};Store.Save(run);}catch(OperationCanceledException) when(token.IsCancellationRequested){}
  catch(Exception e){foreach(var pending in plan)run.Measurements.Add(new(pending.Id,null,"","not_run",WorkloadVersion(pending.Id),"Preflight failed: "+e.Message));run=run with{Status="partial",ElapsedSeconds=watch.Elapsed.TotalSeconds};Store.Save(run);return run;}
  for(int i=0;i<plan.Length;i++){
   var module=plan[i];if(token.IsCancellationRequested)break;
   progress.Report(new(i,plan.Length,module.Id,plan.Skip(i).Sum(m=>Estimate(m.Id))));
   using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
   timeout.CancelAfter(TimeSpan.FromSeconds(module.Id=="gpu.dx12.dxr"?330:module.Id.StartsWith("gpu.")?240:120));
   Measurement m;
   try{m=(run.Preflight is null?null:Preflight.Reject(module,run.Preflight))??await Task.Run(()=>module.RunAsync(timeout.Token),timeout.Token);
    if(m.Id!=module.Id || (m.Status=="measured" && (m.Value is not double v||!double.IsFinite(v)||v<=0||m.Version!=WorkloadVersion(module.Id))))
     m=new(module.Id,null,"","failed",WorkloadVersion(module.Id),"Invalid result identity, version or numerical value.",m.Details);
   }catch(OperationCanceledException) when(token.IsCancellationRequested){m=new(module.Id,null,"","cancelled",WorkloadVersion(module.Id),"Cancelled by user.");}
   catch(OperationCanceledException){m=new(module.Id,null,"","failed",WorkloadVersion(module.Id),"Workload timeout.");}
   catch(Exception e){m=new(module.Id,null,"","failed",WorkloadVersion(module.Id),e.Message);if(e.Message.StartsWith("Benchmark process did not exit")){run.Measurements.Add(m);foreach(var pending in plan.Skip(i+1))run.Measurements.Add(new(pending.Id,null,"","not_run",WorkloadVersion(pending.Id),"Stopped after process cleanup failure."));run=run with{Status="partial",ElapsedSeconds=watch.Elapsed.TotalSeconds};Store.Save(run);return run;}}
   // Compare reported GPU identities without assuming similar names are the same adapter.
   if(m.Status=="measured" && m.Id.StartsWith("gpu.") && m.Details is JsonElement detail && detail.TryGetProperty("gpu",out var gpu) && gpu.ValueKind==JsonValueKind.String){
    var previous=run.Measurements.FirstOrDefault(x=>x.Status=="measured"&&x.Id.StartsWith("gpu.")&&x.Details is JsonElement d&&d.TryGetProperty("gpu",out var g)&&g.ValueKind==JsonValueKind.String);
    if(previous?.Details is JsonElement prev){var earlier=prev.GetProperty("gpu").GetString()?.Trim();var current=gpu.GetString()?.Trim();if(!string.Equals(earlier,current,StringComparison.OrdinalIgnoreCase)){m=m with{Note=m.Note+"; ADAPTER REVIEW: GPU name differs from earlier workload ("+earlier+")."};partial=true;}}
   }
   run.Measurements.Add(m);partial|=m.Status is not ("measured" or "not_scored");run=run with{ElapsedSeconds=watch.Elapsed.TotalSeconds};Store.Save(run);
   progress.Report(new(i+1,plan.Length,m.Id+" · "+m.Status,plan.Skip(i+1).Sum(x=>Estimate(x.Id))));
   if(token.IsCancellationRequested)break;
  }
  if(token.IsCancellationRequested){foreach(var m in plan.Skip(run.Measurements.Count))run.Measurements.Add(new(m.Id,null,"","not_run",WorkloadVersion(m.Id),"Run cancelled before workload started."));}
  run=run with{Status=token.IsCancellationRequested?"cancelled":partial?"partial":"completed",ElapsedSeconds=watch.Elapsed.TotalSeconds};
  run=run with{ScoreSnapshot=ScoreEngine.Evaluate(run)};Store.Save(run);return run;
 }
}
public static class Store { public static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TrueBench"); static SqliteConnection Open(){Directory.CreateDirectory(Folder);var c=new SqliteConnection($"Data Source={Path.Combine(Folder,"results.db")}");c.Open();using var cmd=c.CreateCommand();cmd.CommandText="CREATE TABLE IF NOT EXISTS runs(id TEXT PRIMARY KEY, timestamp TEXT NOT NULL, payload TEXT NOT NULL)";cmd.ExecuteNonQuery();return c;} public static void Save(Run r){using var c=Open();using var q=c.CreateCommand();q.CommandText="INSERT INTO runs VALUES($id,$time,$payload) ON CONFLICT(id) DO UPDATE SET payload=excluded.payload";q.Parameters.AddWithValue("$id",r.Id);q.Parameters.AddWithValue("$time",r.Timestamp.ToString("O"));q.Parameters.AddWithValue("$payload",JsonSerializer.Serialize(r));q.ExecuteNonQuery();} public static List<Run> Load(){using var c=Open();using var q=c.CreateCommand();q.CommandText="SELECT payload FROM runs ORDER BY timestamp DESC";using var reader=q.ExecuteReader();var rows=new List<Run>();while(reader.Read()){var r=JsonSerializer.Deserialize<Run>(reader.GetString(0));if(r!=null)rows.Add(r.Status=="running"?r with{Status="interrupted"}:r);}return rows;} }
