using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.CompilerServices;
namespace TrueBench;

// Fixed-duration workloads, independent of hardware model. All values are throughput.
public sealed class CpuBench : IBenchmark {
 public string Id {get;}
 public int Seconds {get;}
 readonly int workers;
 readonly Func<int,Func<long>> create;
 readonly string unit;
 static long sink;
 public CpuBench(string id,int seconds,int workers,string unit,Func<int,Func<long>> create){Id=id;Seconds=seconds;this.workers=workers;this.unit=unit;this.create=create;}
 public static IBenchmark[] Suite()=>new IBenchmark[]{
  new CpuBench("cpu.render.single",15,1,"pixels/s",Render),
  new CpuBench("cpu.render.multi",25,Environment.ProcessorCount,"pixels/s",Render),
  new CpuBench("cpu.compress",10,Environment.ProcessorCount,"MiB/s",i=>Codec(i,false)),
  new CpuBench("cpu.decompress",10,Environment.ProcessorCount,"MiB/s",i=>Codec(i,true)),
  new CpuBench("cpu.physics",20,Environment.ProcessorCount,"particle-steps/s",Physics)};
 public Task<Measurement> RunAsync(CancellationToken token){
  // Dedicated workers avoid thread-pool ramp-up. Preparation is outside measured time.
  var jobs=Enumerable.Range(0,workers).Select(create).ToArray();
  using var ready=new CountdownEvent(workers); using var start=new ManualResetEventSlim(false);
  var counts=new long[workers]; var ends=new long[workers]; var errors=new Exception?[workers];
  long deadline=0; long begun=0;
  var threads=Enumerable.Range(0,workers).Select(i=>new Thread(()=>{
   ready.Signal(); start.Wait();
   try { while(!token.IsCancellationRequested && Stopwatch.GetTimestamp()<deadline){counts[i]+=jobs[i]();} }
   catch(Exception e){errors[i]=e;} finally{ends[i]=Stopwatch.GetTimestamp();}
  }){IsBackground=true,Name=$"TrueBench CPU {i}"}).ToArray();
  int launched=0;
  try {foreach(var thread in threads){thread.Start();launched++;} ready.Wait(token); begun=Stopwatch.GetTimestamp();deadline=begun+Seconds*Stopwatch.Frequency;}
  finally {start.Set();for(int i=0;i<launched;i++)threads[i].Join();}
  token.ThrowIfCancellationRequested();
  if(errors.Any(e=>e!=null))throw new InvalidOperationException("CPU worker failed",errors.First(e=>e!=null));
  double elapsed=(ends.Max()-begun)/(double)Stopwatch.Frequency;
  double amount=counts.Sum(); if(unit=="MiB/s")amount/=1048576;
  return Task.FromResult(new Measurement(Id,amount/elapsed,unit,"measured","cpu-0.2.0",$"{workers} worker(s); {elapsed:F3} s; managed scalar workload; experimental"));
 }
 // Identical fixed ray/sphere scene per tile. Output checksum prevents dead-code elimination.
 static Func<long> Render(int worker){int tile=0;return ()=>{double checksum=0;for(int i=0;i<2048;i++){
  int p=(tile*2048+i)&65535;double x=(p%256-128)/128.0,y=(p/256-128)/128.0;
  double len=Math.Sqrt(x*x+y*y+1);double dx=x/len,dy=y/len,dz=1/len;double best=1e9,shade=0;
  for(int j=0;j<12;j++){double cx=(j%4-1.5)*.8,cy=(j/4-1)*.8,cz=3+(j%3)*.4;double b=dx*cx+dy*cy+dz*cz;double disc=b*b-(cx*cx+cy*cy+cz*cz-.32);if(disc>0){double t=b-Math.Sqrt(disc);if(t>0&&t<best){best=t;shade=Math.Max(0,(cx-dx*t)*.4+(cy-dy*t)*.6+(cz-dz*t)*.7);}}}checksum+=shade;
 }tile=(tile+1)&31;Interlocked.Add(ref sink,BitConverter.DoubleToInt64Bits(checksum));return 2048;};}
 // A deterministic mixed-entropy corpus, 256 KiB per worker. Zlib is not 7-Zip/LZMA.
 static Func<long> Codec(int worker,bool decompress){byte[] data=new byte[262144];uint state=123456789;for(int i=0;i<data.Length;i++){state^=state<<13;state^=state>>17;state^=state<<5;data[i]=(i%256<160)?(byte)((i/32)%23):(byte)state;}
  byte[] compressed;using(var output=new MemoryStream()){using(var z=new ZLibStream(output,CompressionLevel.Fastest,true))z.Write(data);compressed=output.ToArray();}
  byte[] decoded=new byte[data.Length];using var checkIn=new MemoryStream(compressed);using(var check=new ZLibStream(checkIn,CompressionMode.Decompress))check.ReadExactly(decoded);if(!decoded.AsSpan().SequenceEqual(data))throw new InvalidDataException("Codec validation failed");
  return ()=>{if(decompress){using var input=new MemoryStream(compressed,false);using var z=new ZLibStream(input,CompressionMode.Decompress);z.ReadExactly(decoded);Interlocked.Add(ref sink,decoded[123]);}else{using var output=new MemoryStream(data.Length);using(var z=new ZLibStream(output,CompressionLevel.Fastest,true))z.Write(data);Interlocked.Add(ref sink,output.Length);}return data.Length;};
 }
 // Independent particle systems: inverse-square attraction plus integration.
 static Func<long> Physics(int worker){const int n=256;var x=new double[n];var y=new double[n];var vx=new double[n];var vy=new double[n];for(int i=0;i<n;i++){x[i]=Math.Sin(i*.31)*4;y[i]=Math.Cos(i*.17)*4;vx[i]=y[i]*.02;vy[i]=-x[i]*.02;}
 return ()=>{for(int step=0;step<8;step++){for(int i=0;i<n;i++){double ax=0,ay=0;for(int j=0;j<n;j++){double dx=x[j]-x[i],dy=y[j]-y[i];double r2=dx*dx+dy*dy+.05;double f=.002/(r2*Math.Sqrt(r2));ax+=dx*f;ay+=dy*f;}vx[i]+=ax*.002;vy[i]+=ay*.002;}for(int i=0;i<n;i++){x[i]+=vx[i]*.002;y[i]+=vy[i]*.002;}}if(!double.IsFinite(x[0]))throw new InvalidDataException("Physics diverged");Interlocked.Add(ref sink,BitConverter.DoubleToInt64Bits(x[0]));return n*8;};}
}
