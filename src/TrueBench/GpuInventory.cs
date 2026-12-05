using System.Runtime.InteropServices;
namespace TrueBench;
internal static class GpuInventory {
 [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid iid,out IntPtr factory);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int EnumAdapters(IntPtr self,uint index,out IntPtr adapter);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetDesc(IntPtr self,out Desc desc);
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct Desc {
  [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Description;
  public uint VendorId,DeviceId,SubSysId,Revision;
  public UIntPtr DedicatedVideoMemory,DedicatedSystemMemory,SharedSystemMemory;
  public uint LuidLow;public int LuidHigh; public uint Flags;
 }
 static T Method<T>(IntPtr ptr,int slot) where T:Delegate =>Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(ptr),slot*IntPtr.Size));
 public static string[] Read(){var result=new List<string>();IntPtr factory=IntPtr.Zero;try{var iid=new Guid("770aae78-f26f-4dba-a829-253c83d1b387");if(CreateDXGIFactory1(ref iid,out factory)<0||factory==IntPtr.Zero)return result.ToArray();var enumerate=Method<EnumAdapters>(factory,12);for(uint i=0;i<64;i++){if(enumerate(factory,i,out var adapter)<0)break;try{if(Method<GetDesc>(adapter,10)(adapter,out var d)>=0&&(d.Flags&2)==0)result.Add($"{d.Description.Trim()} · dedicated {d.DedicatedVideoMemory.ToUInt64()/1073741824.0:0.##} GiB · shared limit {d.SharedSystemMemory.ToUInt64()/1073741824.0:0.##} GiB");}finally{Marshal.Release(adapter);}}}catch(Exception){/* WMI fallback remains available */}finally{if(factory!=IntPtr.Zero)Marshal.Release(factory);}return result.ToArray();}
}
