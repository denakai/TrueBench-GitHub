using System.Globalization;
namespace TrueBench;
public static class RunPresentation {
 public static string Title(Run run){
  var explicitTitle=run.RunKind switch{"inventory"=>"Diagnostic Test","all"=>"Full Benchmark","cpu"=>"CPU Test","mem"=>"Memory Test","both"=>"CPU + Memory Test","storage"=>"Storage Test","gpu"=>"GPU Test","workstation"=>"GPU Workstation Test",_=>null};
  if(explicitTitle!=null)return explicitTitle;
  bool Has(string prefix)=>run.Measurements.Any(m=>m.Id.StartsWith(prefix,StringComparison.Ordinal));
  bool cpu=Has("cpu."),mem=Has("mem."),storage=Has("storage."),work=Has("gpu.workstation."),gpu=run.Measurements.Any(m=>m.Id.StartsWith("gpu.",StringComparison.Ordinal)&&!m.Id.StartsWith("gpu.workstation.",StringComparison.Ordinal));
  if(cpu&&mem&&storage&&gpu&&work)return "Full Benchmark";
  if(cpu&&mem&&!storage&&!gpu&&!work)return "CPU + Memory Test";
  var groups=new List<string>();if(cpu)groups.Add("CPU");if(mem)groups.Add("Memory");if(storage)groups.Add("Storage");if(gpu)groups.Add("GPU");if(work)groups.Add("GPU Workstation");
  return groups.Count>0?string.Join(" + ",groups)+" Test":Has("inventory.")?"Diagnostic Test":"Unclassified Run";
 }
 public static string Header(Run run)=>Title(run)+" - "+run.Timestamp.ToLocalTime().ToString("M/d/yyyy h:mm tt",CultureInfo.InvariantCulture);
}
