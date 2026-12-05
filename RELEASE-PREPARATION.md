# TrueBench 0.9.0.11 release preparation

Source preparation and binary distribution require separate reviews. Maintain acquisition records, publisher eligibility, exact asset and runtime inventories, and release approvals in the private build workspace.

1. Review the checked-in source and historical commit metadata before changing GitHub visibility. Confirm the copyright attribution and publisher name.
2. Confirm the exact built components, eligibility and redistribution terms against [third-party notices](Legal/THIRD-PARTY-NOTICES.txt). Validate the Bistro replacements and Garden EmojiOne exclusion against the compiled exports.
3. Review the revised EULA and run `Approve-Release.ps1` from the private build workspace only after checking every attestation. The approval binds the EULA and inventories by SHA-256. It must be refreshed when those inputs change.
4. Run `Prepare-GitHubRelease.ps1` against the approved compiled exports into a new output directory. This builds the managed app and native tools and reuses the graphics exports. Build a fresh offline installer with `Build-WindowsInstaller.ps1` and a fresh bootstrapper with `Build-OnlineInstaller.ps1`, using new output directories and the matching release root.
5. For the graphical download flow, stage `TrueBench-Setup.exe`, the versioned offline setup EXE and all its BIN slices under `TrueBench-v0.9.0.11-TestingPreview` on the approved public host. The ZIP parts are a separate distribution format. Keep `UploadInventory.csv` private because it contains local paths.
6. Test the wizard on a clean supported Windows system, including license acceptance and cancellation, network failure, successful hash verification, install, app launch, shortcuts and uninstall. Verify preserved history on an upgrade test. Sign artifacts before release if signing is available. If signing, sign the offline setup before the offline build emits its final checksums and build record, then compile the bootstrapper.

The previously compiled 0.9.0.11 artifacts contain the earlier EULA. Keep them for local comparison and use newly approved builds for publication.
