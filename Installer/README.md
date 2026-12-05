# TrueBench 0.9.0.11 graphical installer build kit

Extract at C:\TrueBench. Install Inno Setup 6.5 or newer (https://jrsoftware.org/isdl.php); review the compiler's own license and eligibility. Run from PowerShell:

    cd C:\TrueBench
    powershell -NoProfile -ExecutionPolicy Bypass -File .\Build-WindowsInstaller.ps1

Uses the existing approved release-out-0.9.0.11\TrueBench tree, its PortableManifest.json, release manifest and original approval files. No benchmarks are rebuilt. Output defaults to windows-installer-0.9.0.11; use -Destination with a fresh directory on retry. Supply -CompilerPath if installed elsewhere. Keep the stage unchanged during compilation.

Upload only the generated Setup.exe, all Setup-*.bin slices, and SHA256SUMS.txt. Users download all files into the same directory and double-click Setup.exe. Installer is per-user, Windows 10 2004 or later, native x64 OS only, default %LOCALAPPDATA%\Programs\TrueBench. It displays the exact approved EULA before installation, includes notices, offers optional desktop shortcut, adds Start menu and Installed Apps uninstall entries, and offers launch. Nonempty destination folders are rejected to protect existing development installations. Uninstall previous graphical version before installing another; local benchmark history is outside the app directory and is not removed. No digital signature is supplied; Windows may warn about unknown publisher. Inno Setup verifies its compressed data during installation; the separate hashes allow download verification, not authentication. Test decline, accept, launch, uninstall and history preservation on Windows before distribution. Installer build kit is not a compiled executable; compilation has not been tested in this Linux environment. Existing publisher licensing approval is required and is not independent legal clearance.
