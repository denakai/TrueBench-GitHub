#pragma once
#include "CoreMinimal.h"
#include "Subsystems/WorldSubsystem.h"
#include "TrueBenchUnrealSubsystem.generated.h"
class ACameraActor;
UCLASS()
class UTrueBenchUnrealSubsystem : public UTickableWorldSubsystem
{
 GENERATED_BODY()
public:
 virtual bool ShouldCreateSubsystem(UObject* Outer) const override;
 virtual void Tick(float DeltaTime) override;
 virtual TStatId GetStatId() const override { RETURN_QUICK_DECLARE_CYCLE_STAT(UTrueBenchUnrealSubsystem, STATGROUP_Tickables); }
private:
 UPROPERTY() TObjectPtr<ACameraActor> Camera;
 FString ResultPath;
 TArray<double> Samples;
 double Start=0, Last=0, MeasureStart=0, Duration=0;
 double WarmupStart=0, PreMeasurementSeconds=0;
 uint32 PeakPendingBefore=0, PeakPendingDuring=0;
 bool Started=false, Measuring=false, Finished=false;
 void Finish(const FString& Status, const FString& Error);
};
