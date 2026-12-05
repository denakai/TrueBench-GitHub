#include "TrueBenchUnrealSubsystem.h"
#include "Camera/CameraActor.h"
#include "Camera/CameraComponent.h"
#include "Engine/Engine.h"
#include "Engine/GameViewportClient.h"
#include "UnrealClient.h"
#include "Engine/World.h"
#include "GameFramework/PlayerController.h"
#include "GameFramework/GameUserSettings.h"
#include "GameFramework/HUD.h"
#include "Blueprint/WidgetLayoutLibrary.h"
#include "Components/WidgetComponent.h"
#include "Components/TextRenderComponent.h"
#include "Components/BrushComponent.h"
#include "Components/PrimitiveComponent.h"
#include "ShaderPipelineCache.h"
#include "EngineUtils.h"
#include "HAL/IConsoleManager.h"
#include "HAL/PlatformMisc.h"
#include "HAL/PlatformTime.h"
#include "Misc/CommandLine.h"
#include "Misc/Parse.h"
#include "Misc/FileHelper.h"
#include "Misc/EngineVersion.h"
#include "RHI.h"
#include "DynamicRHI.h"
#include "Dom/JsonObject.h"
#include "Serialization/JsonSerializer.h"
#include "Serialization/JsonWriter.h"
namespace {
struct FPose { FVector P; FRotator R; };
const FPose Poses[] = {
 {FVector(88748.60504, -2699.75141, 2907.50554), FRotator(-44.0, -125.2, -0.0)},
 {FVector(89361.04466, -1849.96473, 2293.25409), FRotator(-20.6, -121.2, -0.0)},
 {FVector(92384.36994, -2272.39768, 2240.44314), FRotator(-16.0, -129.2, -0.0)},
 {FVector(90943.07361, -7079.308, 2560.40219), FRotator(-16.8, 101.00001, -0.0)},
 {FVector(89623.87412, -6457.08909, 3273.25846), FRotator(-47.8, 85.80001, -0.0)},
 {FVector(88966.83615, -2657.11567, 1819.88588), FRotator(21.6, -66.2, -0.0)},
 {FVector(85640.7888, -4018.66811, 1948.97614), FRotator(-3.2, 13.6, -0.0)},
 {FVector(89296.76134, -9027.36579, 1910.73626), FRotator(7.6, 82.8, -0.0)}
};
void Set(const TCHAR* Name, float Value) { if(auto* C=IConsoleManager::Get().FindConsoleVariable(Name)) C->Set(Value, ECVF_SetByCode); }
// Benchmark world only. Do not modify map assets or disable logging.
void CleanPresentation(UWorld* W, APlayerController* PC) {
 PC->ConsoleCommand(TEXT("DisableAllScreenMessages"), false);
 PC->bShowMouseCursor=false;
 if(AHUD* HUD=PC->GetHUD()) HUD->bShowHUD=false;
 if(GEngine) {
  GEngine->bEnableOnScreenDebugMessagesDisplay=false;
  if(GEngine->GameViewport) GEngine->GameViewport->SetIgnoreInput(true);
 }
 // World-space and screen-space widget components are separate from viewport UMG.
 for(TActorIterator<AActor> It(W); It; ++It) {
  AActor* Actor=*It;
  const FString ClassName=Actor->GetClass()->GetName();
  // Exact helper classes from the original scene export. Do not hide PCG generators.
  const bool IsHelper=ClassName==TEXT("TextRenderActor") || ClassName==TEXT("BP_DroneInstructions_C") || ClassName==TEXT("Circle_Helper_C") || ClassName==TEXT("CircleGizmo_C") || ClassName==TEXT("BP_PCG_LocationMarker_C");
  TArray<UPrimitiveComponent*> Primitives;
  Actor->GetComponents<UPrimitiveComponent>(Primitives);
  for(UPrimitiveComponent* Component:Primitives) {
   if(!IsValid(Component)) continue;
   const bool IsVisualization=IsHelper || Component->IsA<UTextRenderComponent>() || (ClassName==TEXT("PCGVolume") && Component->IsA<UBrushComponent>());
   if(IsVisualization) {
    if(Component->IsVisible()) UE_LOG(LogTemp,Display,TEXT("TrueBench hiding visualization: %s"),*Component->GetPathName());
    Component->SetVisibility(false); Component->SetHiddenInGame(true);
   }
  }
  TArray<UWidgetComponent*> Widgets;
  It->GetComponents<UWidgetComponent>(Widgets);
  for(UWidgetComponent* Widget:Widgets) {
   if(IsValid(Widget)) { Widget->SetVisibility(false); Widget->SetHiddenInGame(true); }
  }
 }
 UWidgetLayoutLibrary::RemoveAllWidgets(W);
}
float Read(const TCHAR* Name) { if(auto* C=IConsoleManager::Get().FindConsoleVariable(Name)) return C->GetFloat(); return -1; }
}
bool UTrueBenchUnrealSubsystem::ShouldCreateSubsystem(UObject* Outer) const {
 const UWorld* W=Cast<UWorld>(Outer);
 return Super::ShouldCreateSubsystem(Outer) && W && W->WorldType==EWorldType::Game && FParse::Param(FCommandLine::Get(),TEXT("truebench"));
}
void UTrueBenchUnrealSubsystem::Tick(float DeltaTime) {
 if(Finished) return;
 UWorld* W=GetWorld(); if(!W || !W->HasBegunPlay()) return;
 APlayerController* PC=W->GetFirstPlayerController(); if(!PC) return;
 const double Now=FPlatformTime::Seconds();
 if(!Started) {
  Started=true; Start=Now;
  FParse::Value(FCommandLine::Get(),TEXT("truebench-result="),ResultPath);
  if(ResultPath.IsEmpty()) { Finish(TEXT("failed"),TEXT("Missing result path")); return; }
  if(!W->GetMapName().Contains(TEXT("ElectricDreams_PCGCloseRange"))) { Finish(TEXT("failed"),TEXT("Wrong map")); return; }
  if(!GDynamicRHI || RHIGetInterfaceType()!=ERHIInterfaceType::D3D12) { Finish(TEXT("failed"),TEXT("DX12 required")); return; }
  // A false engine capability is not proof that the physical adapter lacks DXR.
  if(!GRHISupportsRayTracing || Read(TEXT("r.RayTracing"))!=1) { Finish(TEXT("failed"),TEXT("Hardware ray tracing unavailable or disabled in this runtime")); return; }
  if(GEngine && GEngine->GetGameUserSettings()) {
   auto* Settings=GEngine->GetGameUserSettings(); Settings->SetOverallScalabilityLevel(3); Settings->SetScreenResolution(FIntPoint(1920,1080)); Settings->SetFullscreenMode(EWindowMode::Windowed); Settings->SetVSyncEnabled(false); Settings->SetDynamicResolutionEnabled(false); Settings->SetFrameRateLimit(0); Settings->ApplySettings(false);
  }
  Set(TEXT("r.ScreenPercentage"),100); Set(TEXT("r.SecondaryScreenPercentage.GameViewport"),100); Set(TEXT("r.DynamicRes.OperationMode"),0); Set(TEXT("r.VSync"),0); Set(TEXT("t.MaxFPS"),0); Set(TEXT("r.Lumen.HardwareRayTracing"),1); Set(TEXT("r.AntiAliasingMethod"),4);
  PC->SetIgnoreMoveInput(true); PC->SetIgnoreLookInput(true); PC->bShowMouseCursor=false;
  CleanPresentation(W,PC);
  Camera=W->SpawnActor<ACameraActor>(Poses[0].P,Poses[0].R); if(!Camera){Finish(TEXT("failed"),TEXT("Cannot spawn camera"));return;}
  Camera->GetCameraComponent()->SetFieldOfView(90); PC->SetViewTarget(Camera);
  Samples.Reserve(65536); return;
 }
 if(!Camera){Finish(TEXT("failed"),TEXT("Camera lost"));return;}
 if(!Measuring) {
  PC->SetViewTarget(Camera);
  const uint32 Pending=FShaderPipelineCache::NumPrecompilesRemaining();
  PeakPendingBefore=FMath::Max(PeakPendingBefore,Pending);
  if(Now-Start>180.0) { Finish(TEXT("failed"),TEXT("PSO readiness timed out before measurement"));return; }
  if(Now-Start<5.0 || Pending>0) { WarmupStart=0; return; }
  if(WarmupStart==0) {
   CleanPresentation(W,PC);
   WarmupStart=FPlatformTime::Seconds();
   UE_LOG(LogTemp,Display,TEXT("TrueBench: PSO queue empty; beginning five-second warmup"));
   return;
  }
  if(Now-WarmupStart<5.0) return;
  CleanPresentation(W,PC);
  if(FShaderPipelineCache::NumPrecompilesRemaining()>0) { WarmupStart=0;return; }
  Measuring=true; MeasureStart=FPlatformTime::Seconds(); Last=MeasureStart;
  PreMeasurementSeconds=MeasureStart-Start;
  UE_LOG(LogTemp,Display,TEXT("TrueBench: measurement begins with zero outstanding PSO precaches"));
  return;
 }
 PeakPendingDuring=FMath::Max(PeakPendingDuring,static_cast<uint32>(FShaderPipelineCache::NumPrecompilesRemaining()));
 const double Elapsed=Now-MeasureStart;
 Samples.Add((Now-Last)*1000.0); Last=Now;
 if(Elapsed>=45) {Duration=Elapsed;Finish(TEXT("completed"),TEXT(""));return;}
 const int32 Shot=FMath::Clamp(int32(Elapsed/5.625),0,7);
 const double T=FMath::Clamp((Elapsed-Shot*5.625)/5.625,0.0,1.0);
 // Fixed location with gentle yaw pan; no unverified translation through foliage.
 FRotator Rot=Poses[Shot].R; Rot.Yaw+=3.0*(1.0-FMath::Cos(PI*T));
 Camera->SetActorLocationAndRotation(Poses[Shot].P,Rot); PC->SetViewTarget(Camera);
}
void UTrueBenchUnrealSubsystem::Finish(const FString& Status,const FString& Error) {
 Finished=true;
 TSharedRef<FJsonObject> J=MakeShared<FJsonObject>();
 J->SetStringField(TEXT("benchmark"),TEXT("TrueBench-DX12")); J->SetStringField(TEXT("version"),TEXT("electricdreams-0.5.6.2"));
 J->SetStringField(TEXT("status"),Status); J->SetStringField(TEXT("error"),Error); J->SetStringField(TEXT("engine_version"),FEngineVersion::Current().ToString());
 J->SetStringField(TEXT("graphics_api"),GDynamicRHI?FString(GDynamicRHI->GetName()):TEXT("")); J->SetStringField(TEXT("gpu"),GRHIAdapterName);
 J->SetBoolField(TEXT("ray_tracing_capability"),GRHISupportsRayTracing); J->SetNumberField(TEXT("ray_tracing"),Read(TEXT("r.RayTracing"))); J->SetNumberField(TEXT("lumen_hardware_ray_tracing"),Read(TEXT("r.Lumen.HardwareRayTracing")));
 J->SetNumberField(TEXT("screen_percentage"),Read(TEXT("r.ScreenPercentage"))); J->SetNumberField(TEXT("dynamic_resolution"),Read(TEXT("r.DynamicRes.OperationMode"))); J->SetNumberField(TEXT("nanite"),Read(TEXT("r.Nanite")));
 FIntPoint Size=FIntPoint::ZeroValue; if(GEngine && GEngine->GameViewport && GEngine->GameViewport->Viewport) Size=GEngine->GameViewport->Viewport->GetSizeXY();
 J->SetNumberField(TEXT("width"),Size.X); J->SetNumberField(TEXT("height"),Size.Y); J->SetNumberField(TEXT("duration_seconds"),Duration); J->SetNumberField(TEXT("frames_rendered"),Samples.Num()); J->SetNumberField(TEXT("average_fps"),Duration>0?Samples.Num()/Duration:0);
 TArray<TSharedPtr<FJsonValue>> Values; for(double V:Samples) Values.Add(MakeShared<FJsonValueNumber>(V)); J->SetArrayField(TEXT("frame_times_ms"),Values);
 TArray<double> Sorted=Samples; Sorted.Sort([](double A,double B){return A>B;});
 auto Low=[&](double Fraction){int32 N=FMath::Max(1,FMath::CeilToInt(Sorted.Num()*Fraction)); if(Sorted.IsEmpty())return 0.0; double Sum=0;for(int32 I=0;I<N;++I)Sum+=Sorted[I];return Sum>0?1000.0*N/Sum:0.0;};
 J->SetNumberField(TEXT("one_percent_low"),Low(0.01)); J->SetNumberField(TEXT("point_one_percent_low"),Low(0.001));
 J->SetNumberField(TEXT("pre_measurement_seconds"),PreMeasurementSeconds);
 J->SetNumberField(TEXT("peak_pending_pso_before"),PeakPendingBefore);
 J->SetNumberField(TEXT("peak_pending_pso_during"),PeakPendingDuring);
 J->SetBoolField(TEXT("pso_ready_at_start"),Measuring);
 J->SetStringField(TEXT("timing_method"),TEXT("world tick wall-clock; not GPU execution time"));
 FString Out; auto Writer=TJsonWriterFactory<>::Create(&Out); FJsonSerializer::Serialize(J,Writer);
 if(!ResultPath.IsEmpty()) FFileHelper::SaveStringToFile(Out,*ResultPath,FFileHelper::EEncodingOptions::ForceUTF8WithoutBOM);
 FPlatformMisc::RequestExit(false);
}
