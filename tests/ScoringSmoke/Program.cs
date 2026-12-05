using System.Text.Json;
using TrueBench;
static void Check(bool pass,string why){if(!pass)throw new Exception(why);}
var gpu=JsonSerializer.SerializeToElement(new {gpu="Test GPU"});
var hardware=new Hardware("Test CPU",new[]{"Test GPU · dedicated 16 GiB · shared limit 16 GiB"},64,Array.Empty<string>(),new[]{"Test SSD · 1 TB · NVMe · SSD"},"Test OS","Test board");
var measurements=ScoreEngine.References.Select(k=>new Measurement(k.Key,k.Value.Value,k.Value.Unit,"measured",k.Value.WorkloadVersion,null,k.Key.StartsWith("gpu.")?gpu:null)).ToList();
var run=new Run("synthetic",DateTimeOffset.UnixEpoch,hardware,measurements,"0.8.0","completed");
var normal=ScoreEngine.Evaluate(run);Check(normal.Gaming.Value>0&&normal.Desktop.Value>0&&normal.Workstation.Value>0,"Reference fixture must score");
var faster=run with{Measurements=measurements.Select(m=>m with{Value=ScoreEngine.References[m.Id].Lower?m.Value/2:m.Value*2}).ToList()};Check(ScoreEngine.Evaluate(faster).Gaming.Value>normal.Gaming.Value,"Gaming should increase");
Run Change(string id,string status)=>run with{Measurements=measurements.Select(m=>m.Id==id?m with{Status=status,Value=null}:m).ToList()};
var noRt=ScoreEngine.Evaluate(Change("gpu.dx12.dxr","unsupported"));Check(noRt.Gaming.Value>0&&noRt.Gaming.Value<normal.Gaming.Value&&noRt.Workstation.Value>0,"Explicit unsupported RT should score with zero RT contribution");
var failed=ScoreEngine.Evaluate(Change("gpu.dx12.dxr","failed"));Check(failed.Gaming.Value==null&&failed.Workstation.Value==null&&failed.Desktop.Value>0,"Failed RT must not become zero contribution");
Check(ScoreEngine.Evaluate(run with{Status="cancelled"}).Gaming.Value==null,"Cancelled run must not score");
Check(ScoreEngine.Evaluate(run with{Measurements=measurements.Append(measurements[0]).ToList()}).Gaming.Value==null,"Duplicate required metric must not score");
var rtFast=run with{Measurements=measurements.Select(m=>m.Id=="gpu.dx12.dxr"?m with{Value=m.Value*10}:m).ToList()};
var storageFast=run with{Measurements=measurements.Select(m=>m.Id.StartsWith("storage.")?m with{Value=m.Value*10}:m).ToList()};
var expected=new[]{ScoreEngine.Evaluate(run),ScoreEngine.Evaluate(rtFast),ScoreEngine.Evaluate(storageFast)};
var best=PersonalBests.Select(new[]{run,rtFast,storageFast,faster with{Status="cancelled"}});
Check(best.Gaming==expected.Max(x=>x.Gaming.Value)&&best.Desktop==expected.Max(x=>x.Desktop.Value)&&best.Workstation==expected.Max(x=>x.Workstation.Value),"Personal bests must be independent maxima of completed runs");
Check(PersonalBests.Select(Array.Empty<Run>())==new BestScores(null,null,null),"Empty history has no personal bests");
if(args.Length>0){var real=JsonSerializer.Deserialize<Run>(File.ReadAllText(args[0]))??throw new Exception("Invalid JSON");Console.WriteLine(JsonSerializer.Serialize(ScoreEngine.Evaluate(real),new JsonSerializerOptions{WriteIndented=true}));}
Console.WriteLine("Scoring smoke checks passed.");

Check(RunPresentation.Title(run)=="Full Benchmark","Legacy full benchmark title");
Check(RunPresentation.Title(run with{Measurements=measurements.Where(m=>m.Id.StartsWith("gpu.workstation.")).ToList()})=="GPU Workstation Test","Legacy workstation title");
Check(RunPresentation.Title(run with{Measurements=measurements.Where(m=>m.Id.StartsWith("gpu.")&&!m.Id.StartsWith("gpu.workstation.")).ToList()})=="GPU Test","Legacy gaming title");
Check(RunPresentation.Title(run with{Measurements=new(),RunKind="all",Status="interrupted"})=="Full Benchmark","Interrupted run retains requested kind");
Check(RunPresentation.Title(run with{Measurements=new(){new("inventory.check",null,"","not_scored","0.1")}})=="Diagnostic Test","Legacy diagnostic title");
