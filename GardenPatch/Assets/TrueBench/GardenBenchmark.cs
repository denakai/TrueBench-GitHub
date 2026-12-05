using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Playables;
using Unity.Profiling;
using UnityEngine.SceneManagement;

public sealed class GardenBenchmark : MonoBehaviour {
 const string Version="garden-0.5.5.2";
 const double Duration=45;
 string output;
 Camera camera;
 readonly List<float> times=new List<float>();
 readonly List<Transform> starts=new List<Transform>(), ends=new List<Transform>();
 readonly System.Diagnostics.Stopwatch clock=new System.Diagnostics.Stopwatch();
 [Serializable] public class Result {
  public string benchmark="TrueBench-DX11",version=Version,engine="Unity",engine_version,graphics_api,gpu,renderer="URP",status="failed",error,quality="TrueBench Ultra",timing="wall-clock render-loop intervals";
  public int width,height,frames_rendered,nominal_render_width,nominal_render_height; public float render_scale; public bool audio_muted;
  public double duration_seconds,average_fps,average_frame_time_ms,one_percent_low,point_one_percent_low;
  public float[] frame_times_ms;
  public int main_shadow_resolution,additional_shadow_resolution,shadow_cascades,texture_mipmap_limit,msaa_samples;
  public float shadow_distance,lod_bias; public string anisotropic_filtering,antialiasing;
  public bool draw_calls_available,triangles_available,gpu_timing_available;
  public long max_draw_calls,max_triangles; public int draw_samples,triangle_samples,gpu_timing_samples;
  public double mean_sampled_draw_calls,mean_sampled_triangles,mean_sampled_gpu_frame_ms;
 }
 [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)] static void Boot(){
  foreach(string arg in Environment.GetCommandLineArgs()) if(arg.StartsWith("--truebench-result=",StringComparison.Ordinal)){
   var go=new GameObject("TrueBench Garden Controller"); var c=go.AddComponent<GardenBenchmark>(); c.output=arg.Substring("--truebench-result=".Length); break;
  }
 }
 IEnumerator Start(){
  if(string.IsNullOrEmpty(output)) yield break;
  AudioListener.volume=0; AudioListener.pause=true; Application.runInBackground=true; Application.targetFrameRate=-1;
  int quality=Array.IndexOf(QualitySettings.names,"PC High");
  if(quality<0){Fail("PC High quality preset missing");yield break;}
  QualitySettings.SetQualityLevel(quality,true); QualitySettings.vSyncCount=0;
  Screen.SetResolution(1920,1080,FullScreenMode.Windowed);
  var pipeline=GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
  if(pipeline==null){Fail("URP pipeline missing");yield break;}
  if(pipeline.name!="TrueBenchUltra"){Fail("TrueBench Ultra pipeline missing; rebuild with TrueBench menu");yield break;}
  pipeline.renderScale=2f;
  if(Mathf.Abs(pipeline.renderScale-2f)>0.0001f){Fail("200% URP render scale unavailable");yield break;}
  QualitySettings.lodBias=4f;QualitySettings.maximumLODLevel=0;QualitySettings.globalTextureMipmapLimit=0;QualitySettings.anisotropicFiltering=AnisotropicFiltering.ForceEnable;
  if(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Direct3D11){Fail("Direct3D11 required");yield break;}
  if(SceneManager.GetActiveScene().name!="GardenScene"){Fail("GardenScene required");yield break;}
  // Reuse the sample's authored shot endpoints; cut between shots rather than flying through intervening walls.
  foreach(var root in SceneManager.GetActiveScene().GetRootGameObjects()){
   foreach(var t in root.GetComponentsInChildren<Transform>(true)) if(t.name=="CinematicTimeline"){
    foreach(var name in new[]{"Entrance","Pond","Bridge","Tree","Bamboo"}){
     var a=t.Find(name+" Start");var b=t.Find(name+" End");if(a!=null&&b!=null){starts.Add(a);ends.Add(b);}
    }
   }
  }
  if(starts.Count!=5){Fail("Authored Garden camera markers missing");yield break;}
  foreach(var d in FindObjectsByType<PlayableDirector>(FindObjectsInactive.Include,FindObjectsSortMode.None)){d.Stop();d.enabled=false;}
  foreach(var c in FindObjectsByType<Camera>(FindObjectsInactive.Include,FindObjectsSortMode.None))c.enabled=false;
  var go=new GameObject("TrueBench Camera");camera=go.AddComponent<Camera>();camera.fieldOfView=60;camera.nearClipPlane=.05f;camera.farClipPlane=500;camera.allowHDR=true;camera.allowDynamicResolution=false;
  var data=camera.GetUniversalAdditionalCameraData();data.renderPostProcessing=true;data.antialiasing=AntialiasingMode.SubpixelMorphologicalAntiAliasing;data.antialiasingQuality=AntialiasingQuality.High;
  foreach(var root in SceneManager.GetActiveScene().GetRootGameObjects()) foreach(var m in root.GetComponentsInChildren<MonoBehaviour>(true)) if(m!=null&&m.GetType().Name=="SceneMetaData"){
   var field=m.GetType().GetField("RendererIndex");if(field!=null)data.SetRenderer((int)field.GetValue(m));
  }
  Pose(0);yield return new WaitForSecondsRealtime(5);
  if(Screen.width!=1920||Screen.height!=1080){Fail("1920x1080 output unavailable");yield break;}
  clock.Restart();while(clock.Elapsed.TotalSeconds<5){Pose(clock.Elapsed.TotalSeconds/5*Duration);yield return null;}
  Pose(0);yield return new WaitForEndOfFrame();clock.Restart();double last=0;
  using var draws=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Draw Calls Count",1);
  using var triangles=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Triangles Count",1);
  var gpuFrames=new FrameTiming[1];double nextSample=0,drawSum=0,triangleSum=0,gpuSum=0;long maxDraw=0,maxTriangle=0;int nd=0,nt=0,ng=0;
  while(true){yield return new WaitForEndOfFrame();double now=clock.Elapsed.TotalSeconds;times.Add((float)((now-last)*1000));last=now;
   FrameTimingManager.CaptureFrameTimings();
   if(now>=nextSample){nextSample=now+.25;
    if(draws.Valid&&draws.Count>0&&draws.LastValue>0){long v=draws.LastValue;maxDraw=Math.Max(maxDraw,v);drawSum+=v;nd++;}
    if(triangles.Valid&&triangles.Count>0&&triangles.LastValue>0){long v=triangles.LastValue;maxTriangle=Math.Max(maxTriangle,v);triangleSum+=v;nt++;}
    if(FrameTimingManager.GetLatestTimings(1,gpuFrames)>0){double v=gpuFrames[0].gpuFrameTime;if(v>0&&!double.IsNaN(v)&&!double.IsInfinity(v)){gpuSum+=v;ng++;}}
   }
   if(now>=Duration)break;Pose(now);}
  clock.Stop();var r=BaseResult();if(r.width!=1920||r.height!=1080||Mathf.Abs(r.render_scale-2f)>0.0001f){Fail("Output resolution or render scale changed during benchmark");yield break;}r.status="completed";r.draw_calls_available=nd>0;r.triangles_available=nt>0;r.gpu_timing_available=ng>0;r.draw_samples=nd;r.triangle_samples=nt;r.gpu_timing_samples=ng;r.max_draw_calls=maxDraw;r.max_triangles=maxTriangle;r.mean_sampled_draw_calls=nd>0?drawSum/nd:0;r.mean_sampled_triangles=nt>0?triangleSum/nt:0;r.mean_sampled_gpu_frame_ms=ng>0?gpuSum/ng:0;r.duration_seconds=last;r.frames_rendered=times.Count;r.average_fps=times.Count/last;r.average_frame_time_ms=last*1000/times.Count;r.frame_times_ms=times.ToArray();var sorted=times.ToArray();Array.Sort(sorted);r.one_percent_low=Low(sorted,.01);r.point_one_percent_low=Low(sorted,.001);Write(r,0);
 }
 void Pose(double seconds){double shot=Math.Min(4.999999,Math.Max(0,seconds/9));int i=(int)shot;float t=(float)(shot-i);t=t*t*(3-2*t);camera.transform.SetPositionAndRotation(Vector3.Lerp(starts[i].position,ends[i].position,t),Quaternion.Slerp(starts[i].rotation,ends[i].rotation,t));}
 static double Low(float[] sorted,double fraction){int n=Math.Max(1,(int)Math.Ceiling(sorted.Length*fraction));double sum=0;for(int i=sorted.Length-n;i<sorted.Length;i++)sum+=sorted[i];return 1000*n/sum;}
 Result BaseResult(){var p=GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;return new Result{engine_version=Application.unityVersion,graphics_api=SystemInfo.graphicsDeviceType.ToString(),gpu=SystemInfo.graphicsDeviceName,width=Screen.width,height=Screen.height,render_scale=p==null?0:p.renderScale,nominal_render_width=p==null?0:Mathf.RoundToInt(Screen.width*p.renderScale),nominal_render_height=p==null?0:Mathf.RoundToInt(Screen.height*p.renderScale),audio_muted=AudioListener.volume==0,main_shadow_resolution=p==null?0:p.mainLightShadowmapResolution,additional_shadow_resolution=p==null?0:p.additionalLightsShadowmapResolution,shadow_cascades=p==null?0:p.shadowCascadeCount,shadow_distance=p==null?0:p.shadowDistance,msaa_samples=p==null?0:p.msaaSampleCount,lod_bias=QualitySettings.lodBias,texture_mipmap_limit=QualitySettings.globalTextureMipmapLimit,anisotropic_filtering=QualitySettings.anisotropicFiltering.ToString(),antialiasing=camera==null?"":camera.GetUniversalAdditionalCameraData().antialiasing.ToString()};}
 void Fail(string why){var r=BaseResult();r.error=why;Write(r,1);}
 void Write(Result r,int code){try{File.WriteAllText(output,JsonUtility.ToJson(r));}catch(Exception e){Debug.LogException(e);code=1;}Application.Quit(code);}
}
