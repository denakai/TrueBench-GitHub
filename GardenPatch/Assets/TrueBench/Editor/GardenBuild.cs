using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using System.IO;
public static class GardenBuild {
 const string Folder="Assets/TrueBench/Ultra";
 static void SetInt(SerializedObject o,string name,int value){var p=o.FindProperty(name);if(p==null)throw new System.Exception("Missing URP setting: "+name);p.intValue=value;}
 static void SetFloat(SerializedObject o,string name,float value){var p=o.FindProperty(name);if(p==null)throw new System.Exception("Missing URP setting: "+name);p.floatValue=value;}
 static void SetBool(SerializedObject o,string name,bool value){var p=o.FindProperty(name);if(p==null)throw new System.Exception("Missing URP setting: "+name);p.boolValue=value;}
 static void SetEnum(SerializedObject o,string name,string value){var p=o.FindProperty(name);if(p==null)throw new System.Exception("Missing URP setting: "+name);int i=System.Array.IndexOf(p.enumNames,value);if(i<0)throw new System.Exception("Missing enum value: "+name+" "+value);p.enumValueIndex=i;}
 static T Copy<T>(string source,string dest) where T:UnityEngine.Object {
  var existing=AssetDatabase.LoadAssetAtPath<T>(dest);if(existing!=null)return existing;
  if(!AssetDatabase.CopyAsset(source,dest))throw new System.Exception("Cannot clone "+source);
  return AssetDatabase.LoadAssetAtPath<T>(dest);
 }
 static void Configure(){
  if(!AssetDatabase.IsValidFolder(Folder))AssetDatabase.CreateFolder("Assets/TrueBench","Ultra");
  var pipeline=Copy<UniversalRenderPipelineAsset>("Assets/Settings/PC/PC_High.asset",Folder+"/TrueBenchUltra.asset");
  var renderer=Copy<UniversalRendererData>("Assets/Settings/PC/PC_High_Renderer.asset",Folder+"/TrueBenchUltraRenderer.asset");
  var p=new SerializedObject(pipeline);
  SetInt(p,"m_MainLightShadowmapResolution",4096);SetInt(p,"m_AdditionalLightsShadowmapResolution",8192);
  SetInt(p,"m_AdditionalLightsShadowResolutionTierLow",512);SetInt(p,"m_AdditionalLightsShadowResolutionTierMedium",1024);SetInt(p,"m_AdditionalLightsShadowResolutionTierHigh",2048);
  SetFloat(p,"m_RenderScale",2f);SetFloat(p,"m_ShadowDistance",100f);SetInt(p,"m_ShadowCascadeCount",4);SetInt(p,"m_AdditionalLightsPerObjectLimit",8);
  SetInt(p,"m_OpaqueDownsampling",0);SetInt(p,"m_ColorGradingLutSize",64);SetBool(p,"m_UseAdaptivePerformance",false);
  p.FindProperty("m_RendererDataList").GetArrayElementAtIndex(0).objectReferenceValue=renderer;
  p.ApplyModifiedPropertiesWithoutUndo();EditorUtility.SetDirty(pipeline);
  bool found=false;
  foreach(var feature in renderer.rendererFeatures){if(feature==null||feature.GetType().Name!="ScreenSpaceAmbientOcclusion")continue;
   var s=new SerializedObject(feature);SetEnum(s,"m_Settings.Samples","High");SetEnum(s,"m_Settings.BlurQuality","High");SetBool(s,"m_Settings.Downsample",false);s.ApplyModifiedPropertiesWithoutUndo();EditorUtility.SetDirty(feature);found=true;
  }
  if(!found)throw new System.Exception("Garden SSAO feature missing");
  EditorUtility.SetDirty(renderer);
  int quality=System.Array.IndexOf(QualitySettings.names,"PC High");if(quality<0)throw new System.Exception("PC High quality missing");
  int previous=QualitySettings.GetQualityLevel();QualitySettings.SetQualityLevel(quality,true);QualitySettings.renderPipeline=pipeline;QualitySettings.SetQualityLevel(previous,true);
  PlayerSettings.enableFrameTimingStats=true;
  AssetDatabase.SaveAssets();
 }
 [MenuItem("TrueBench/Build Garden DX11")]
 public static void Build(){
  const string scene="Assets/Scenes/Garden/GardenScene.unity";
  if(!File.Exists(scene))throw new System.Exception("Garden scene missing");
  string path=EditorUtility.SaveFilePanel("Export Garden Ultra 200% benchmark", "C:/TrueBench/publish/Graphics/DX11", "TrueBench-DX11", "exe");if(string.IsNullOrEmpty(path))return;
  Configure();
  var target=BuildTarget.StandaloneWindows64;
  PlayerSettings.SetUseDefaultGraphicsAPIs(target,false);PlayerSettings.SetGraphicsAPIs(target,new[]{GraphicsDeviceType.Direct3D11});
  var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{scene},locationPathName=path,target=target,options=BuildOptions.None});
  if(report.summary.result!=BuildResult.Succeeded)throw new System.Exception("Garden build failed: "+report.summary.result);
  Debug.Log("TrueBench Garden Ultra exported: "+path);
 }
}
