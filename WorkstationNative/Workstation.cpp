#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <d3d11.h>
#include <dxgi1_6.h>
#include <d3dcompiler.h>
#include <wrl/client.h>
#include <algorithm>
#include <chrono>
#include <cmath>
#include <cstdint>
#include <cstring>
#include <iostream>
#include <iomanip>
#include <stdexcept>
#include <string>
#include <vector>
#include <fstream>
#include "PathTrace.h"
using Microsoft::WRL::ComPtr;
using Clock=std::chrono::steady_clock;
void check(HRESULT h){if(FAILED(h))throw std::runtime_error("HRESULT "+std::to_string(static_cast<unsigned>(h)));}
std::string quote(std::string s){std::string r="\"";for(unsigned char c:s){if(c=='"'||c=='\\')r+='\\';if(c>=32)r+=char(c);}return r+'"';}
std::string utf8(const wchar_t* w){int n=WideCharToMultiByte(CP_UTF8,0,w,-1,nullptr,0,nullptr,nullptr);if(n<=1)return {};std::string s(n,'\0');WideCharToMultiByte(CP_UTF8,0,w,-1,s.data(),n,nullptr,nullptr);s.pop_back();return s;}
const char* common=R"(
StructuredBuffer<uint> A:register(t0); RWStructuredBuffer<uint> B:register(u0);
float val(uint i){return float(A[i]&255u)/256.0;}
)";
const char* matrix=R"(
groupshared float X[16][16],Y[16][16];
[numthreads(16,16,1)] void main(uint3 g:SV_GroupID,uint3 l:SV_GroupThreadID,uint3 p:SV_DispatchThreadID){float s=0;for(uint t=0;t<32;t++){X[l.y][l.x]=val(p.y*512+t*16+l.x);Y[l.y][l.x]=val(262144+(t*16+l.y)*512+p.x);GroupMemoryBarrierWithGroupSync();[unroll] for(uint k=0;k<16;k++)s+=X[l.y][k]*Y[k][l.x];GroupMemoryBarrierWithGroupSync();}B[p.y*512+p.x]=asuint(s);})";
const char* image=R"(
[numthreads(16,16,1)] void main(uint3 p:SV_DispatchThreadID){float s=0;[unroll]for(int y=-2;y<=2;y++)[unroll]for(int x=-2;x<=2;x++){uint ix=uint(clamp(int(p.x)+x,0,1023));uint iy=uint(clamp(int(p.y)+y,0,1023));s+=val(iy*1024+ix)*float((3-abs(x))*(3-abs(y)));}B[p.y*1024+p.x]=asuint(s/81.0);})";
const char* particle=R"(
[numthreads(256,1,1)] void main(uint3 p:SV_DispatchThreadID){uint i=p.x;float x=val(i),v=val(i+262144)-0.5;[loop]for(uint j=0;j<32;j++){float neighbor=val((i+j*7919u)&262143u);v=(v+(neighbor-x)*0.03125)*0.984375;x+=v*0.0625;}B[i]=asuint(x);})";
const char* readsh=R"(
[numthreads(256,1,1)] void main(uint3 p:SV_DispatchThreadID){uint s=0;uint i=p.x;[unroll]for(uint j=0;j<16;j++)s+=A[(i/256)*4096+(i%256)+j*256];B[i]=s;})";
const char* writesh=R"(
[numthreads(256,1,1)] void main(uint3 p:SV_DispatchThreadID,uint3 g:SV_GroupID){uint i=p.x;[unroll]for(uint j=0;j<16;j++){uint k=g.x*4096+(i%256)+j*256;B[k]=k*1664525u+1013904223u;}})";
const char* copysh=R"(
[numthreads(256,1,1)] void main(uint3 p:SV_DispatchThreadID,uint3 g:SV_GroupID){[unroll]for(uint j=0;j<16;j++){uint k=g.x*4096+(p.x%256)+j*256;B[k]=A[k];}})";
uint32_t input(uint32_t i){i^=i>>16;i*=0x7feb352du;i^=i>>15;i*=0x846ca68bu;return i^(i>>16);}
#include "Viewport.h"
int main(int argc,char**argv){try{
 if(argc<2||argc>3)throw std::runtime_error("Expected workload name");std::string test=argv[1];
 const uint32_t mem=33554432; // fixed 128 MiB per buffer
 uint32_t na=0,nb=0,gx=0,gy=1;double work=0,target=5;std::string unit;const char* shader=nullptr;
 if(test=="viewport_shaded"||test=="viewport_wire"||test=="viewport_edges"){}
 else if(test=="pathtrace"){na=320*180;nb=na*3;gx=40;gy=23;work=na*4.0/1e6;target=25;unit="MPaths/s";shader=pathsh;}
 else if(test=="matrix"){na=524288;nb=262144;gx=gy=32;work=2.0*512*512*512/1e9;target=10;unit="GFLOPS";shader=matrix;}
 else if(test=="image"){na=nb=1048576;gx=gy=64;work=nb/1e6;target=10;unit="MPixels/s";shader=image;}
 else if(test=="particle"){na=524288;nb=262144;gx=1024;work=nb*32.0/1e6;target=10;unit="MUpdates/s";shader=particle;}
 else if(test=="read"){na=mem;nb=mem/16;gx=8192;work=na*4.0/1e9;unit="GB/s";shader=readsh;}
 else if(test=="write"){na=1;nb=mem;gx=8192;work=nb*4.0/1e9;unit="GB/s";shader=writesh;}
 else if(test=="copy"){na=nb=mem;gx=8192;work=2.0*na*4/1e9;unit="GB/s";shader=copysh;}else throw std::runtime_error("Unknown workload");
 ComPtr<IDXGIFactory1> factory;check(CreateDXGIFactory1(IID_PPV_ARGS(&factory)));ComPtr<IDXGIAdapter1> adapter;DXGI_ADAPTER_DESC1 desc{};ComPtr<IDXGIFactory6> f6;
 if(SUCCEEDED(factory.As(&f6))){for(UINT i=0;f6->EnumAdapterByGpuPreference(i,DXGI_GPU_PREFERENCE_HIGH_PERFORMANCE,IID_PPV_ARGS(&adapter))==S_OK;i++){check(adapter->GetDesc1(&desc));if(!(desc.Flags&DXGI_ADAPTER_FLAG_SOFTWARE))break;adapter.Reset();}}
 else {for(UINT i=0;factory->EnumAdapters1(i,&adapter)==S_OK;i++){check(adapter->GetDesc1(&desc));if(!(desc.Flags&DXGI_ADAPTER_FLAG_SOFTWARE))break;adapter.Reset();}}
 if(!adapter)throw std::runtime_error("No hardware adapter");
 ComPtr<ID3D11Device> dev;ComPtr<ID3D11DeviceContext> ctx;D3D_FEATURE_LEVEL requested=D3D_FEATURE_LEVEL_11_0,actual;HRESULT hr=D3D11CreateDevice(adapter.Get(),D3D_DRIVER_TYPE_UNKNOWN,nullptr,0,&requested,1,D3D11_SDK_VERSION,&dev,&actual,&ctx);
 if(hr==DXGI_ERROR_UNSUPPORTED||hr==E_INVALIDARG){std::cout<<"{\"status\":\"unsupported\",\"error\":\"Feature level 11_0 unavailable\"}";return 0;}check(hr);
 if(test=="viewport_shaded"||test=="viewport_wire"||test=="viewport_edges")return viewport(test,dev.Get(),ctx.Get(),desc,argc==3?argv[2]:nullptr);
 std::vector<uint32_t> a(na);for(uint32_t i=0;i<na;i++)a[i]=input(i);
 auto buffer=[&](uint32_t n,UINT bind,const void* data){D3D11_BUFFER_DESC d{};d.ByteWidth=n*4;d.Usage=D3D11_USAGE_DEFAULT;d.BindFlags=bind;d.MiscFlags=D3D11_RESOURCE_MISC_BUFFER_STRUCTURED;d.StructureByteStride=4;D3D11_SUBRESOURCE_DATA init{};init.pSysMem=data;ComPtr<ID3D11Buffer>b;check(dev->CreateBuffer(&d,data?&init:nullptr,&b));return b;};
 auto ab=buffer(na,D3D11_BIND_SHADER_RESOURCE,a.data()),bb=buffer(nb,D3D11_BIND_UNORDERED_ACCESS,nullptr);ComPtr<ID3D11ShaderResourceView> srv;ComPtr<ID3D11UnorderedAccessView> uav;D3D11_SHADER_RESOURCE_VIEW_DESC sv{};sv.Format=DXGI_FORMAT_UNKNOWN;sv.ViewDimension=D3D11_SRV_DIMENSION_BUFFER;sv.Buffer.NumElements=na;check(dev->CreateShaderResourceView(ab.Get(),&sv,&srv));D3D11_UNORDERED_ACCESS_VIEW_DESC uv{};uv.Format=DXGI_FORMAT_UNKNOWN;uv.ViewDimension=D3D11_UAV_DIMENSION_BUFFER;uv.Buffer.NumElements=nb;check(dev->CreateUnorderedAccessView(bb.Get(),&uv,&uav));
 std::string source=std::string(common)+shader;ComPtr<ID3DBlob> code,errors;hr=D3DCompile(source.data(),source.size(),nullptr,nullptr,nullptr,"main","cs_5_0",D3DCOMPILE_OPTIMIZATION_LEVEL3,0,&code,&errors);if(FAILED(hr))throw std::runtime_error(errors?static_cast<char*>(errors->GetBufferPointer()):"Shader compile failed");ComPtr<ID3D11ComputeShader> cs;check(dev->CreateComputeShader(code->GetBufferPointer(),code->GetBufferSize(),nullptr,&cs));ctx->CSSetShader(cs.Get(),nullptr,0);ctx->CSSetShaderResources(0,1,srv.GetAddressOf());ctx->CSSetUnorderedAccessViews(0,1,uav.GetAddressOf(),nullptr);
 auto query=[&](D3D11_QUERY type){D3D11_QUERY_DESC d{type,0};ComPtr<ID3D11Query> q;check(dev->CreateQuery(&d,&q));return q;};auto dis=query(D3D11_QUERY_TIMESTAMP_DISJOINT),start=query(D3D11_QUERY_TIMESTAMP),end=query(D3D11_QUERY_TIMESTAMP);
 auto get=[&](ID3D11Query* q,void* p,UINT n){auto t=Clock::now();for(;;){auto h=ctx->GetData(q,p,n,0);if(h==S_OK)return;check(h);if(std::chrono::duration<double>(Clock::now()-t).count()>15)throw std::runtime_error("GPU query timeout");Sleep(0);}};
 unsigned rejected=0;auto batch=[&](unsigned count){ctx->Begin(dis.Get());ctx->End(start.Get());for(unsigned i=0;i<count;i++){ctx->Dispatch(gx,gy,1);ID3D11UnorderedAccessView* empty=nullptr;ctx->CSSetUnorderedAccessViews(0,1,&empty,nullptr);ctx->CSSetUnorderedAccessViews(0,1,uav.GetAddressOf(),nullptr);}ctx->End(end.Get());ctx->End(dis.Get());ctx->Flush();D3D11_QUERY_DATA_TIMESTAMP_DISJOINT d{};UINT64 s=0,e=0;get(dis.Get(),&d,sizeof d);get(start.Get(),&s,sizeof s);get(end.Get(),&e,sizeof e);if(d.Disjoint||!d.Frequency||e<=s){rejected++;return 0.0;}return double(e-s)/d.Frequency;};
 double pilot=batch(1);if(pilot<=0)pilot=batch(1);if(pilot<=0)throw std::runtime_error("No valid timestamps");unsigned count=unsigned(std::clamp(0.025/pilot,1.0,64.0));auto warm=Clock::now();do{batch(count);}while(std::chrono::duration<double>(Clock::now()-warm).count()<1.5);
 auto snapshot=[&](){ID3D11UnorderedAccessView* empty=nullptr;ctx->CSSetUnorderedAccessViews(0,1,&empty,nullptr);D3D11_BUFFER_DESC d{};d.ByteWidth=nb*4;d.Usage=D3D11_USAGE_STAGING;d.CPUAccessFlags=D3D11_CPU_ACCESS_READ;ComPtr<ID3D11Buffer> b;check(dev->CreateBuffer(&d,nullptr,&b));ctx->CopyResource(b.Get(),bb.Get());D3D11_MAPPED_SUBRESOURCE m{};check(ctx->Map(b.Get(),0,D3D11_MAP_READ,0,&m));std::vector<uint32_t> v(nb);memcpy(v.data(),m.pData,nb*4);ctx->Unmap(b.Get(),0);ctx->CSSetUnorderedAccessViews(0,1,uav.GetAddressOf(),nullptr);return v;};
 std::vector<uint32_t> baseline;if(test=="pathtrace")baseline=snapshot();
 std::vector<double> times;double sum=0;auto begin=Clock::now();do{double t=batch(count);if(t>0){sum+=t;times.push_back(t);}if(std::chrono::duration<double>(Clock::now()-begin).count()>target*4+15)throw std::runtime_error("Insufficient valid GPU timing");}while(sum<target);double wall=std::chrono::duration<double>(Clock::now()-begin).count();
 ID3D11UnorderedAccessView* nullU=nullptr;ctx->CSSetUnorderedAccessViews(0,1,&nullU,nullptr);D3D11_BUFFER_DESC sd{};sd.ByteWidth=nb*4;sd.Usage=D3D11_USAGE_STAGING;sd.CPUAccessFlags=D3D11_CPU_ACCESS_READ;ComPtr<ID3D11Buffer> staging;check(dev->CreateBuffer(&sd,nullptr,&staging));ctx->CopyResource(staging.Get(),bb.Get());D3D11_MAPPED_SUBRESOURCE mapped{};check(ctx->Map(staging.Get(),0,D3D11_MAP_READ,0,&mapped));auto out=static_cast<const uint32_t*>(mapped.pData);auto val=[&](uint32_t i){return float(a[i]&255)/256.f;};unsigned samples=0;bool ok=true;
 double previewSeconds=0, previewMean=0;unsigned previewSpp=0;
 double meanRadiance=0;unsigned litPixels=0;uint64_t imageHash=14695981039346656037ull;
 if(test=="pathtrace"){
  for(uint32_t j=0;j<nb;j++){float f;memcpy(&f,out+j,4);ok&=std::isfinite(f)&&f>=0&&f<=9.001f&&out[j]==baseline[j];meanRadiance+=f;imageHash=(imageHash^out[j])*1099511628211ull;samples++;}
  for(uint32_t j=0;j<nb;j+=3)if(out[j]||out[j+1]||out[j+2])litPixels++;
  meanRadiance/=nb;ok&=litPixels>na/100&&meanRadiance>0.001&&meanRadiance<8;
  // The full stochastic image is checked for finite range and exact same-device repeatability, not a CPU reference render.

 }else for(uint32_t j=0;j<nb;j+=(test=="read"||test=="write"||test=="copy")?1:std::max(1u,nb/257)){samples++;if(test=="read"){uint32_t s=0;for(uint32_t k=0;k<16;k++)s+=a[(j/256)*4096+j%256+k*256];ok&=out[j]==s;}else if(test=="write")ok&=out[j]==j*1664525u+1013904223u;else if(test=="copy")ok&=out[j]==a[j];else{float expect=0;if(test=="matrix"){for(uint32_t k=0;k<512;k++)expect+=val(j/512*512+k)*val(262144+k*512+j%512);}else if(test=="image"){for(int y=-2;y<=2;y++)for(int x=-2;x<=2;x++)expect+=val(std::clamp(int(j/1024)+y,0,1023)*1024+std::clamp(int(j%1024)+x,0,1023))*float((3-abs(x))*(3-abs(y)));expect/=81;}else{float x=val(j),v=val(j+262144)-0.5f;for(uint32_t k=0;k<32;k++){v=(v+(val((j+k*7919u)&262143u)-x)*0.03125f)*0.984375f;x+=v*0.0625f;}expect=x;}float got;memcpy(&got,out+j,4);ok&=std::isfinite(got)&&std::abs(got-expect)<=0.0005f*std::max(1.f,std::abs(expect));}}
 ctx->Unmap(staging.Get(),0);if(!ok)throw std::runtime_error("Output verification failed");
 // Preview only: keep the timed shader, seed buffer and measurements untouched until verification finishes.
 if(test=="pathtrace"&&argc==3){
  auto previewStart=Clock::now();std::vector<double> accum(nb,0.0);
  std::vector<uint32_t> seeds(na);
  for(uint32_t pass=0;pass<128;pass++){
   // Unique odd seeds: invertible mixing modulo 2^31, then append low bit.
   for(uint32_t i=0;i<na;i++){uint32_t k=pass*na+i;k^=k>>16;k=(k*0x7feb352du)&0x7fffffffu;k^=k>>15;k=(k*0x846ca68bu)&0x7fffffffu;k^=k>>16;seeds[i]=(k<<1)|1u;}
   ID3D11ShaderResourceView* emptyS=nullptr;
   ctx->CSSetShaderResources(0,1,&emptyS);ctx->UpdateSubresource(ab.Get(),0,nullptr,seeds.data(),0,0);
   ctx->CSSetShaderResources(0,1,srv.GetAddressOf());ctx->CSSetUnorderedAccessViews(0,1,uav.GetAddressOf(),nullptr);
   ctx->Dispatch(gx,gy,1);auto pixels=snapshot();
   for(uint32_t j=0;j<nb;j++){float f;memcpy(&f,pixels.data()+j,4);if(!std::isfinite(f)||f<0||f>9.001f)throw std::runtime_error("Invalid preview radiance");accum[j]+=f;}
   previewSpp+=4;
   // Bound extra work on slow legacy GPUs. Report the actual sample count.
   if(std::chrono::duration<double>(Clock::now()-previewStart).count()>=30)break;
  }
  const double passes=previewSpp/4.0;for(double& f:accum){f/=passes;previewMean+=f;}previewMean/=nb;
  std::ofstream bmp(argv[2],std::ios::binary);if(!bmp)throw std::runtime_error("Cannot write preview");
  auto put=[&](uint32_t v,int n){for(int i=0;i<n;i++)bmp.put(char(v>>(8*i)));};
  bmp.write("BM",2);put(54+320*180*3,4);put(0,4);put(54,4);put(40,4);put(320,4);put(180,4);put(1,2);put(24,2);put(0,4);put(320*180*3,4);for(int i=0;i<4;i++)put(0,4);
  for(int y=179;y>=0;y--)for(int x=0;x<320;x++)for(int c=2;c>=0;c--){double f=accum[(y*320+x)*3+c];bmp.put(char(std::clamp(int(std::pow(f/(1+f),1.0/2.2)*255+0.5),0,255)));}
  bmp.close();if(!bmp)throw std::runtime_error("Preview write failed");previewSeconds=std::chrono::duration<double>(Clock::now()-previewStart).count();
 }
 double value=work*count*times.size()/sum;std::cout<<std::setprecision(12)<<"{\"status\":\"completed\",\"version\":"<<quote(test=="pathtrace"?"pathtrace-0.6.1":"workstation-0.6.0")<<",\"test\":"<<quote(test)<<",\"gpu\":"<<quote(utf8(desc.Description))<<",\"vendor_id\":"<<desc.VendorId<<",\"device_id\":"<<desc.DeviceId<<",\"luid_low\":"<<desc.AdapterLuid.LowPart<<",\"luid_high\":"<<desc.AdapterLuid.HighPart<<",\"api\":\"D3D11 cs_5_0\",\"value\":"<<value<<",\"unit\":"<<quote(unit)<<",\"gpu_seconds\":"<<sum<<",\"wall_seconds\":"<<wall<<",\"dispatches_per_batch\":"<<count<<",\"work_per_dispatch\":"<<work<<",\"input_bytes\":"<<na*4ull<<",\"output_bytes\":"<<nb*4ull<<",\"verified_samples\":"<<samples<<",\"rejected_batches\":"<<rejected;if(test=="pathtrace")std::cout<<",\"width\":320,\"height\":180,\"samples_per_pixel\":4,\"max_bounces\":5,\"mean_radiance\":"<<meanRadiance<<",\"lit_pixels\":"<<litPixels<<",\"image_hash\":"<<quote(std::to_string(imageHash))<<",\"repeat_verified\":true,\"preview_version\":\"preview-0.6.1.1\",\"preview_target_spp\":512,\"preview_spp\":"<<previewSpp<<",\"preview_wall_seconds\":"<<previewSeconds<<",\"preview_mean_radiance\":"<<previewMean;std::cout<<",\"batch_seconds\":[";for(size_t i=0;i<times.size();i++){if(i)std::cout<<',';std::cout<<times[i];}std::cout<<"]}";return 0;
 }catch(const std::exception&e){std::cout<<"{\"status\":\"failed\",\"error\":"<<quote(e.what())<<"}";return 1;}}
