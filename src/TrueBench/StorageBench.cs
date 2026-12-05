using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
namespace TrueBench;

// Synchronous unbuffered I/O, QD1, exclusively owned temporary file; never opens a physical disk.
public sealed unsafe class StorageBench : IBenchmark {
 public string Id {get;}
 readonly bool random, write;
 const long FileBytes= 1024L*1024*1024;
 const long Reserve= 4L*1024*1024*1024;
 const int SequentialBlock=1024*1024, RandomBlock=4096;
 const string Version="storage-0.4.0";
 StorageBench(string id,bool random,bool write){Id=id;this.random=random;this.write=write;}
 public static IBenchmark[] Suite()=>new IBenchmark[]{new StorageBench("storage.seq.read",false,false),new StorageBench("storage.seq.write",false,true),new StorageBench("storage.4k.read",true,false),new StorageBench("storage.4k.write",true,true)};
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)] static extern SafeFileHandle CreateFileW(string path,uint access,uint share,IntPtr security,uint disposition,uint flags,IntPtr template);
 [DllImport("kernel32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] static extern bool SetFilePointerEx(SafeFileHandle h,long distance,out long position,uint method);
 [DllImport("kernel32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] static extern bool ReadFile(SafeFileHandle h,void* buffer,uint length,out uint transferred,IntPtr overlapped);
 [DllImport("kernel32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] static extern bool WriteFile(SafeFileHandle h,void* buffer,uint length,out uint transferred,IntPtr overlapped);
 [DllImport("kernel32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] static extern bool FlushFileBuffers(SafeFileHandle h);
 static IOException Error(string operation)=>new(operation+": "+new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message);
 static void Seek(SafeFileHandle h,long offset){if(!SetFilePointerEx(h,offset,out _,0))throw Error("Seek");}
 static void Transfer(SafeFileHandle h,void* buffer,int block,bool write){uint done;bool ok=write?WriteFile(h,buffer,(uint)block,out done,IntPtr.Zero):ReadFile(h,buffer,(uint)block,out done,IntPtr.Zero);if(!ok)throw Error(write?"Write":"Read");if(done!=block)throw new IOException("Incomplete I/O transfer.");}
 public Task<Measurement> RunAsync(CancellationToken token)=>Task.FromResult(Measure(token));
 Measurement Measure(CancellationToken token){
  string root=Path.GetPathRoot(Environment.SystemDirectory)??throw new IOException("Windows volume unknown.");
  string folder=Path.Combine(Store.Folder,"storage-test");
  if(!string.Equals(Path.GetPathRoot(folder),root,StringComparison.OrdinalIgnoreCase))throw new IOException("Local application data is not on the Windows volume; storage test skipped to avoid benchmarking the wrong drive.");
  if(new DriveInfo(root).AvailableFreeSpace<FileBytes+Reserve) return new(Id,null,"MB/s","skipped",Version,"Requires at least 5 GiB free on "+root);
  Directory.CreateDirectory(folder);
  // Reject redirected directory paths (junctions, symbolic links, volume mount points).
  for(DirectoryInfo? d=new(folder);d!=null;d=d.Parent)if((d.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("Storage test directory is redirected: "+d.FullName);
  string path=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
  void* buffer=NativeMemory.AlignedAlloc(SequentialBlock,4096);
  if(buffer==null)throw new OutOfMemoryException();
  try{
   // CREATE_NEW, exclusive access, NO_BUFFERING, DELETE_ON_CLOSE, normal file.
   using var h=CreateFileW(path,0xC0010000,0,IntPtr.Zero,1,0x24000080,IntPtr.Zero);
   if(h.IsInvalid)throw Error("Create unbuffered test file");
   var rng=new Random(202604);
   rng.NextBytes(new Span<byte>(buffer,SequentialBlock));
   for(long offset=0;offset<FileBytes;offset+=SequentialBlock){token.ThrowIfCancellationRequested();Transfer(h,buffer,SequentialBlock,true);}
   if(!FlushFileBuffers(h))throw Error("Prepare test file");
   int block=random?RandomBlock:SequentialBlock;
   long bytes=0,operations=0,offsetSeq=0;
   var watch=Stopwatch.StartNew();
   while(watch.Elapsed.TotalSeconds<10){
    token.ThrowIfCancellationRequested();
    long offset=random?rng.NextInt64(FileBytes/block)*block:offsetSeq;
    Seek(h,offset);Transfer(h,buffer,block,write);
    bytes+=block;operations++;
    offsetSeq=(offsetSeq+block)%FileBytes;
   }
   // Include final flush in write throughput; controller cache policy is not controlled.
   if(write&&!FlushFileBuffers(h))throw Error("Flush timed writes");
   watch.Stop();double seconds=watch.Elapsed.TotalSeconds;
   return new(Id,bytes/seconds/1e6,"MB/s","measured",Version,$"Windows volume {root}; {block} B; Q1T1; unbuffered; 1 GiB file; {seconds:F3} s; {operations/seconds:F1} IOPS; {bytes/1048576.0:F1} MiB transferred; write flush included; experimental");
  }finally{NativeMemory.AlignedFree(buffer);}
 }
}
