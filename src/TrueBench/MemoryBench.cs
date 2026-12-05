using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using System.Runtime.InteropServices;
namespace TrueBench;

// Fixed working sets, single-thread bandwidth and dependent random cache-line latency.
// The bandwidth kernel uses the same 128-bit SSE2 operations on every supported x64 CPU.
public sealed unsafe class MemoryBench : IBenchmark {
 public string Id {get;}
 readonly int mib, bytes, seconds; readonly string mode; readonly bool parallel;
 static long sink;
 MemoryBench(string id,int size,int seconds,string mode,bool kib=false,bool parallel=false){Id=id;bytes=checked(size*(kib?1024:1048576));mib=bytes/1048576;this.seconds=seconds;this.mode=mode;this.parallel=parallel;}
 public static IBenchmark[] Suite(double ramGiB){
  var list=new List<IBenchmark>{new MemoryBench("mem.read",128,5,"read"),new MemoryBench("mem.write",128,5,"write"),new MemoryBench("mem.copy",128,5,"copy"),new MemoryBench("mem.cache.32k",32,2,"read",true),new MemoryBench("mem.cache.256k",256,2,"read",true),new MemoryBench("mem.cache.4m",4,2,"read")};
  list.AddRange(new[]{new MemoryBench("mem.read.multi",512,4,"read",parallel:true),new MemoryBench("mem.write.multi",512,4,"write",parallel:true),new MemoryBench("mem.copy.multi",512,4,"copy",parallel:true)});
  foreach(int size in new[]{8,16,32,64,128,256,512})list.Add(new MemoryBench($"mem.latency.{size}m",size,2,"latency"));
  return list.ToArray();
 }
 public Task<Measurement> RunAsync(CancellationToken token){
  if(!Sse2.IsSupported) return Task.FromResult(new Measurement(Id,null,"","unsupported","mem-0.3.0","SSE2 required"));
  var available=GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
  long required=(long)bytes*(mode=="copy"?2:1)+(mode=="latency"?bytes/16:0);
  if(available>0 && required>available/4)return Task.FromResult(new Measurement(Id,null,"","skipped","mem-0.3.0","Working set exceeds conservative memory budget"));
  byte* a=null;byte* b=null;
  try {
   a=(byte*)NativeMemory.AlignedAlloc((nuint)bytes,64);if(a==null)throw new OutOfMemoryException();
   if(mode=="copy"){b=(byte*)NativeMemory.AlignedAlloc((nuint)bytes,64);if(b==null)throw new OutOfMemoryException();}
   // Touch pages before timing; use nonzero data and pre-fault both buffers.
   for(int i=0;i<bytes;i+=4096){token.ThrowIfCancellationRequested();new Span<byte>(a+i,Math.Min(4096,bytes-i)).Fill((byte)(i/4096%251+1));if(b!=null)new Span<byte>(b+i,Math.Min(4096,bytes-i)).Clear();}
   if(mode=="latency")return Task.FromResult(Latency(a,token));
   if(parallel)return Task.FromResult(ParallelBandwidth(a,b,token));
   ulong checksum=0; long passes=0;
   // One untimed pass to JIT and establish steady-state behavior.
   checksum=Pass(a,b,bytes,mode);var watch=Stopwatch.StartNew();
   do{token.ThrowIfCancellationRequested();checksum^=Pass(a,b,bytes,mode);passes++;}while(watch.Elapsed.TotalSeconds<seconds);
   watch.Stop();Interlocked.Exchange(ref sink,unchecked((long)checksum));
   if(mode=="copy" && (b[0]!=a[0]||b[bytes-1]!=a[bytes-1]))throw new InvalidOperationException("Copy verification failed");
   return Task.FromResult(new Measurement(Id,passes*(double)bytes/1e9/watch.Elapsed.TotalSeconds,"GB/s","measured","mem-0.3.0",$"{bytes/1024} KiB per buffer; {watch.Elapsed.TotalSeconds:F3} s; one worker; SSE2; copy counts payload once; cached stores"));
  }finally{if(a!=null)NativeMemory.AlignedFree(a);if(b!=null)NativeMemory.AlignedFree(b);}
 }
 Measurement ParallelBandwidth(byte* a,byte* b,CancellationToken token){
  int workers=Math.Min(Environment.ProcessorCount,bytes/64);int lines=bytes/64;
  nint ap=(nint)a,bp=(nint)b;var counts=new long[workers];var ends=new long[workers];var errors=new Exception?[workers];
  using var ready=new CountdownEvent(workers);using var start=new ManualResetEventSlim(false);long begun=0,deadline=0;
  var threads=Enumerable.Range(0,workers).Select(i=>new Thread(()=>{
   int offset=(int)((long)lines*i/workers)*64;int length=(int)((long)lines*(i+1)/workers)*64-offset;ulong checksum=0;
   try{checksum=Pass((byte*)ap+offset,bp==0?null:(byte*)bp+offset,length,mode);}catch(Exception e){errors[i]=e;}finally{ready.Signal();}
   start.Wait();try{while(errors[i]==null&&!token.IsCancellationRequested&&Stopwatch.GetTimestamp()<deadline){checksum^=Pass((byte*)ap+offset,bp==0?null:(byte*)bp+offset,length,mode);counts[i]+=length;}}catch(Exception e){errors[i]=e;}finally{ends[i]=Stopwatch.GetTimestamp();Interlocked.Add(ref sink,unchecked((long)checksum));}
  }){IsBackground=true}).ToArray();
  int launched=0;try{foreach(var t in threads){t.Start();launched++;}ready.Wait(token);begun=Stopwatch.GetTimestamp();deadline=begun+seconds*Stopwatch.Frequency;}finally{start.Set();for(int i=0;i<launched;i++)threads[i].Join();}
  token.ThrowIfCancellationRequested();if(errors.Any(e=>e!=null))throw new InvalidOperationException("Memory worker failed",errors.First(e=>e!=null));
  double elapsed=(ends.Max()-begun)/(double)Stopwatch.Frequency;
  if(mode=="copy"&&(a[0]!=b[0]||a[bytes-1]!=b[bytes-1]))throw new InvalidOperationException("Copy verification failed");
  return new Measurement(Id,counts.Sum()/1e9/elapsed,"GB/s","measured","mem-0.3.0",$"{mib} MiB per buffer; {workers} workers; {elapsed:F3} s; SSE2; cached stores; copy counts payload once");
 }
 [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
 static ulong Pass(byte* a,byte* b,int n,string mode){
  var v=Vector128.Create((byte)0xA7);var x0=Vector128<byte>.Zero;var x1=x0;var x2=x0;var x3=x0;
  if(mode=="read")for(int i=0;i<n;i+=64){x0=Sse2.Xor(x0,Sse2.LoadAlignedVector128(a+i));x1=Sse2.Xor(x1,Sse2.LoadAlignedVector128(a+i+16));x2=Sse2.Xor(x2,Sse2.LoadAlignedVector128(a+i+32));x3=Sse2.Xor(x3,Sse2.LoadAlignedVector128(a+i+48));}
  else if(mode=="write")for(int i=0;i<n;i+=64){Sse2.StoreAligned(a+i,v);Sse2.StoreAligned(a+i+16,v);Sse2.StoreAligned(a+i+32,v);Sse2.StoreAligned(a+i+48,v);}
  else for(int i=0;i<n;i+=64){Sse2.StoreAligned(b+i,Sse2.LoadAlignedVector128(a+i));Sse2.StoreAligned(b+i+16,Sse2.LoadAlignedVector128(a+i+16));Sse2.StoreAligned(b+i+32,Sse2.LoadAlignedVector128(a+i+32));Sse2.StoreAligned(b+i+48,Sse2.LoadAlignedVector128(a+i+48));}
  return Sse2.Xor(Sse2.Xor(x0,x1),Sse2.Xor(x2,x3)).AsUInt64().GetElement(0) ^ a[n-1];
 }
 Measurement Latency(byte* a,CancellationToken token){
  int nodes=bytes/64;var order=new int[nodes];for(int i=0;i<nodes;i++)order[i]=i;
  uint rng=123456789;for(int i=nodes-1;i>0;i--){if((i&65535)==0)token.ThrowIfCancellationRequested();rng^=rng<<13;rng^=rng>>17;rng^=rng<<5;int j=(int)(rng%(uint)(i+1));(order[i],order[j])=(order[j],order[i]);}
  for(int i=0;i<nodes;i++){if((i&65535)==0)token.ThrowIfCancellationRequested();*(int*)(a+order[i]*64)=order[(i+1)%nodes];}
  int index=order[0]; // warm for a bounded time, not a full traversal on very slow machines
  var warm=Stopwatch.StartNew();do{token.ThrowIfCancellationRequested();index=Chase(a,index,4096);}while(warm.ElapsedMilliseconds<150);
  long count=0;var watch=Stopwatch.StartNew();do{token.ThrowIfCancellationRequested();index=Chase(a,index,4096);count+=4096;}while(watch.Elapsed.TotalSeconds<seconds);watch.Stop();Interlocked.Exchange(ref sink,index);
  return new Measurement(Id,watch.Elapsed.TotalSeconds*1e9/count,"ns/access","measured","mem-0.3.0",$"{mib} MiB; randomized single-cycle 64-byte nodes; {count:N0} dependent accesses; {watch.Elapsed.TotalSeconds:F3} s; lower is better");
 }
 [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
 static int Chase(byte* a,int index,int count){for(int i=0;i<count;i++)index=*(int*)(a+index*64);return index;}
}
