using System.Diagnostics;
namespace TrueBench;
internal static class ProcessCleanup {
 public static async Task StopAsync(Process process){
  try{if(!process.HasExited)process.Kill(entireProcessTree:true);}
  catch(InvalidOperationException){}
  using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(15));
  try{await process.WaitForExitAsync(deadline.Token);}catch(OperationCanceledException){throw new InvalidOperationException("Benchmark process did not exit after termination request; inspect Task Manager.");}
 }
}
