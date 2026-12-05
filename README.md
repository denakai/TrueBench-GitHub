# TrueBench 0.2.0 — developer preview

## Build and run
Close previous TrueBench instances. Extract into a fresh directory. From the folder containing Build.ps1 run:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1
.\publish\TrueBench.exe
```

Requires .NET 10 x64 SDK; no additional dependencies beyond the existing NuGet packages. Existing local SQLite history in `%LOCALAPPDATA%\TrueBench` is preserved. Build requires NuGet connectivity if packages aren't cached.

## CPU suite (80 seconds nominal measured work)
- 15 s single-thread ray/sphere rendering (pixels/s)
- 25 s multi-thread same rendering (pixels/s)
- 10 s zlib compression, multithreaded independent blocks (MiB/s input)
- 10 s zlib decompression, multithreaded independent blocks (MiB/s output)
- 20 s particle simulation, multithreaded independent systems (particle-steps/s)

These are custom managed C# workloads, not Cinebench, 7-Zip, or Fire Strike scores. They have not been calibrated. Worker preparation and final work batches add time. Logical processors available to the process determine worker count. Cancellation is cooperative at batch boundaries. No storage stress tests are performed.

Hardware additions: DXGI dedicated and shared memory limits with WMI adapter strings retained; MSFT_PhysicalDisk bus/media data with WMI fallback; WMI cache and max clock; Windows boot volume letter (physical mapping not implemented). GPU selection, structured hardware records, live clocks/timings and accurate cache topology remain pending. DXGI shared limit is not installed VRAM. Duplicate adapter lines represent separate data sources.

## Testing
Run CPU benchmark, then select the newest run in History and export JSON. Run twice under comparable idle conditions. Send both files and screenshot; note background activity or temperature throttling. The three overall indices intentionally remain Not measured. Windows build/runtime has not been verified in the development container.

## V0.3 memory preview
Run CPU, memory, or both. CPU workloads and their measurement versions are unchanged from V0.2. Memory suite measures single-worker 128 MiB sequential read/write/copy, aggregate 512 MiB read/write/copy, 32 KiB/256 KiB/4 MiB working-set read throughput and randomized dependent latency at 8–512 MiB. These are fixed-size probes, not automatically identified cache levels or guaranteed DRAM-only throughput. Cached stores and copy payload accounting differ from AIDA64. Single-thread latency includes cache/TLB effects. No CPU affinity or NUMA control yet. Memory measurement time ~47 s plus allocation/setup; combined ~127 s plus overhead. Memory allocations are guarded by a conservative process memory budget. Results remain experimental and no system index is issued. The latest CPU and memory results are independent of history selection; newly saved runs are automatically selected for export. Historical database is unchanged.

## V0.4 storage developer preview

Run `Run storage benchmark` for four 10-second workloads (1 MiB sequential read/write and 4 KiB random read/write, synchronous Q1T1). `Run all available tests` runs CPU, memory and storage sequentially. Results are saved to the existing local history database and selected for JSON export. Overall scores remain unmeasured.

Storage uses Windows unbuffered file I/O rather than DiskSpd; no extra downloads or administrator access are intended. Each workload creates and fills its own 1 GiB temporary file under LocalAppData/TrueBench/storage-test, with exclusive access and delete-on-close. The directory must reside on the Windows volume and must not be redirected. At least 5 GiB of free space is required before each workload. No raw disk access. Writes include a final flush; device cache behavior is not controlled. Repeated write operations can generate substantially more than 1 GiB of actual writes. Avoid frequent repeated storage runs if unnecessary. Cancellation is checked between I/O operations; a stalled device or flush can delay cancellation. File preparation and cleanup are outside measured throughput; actual runtime varies. Storage tests are experimental and not directly comparable to CrystalDiskMark's higher queue depth sequential tests. CPU and memory workloads are unchanged. Physical OS disk mapping, sustained writes and scoring calibration remain pending.

## V0.5 — DX11 experimental rasterization
Run GPU benchmark launches three procedural Direct3D 11 workloads (35/35/30 seconds plus warmup). The adapter with largest reported dedicated VRAM is selected; name is recorded. Rendering uses a 1920x1080 swap chain and a visible scaled preview; presentation can affect throughput, so these are not validated GPU-only timings. Keep preview visible. Cancellation is checked between frames; closing preview fails that workload. DXR is explicitly not implemented, so GPU and full-suite runs are partial by design. Existing CPU, memory and storage modules are unchanged. No new SDK or package is required. Windows compilation and runtime have not been verified. No official system scores are produced.


## V0.5.1 — Industrial Outpost scene

Replaces the abstract DX11 proof-of-concept with an animated benchmark scene rendered as a deterministic flythrough. Geometry, shader and mixed passes now present a coherent industrial environment rather than swirls or abstract color fields.

## V0.5.3 — Bistro external Vulkan benchmark (developer preview)

Close Godot before applying `BistroPatch/Install-BistroPatch.ps1 -ProjectPath <Bistro folder>`. The script backs up project.godot and installs an opt-in autoload. Reopen Godot 4.4, install matching Windows export templates, export the existing Windows Desktop preset (release) as `publish/Graphics/Vulkan/TrueBench-Vulkan.exe` after building TrueBench. Keep the PCK and all exported companion files together. Run GPU benchmark in TrueBench. The app launches the module automatically and stores the original timing payload in the measurement Details property. Normal Bistro runs without the custom argument remain interactive. The provisional route is inferred from scene coordinates and needs visual inspection. No actual GPU timestamps or official score. DX11 and DXR pending. The patch contains no original Bistro assets; retain original license and attribution files in your local project and verify distribution rights before release.

## V0.5.4 — Bistro camera and audio revision
45 seconds measured, 5 seconds stationary warmup and 5 seconds settling, plus startup. Master bus muted only in benchmark mode. Spawn-based straight dolly with preflight sphere sweep and smooth pan; if no travel is clear, stationary pan. Collision coverage and visuals require Windows testing. Route length recorded; results with different distances must not be compared for scoring. Reapply patch and re-export; older engine export rejected by version validation.

## V0.5.5.2 — Garden Ultra 200%
Reinstall Garden patch, rebuild TrueBench and export Garden using TrueBench > Build Garden DX11. Fixed 200% URP render scale with 1920x1080 output and nominal 3840x2160 internal dimensions, reported separately. Existing Ultra settings, camera route and timing unchanged. Old Garden versions rejected. Bistro and other modules unchanged. Windows and Unity compile/runtime validation pending.

## V0.6.2
Run workstation GPU now includes three professional viewport modes, adding 20 seconds target GPU time. See WorkstationNative/README.md. No game engine rebuild required. Export JSON and the three viewport_*.bmp previews for validation.

## V0.6.2.1 viewport refinement
Updated viewport shaders, normal-dependent wire colors, translucent edge overlay and bounded depth bias. Geometry, camera cycle, resolution, draw counts and timing targets unchanged. Combined mode compares the untimed shaded-only image against combined output at the same pose, checking changed and preserved foreground pixels; this is a coarse check, not a reference image comparison. All viewport workloads versioned viewport-0.6.2.1. Dense triangle wireframes can still look solid at 720p. Windows validation required.

## V0.8.0 — provisional scoring
See [SCORING-0.8.0.md](SCORING-0.8.0.md). The three score cards now display independently calculated provisional scores from a single run, with versioned snapshots in exports. Select an existing full run in History to score it without rerunning workloads. No official scores until calibration.

## V0.9.0 — user-oriented interface
Overview provides one-click complete runs and three provisional scores. Results presents component values, modifiers and measurements from the selected run. History compares two saved runs only when scoring versions match. Hardware lists detected components. Settings offers a persistent light/dark appearance preference. Developer retains individual benchmark controls, diagnostics, latest raw workload results and selected-run JSON. All score formulas and benchmark workloads remain unchanged. GPU selection remains automatic. Windows UI testing is required.

## V0.9.0.1 — progressive hardware disclosure
Hardware tab now shows compact expandable device cards, collapsed by default. CPU model display removes the redundant core-count suffix; core/thread counts, cache and rated WMI clock remain in details. Unique matching graphics inventory records are grouped; ambiguous duplicates are explicitly identified. Physical disks remain separate, and the Windows-volume mapping is retained. Overview uses cleaned device names. This is a presentation-only change; raw hardware strings, score formulas and workload versions are unchanged. Windows compilation and interactive layout testing are still required.

## V0.9.0.2 — extended hardware inventory
Expanded cards include optional WMI/SMBIOS and Windows registry fields. Raw legacy inventory remains unchanged for scoring and historical compatibility; new JSON `Hardware.Extended` holds device records with category, name and labeled details. Identical device names are not assumed to identify a unique physical component. No unique serial numbers or full PnP instance paths are exported. Current and maximum CPU clocks are provider-reported snapshots, not validated advertised base/boost speeds. CPU/GPU microarchitecture, VRAM technology, PCIe generation/link, chipset and live RAM timings require further providers or a verified model catalog and are explicitly not reported. Optional provider failure does not abort legacy inventory. No workload or scoring changes.

## 0.9.0.3
Memory card and overview show capacity, DDR generation and configured MT/s when known and consistent across modules. Mixed or missing values are omitted from the summary; detailed inventory is preserved.

## 0.9.0.4
Overview removes the header appearance shortcut, raw score metadata and hardware summary. Appearance remains in Settings. Overview scores and the last-run date refer to the latest completed full suite; selecting history does not change Overview. Breakdown buttons select that same full run. No benchmark or scoring changes.

## 0.9.0.5
Overview displays independent personal bests from local completed runs, calculated with the active scoring model; last full run date remains independent. Scoring tab explains the implemented formulas and enumerates the live reference table. Results retains run-specific breakdowns.

## 0.9.0.7
Results and History are merged into expandable, newest-first run cards. Each card exports its own original run JSON and provides nested score breakdown, measurements, and comparison. New runs persist their requested run type; historical runs infer type from measurement IDs. No database migration or workload changes.

### Overview spacing (0.9.0.7)
Balanced score card spacing and left-aligned Last run label. No scoring or workload changes.

## 0.9.0.8
Navigation order: Overview, Hardware, Results, Scoring, Settings, Dev. Developer tools remain unchanged.
