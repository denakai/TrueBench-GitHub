# TrueBench 0.9.0.11 Testing Preview

TrueBench is a Windows hardware benchmark with 38 workloads covering CPU, memory, storage and graphics. It stores results locally in SQLite under `%LOCALAPPDATA%\TrueBench`. Results can be exported as JSON.

## Download and extract

Use the portable build from the [0.9.0.11 Portable Testing Preview](https://github.com/denakai/TrueBench-GitHub/releases/tag/TrueBench-v0.9.0.11-Portable-TestingPreview). Download the six numbered ZIP parts, ReleaseManifest.json, EULA.txt and Install-Release.ps1 into one folder. The earlier graphical installer release is on hold after a Microsoft Defender detection.

Open PowerShell in the download folder and run:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Release.ps1
.\TrueBench\TrueBench.exe
```

The first command displays the release terms and verifies SHA-256 for every part and the reconstructed archive before extracting it into a new TrueBench folder. Allow space for the downloaded parts, reconstructed ZIP on the temporary drive, and extracted files. Benchmark history stays in %LOCALAPPDATA%\TrueBench.

Use 64-bit Windows 10 version 2004 (build 19041) or later, or Windows 11, with current GPU drivers. The portable app includes the .NET desktop runtime. Full graphics coverage requires Direct3D 11, Vulkan, and Direct3D 12 with hardware ray tracing. The storage suite requires at least 5 GiB free on the Windows volume.


## Performance indices

| Index | What it summarizes |
| --- | --- |
| Gaming | Graphics and supporting system performance for games |
| Desktop | CPU, memory and storage performance for desktop use |
| Workstation | Professional graphics and supporting compute and system performance |

Each index is independently calculated and uncapped. Scores are provisional until calibrated across multiple systems. Compare runs with the same scoring version and workload coverage. See [scoring details](SCORING-0.8.0.md).

## Build from source

Install the x64 .NET 10 SDK. For the native Direct3D 11 tools, install Visual Studio's Desktop development with C++ workload and a Windows SDK. NuGet access is needed for uncached packages.

```powershell
dotnet build .\src\TrueBench\TrueBench.csproj -c Release
dotnet run --project .\tests\ScoringSmoke\ScoringSmoke.csproj -c Release
powershell -NoProfile -File .\Build.ps1
.\publish\TrueBench.exe
```

`Build.ps1` publishes the self-contained app and builds the native tools. The third-party graphics exports are acquired and integrated separately. The app can run supported workloads without those exports.

| Graphics module | Acquisition and integration |
| --- | --- |
| Unity Garden (DirectX 11) | Acquire Unity's URP Sample template 17.3.2 through Unity. Apply `GardenPatch/Install-GardenPatch.ps1 -ProjectPath <Garden>`, then use the Garden build menu in Unity. Keep the EmojiOne sprite and its references out of the export. |
| Godot Bistro (Vulkan) | Obtain Bistro-Demo-Tweaked from its upstream project and Godot 4.4 with matching Windows export templates. Apply both scripts in `BistroPatch`, allow reimport, then export the Windows release as `publish/Graphics/Vulkan/TrueBench-Vulkan.exe` with its companion PCK. |
| Unreal Electric Dreams (DirectX 12/DXR) | Acquire [Electric Dreams Environment](https://www.fab.com/listings/d79688f5-29be-4fb2-a650-2d4a813f5306) through Epic/Fab. Follow [the Unreal patch instructions](UnrealPatch/README.md) for a matching Unreal Engine installation and packaged export. |
| Native workstation (DirectX 11) | Build from [WorkstationNative](WorkstationNative/README.md). |

Use [integration notes](INTEGRATION-0.7.0.md) for module layout and [release preparation](RELEASE-PREPARATION.md) for packaging. The graphics project files, engines and precompiled payloads are acquired separately.

## License and contributions

The [MIT License](LICENSE) covers original TrueBench code, including the original integration patches and build scripts. Third-party components and asset material retain their own terms. See [third-party notices](Legal/THIRD-PARTY-NOTICES.txt) and [contribution guidelines](CONTRIBUTING.md).
