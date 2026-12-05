#ifndef RuntimeDir
  #error RuntimeDir must be supplied by Build-WindowsInstaller.ps1
#endif
#ifndef InstallerOutput
  #error InstallerOutput must be supplied by Build-WindowsInstaller.ps1
#endif
[Setup]
AppId=TrueBench.TestingPreview
AppName=TrueBench
AppVersion=0.9.0.11
AppVerName=TrueBench 0.9.0.11 - Testing Preview
AppPublisher=TrueBench
DefaultDirName={localappdata}\Programs\TrueBench
DefaultGroupName=TrueBench
DisableProgramGroupPage=yes
DisableDirPage=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.19041
LicenseFile={#RuntimeDir}\Legal\EULA.txt
OutputDir={#InstallerOutput}
OutputBaseFilename=TrueBench-0.9.0.11-Setup
Compression=lzma2/fast
SolidCompression=no
DiskSpanning=yes
DiskSliceSize=1610612736
SlicesPerDisk=1
WizardStyle=modern
UninstallDisplayName=TrueBench 0.9.0.11 - Testing Preview
UninstallDisplayIcon={app}\TrueBench.exe
SetupLogging=yes
CloseApplications=yes
RestartApplications=no
UsePreviousAppDir=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "{#RuntimeDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\TrueBench\TrueBench"; Filename: "{app}\TrueBench.exe"; WorkingDir: "{app}"
Name: "{userprograms}\TrueBench\License agreement"; Filename: "{app}\Legal\EULA.txt"
Name: "{userprograms}\TrueBench\Uninstall TrueBench"; Filename: "{uninstallexe}"
Name: "{userdesktop}\TrueBench"; Filename: "{app}\TrueBench.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\TrueBench.exe"; Description: "Launch TrueBench"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent

[Code]
function NextButtonClick(CurPageID: Integer): Boolean;
var
  FindRec: TFindRec;
  Dest: String;
begin
  Result := True;
  if CurPageID = wpSelectDir then begin
    Dest := WizardDirValue;
    if FindFirst(AddBackslash(Dest) + '*', FindRec) then begin
      try
        repeat
          if (FindRec.Name <> '.') and (FindRec.Name <> '..') then begin
            MsgBox('Choose a new or empty installation folder. Uninstall an older graphical installation first. Do not select your development folder.', mbError, MB_OK);
            Result := False;
            Break;
          end;
        until not FindNext(FindRec);
      finally
        FindClose(FindRec);
      end;
    end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  FindRec: TFindRec;
begin
  Result := '';
  if FindFirst(AddBackslash(ExpandConstant('{app}')) + '*', FindRec) then begin
    try
      repeat
        if (FindRec.Name <> '.') and (FindRec.Name <> '..') then begin
          Result := 'The installation folder is not empty. Choose a new or empty folder.';
          Break;
        end;
      until not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;
end;
