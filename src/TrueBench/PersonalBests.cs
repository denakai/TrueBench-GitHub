namespace TrueBench;
public record BestScores(double? Gaming,double? Desktop,double? Workstation);
public static class PersonalBests {
 public static BestScores Select(IEnumerable<Run> history){
  double? g=null,d=null,w=null;
  static double? Best(double? old,IndexResult index)=>index.Value is double v && double.IsFinite(v) && v>0 && (old==null||v>old.Value)?v:old;
  foreach(var run in history.Where(r=>r.Status=="completed")){
   // Recalculate using the active model, rather than comparing historical model versions.
   var report=ScoreEngine.Evaluate(run);
   g=Best(g,report.Gaming);d=Best(d,report.Desktop);w=Best(w,report.Workstation);
  }
  return new(g,d,w);
 }
}
