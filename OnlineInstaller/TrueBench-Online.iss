#ifndef OnlineOutput
  #error OnlineOutput required
#endif
#ifndef ApprovedEula
  #error ApprovedEula required
#endif
#ifndef DownloadInclude
  #error DownloadInclude required
#endif
[Setup]
AppId=TrueBench.OnlineBootstrap
AppName=TrueBench
AppVersion=0.9.0.11
AppVerName=TrueBench 0.9.0.11 - Testing Preview
AppPublisher=TrueBench
CreateAppDir=no
Uninstallable=no
CreateUninstallRegKey=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.19041
LicenseFile={#ApprovedEula}
OutputDir={#OnlineOutput}
OutputBaseFilename=TrueBench-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
DisableWelcomePage=no
DisableFinishedPage=no
SetupLogging=yes
[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
[Code]
var
  DownloadPage: TDownloadWizardPage;
  LocationPage: TInputDirWizardPage;
  ShortcutPage: TInputOptionWizardPage;
  Installed: Boolean;

function InitializeSetup(): Boolean;
begin
  Result := not WizardSilent;
  if not Result then
    MsgBox('Please run this online installer interactively to review the license.', mbError, MB_OK);
end;

procedure InitializeWizard();
begin
  LocationPage := CreateInputDirPage(wpLicense, 'Choose installation location',
    'Where should TrueBench be installed?',
    'Choose a new or empty directory. Existing benchmark history is stored separately.', False, '');
  LocationPage.Add('Installation folder:');
  LocationPage.Values[0] := ExpandConstant('{localappdata}\Programs\TrueBench');
  ShortcutPage := CreateInputOptionPage(LocationPage.ID, 'Additional shortcuts',
    'Choose optional shortcuts', 'A Start menu shortcut is always created.', False, False);
  ShortcutPage.Add('Create a desktop shortcut');
  DownloadPage := CreateDownloadPage('Downloading TrueBench',
    'Downloading and verifying the full benchmark package. Internet access is required.', nil);
  DownloadPage.ShowBaseNameInsteadOfUrl := True;
end;

function FolderEmpty(const Path: String): Boolean;
var F: TFindRec;
begin
  Result := True;
  if FileExists(Path) then begin Result := False; exit; end;
  if FindFirst(AddBackslash(Path) + '*', F) then begin
    try
      repeat
        if (F.Name <> '.') and (F.Name <> '..') then begin Result := False; break; end;
      until not FindNext(F);
    finally
      FindClose(F);
    end;
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if CurPageID = LocationPage.ID then begin
    if (Length(LocationPage.Values[0]) < 4) or (Pos('"', LocationPage.Values[0]) > 0) or
       not FolderEmpty(LocationPage.Values[0]) then begin
      MsgBox('Choose a new or empty installation folder, not an existing TrueBench development or installation directory.', mbError, MB_OK);
      Result := False;
    end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
  Params, Dest, Child: String;
begin
  Result := '';
  if Installed then exit;
  Dest := LocationPage.Values[0];
  if not FolderEmpty(Dest) then begin Result := 'The chosen installation directory is not empty.'; exit; end;
  DownloadPage.Clear;
#include DownloadInclude
  DownloadPage.Show;
  try
    try
      DownloadPage.Download;
    except
      Result := 'Download or integrity verification failed: ' + GetExceptionMessage;
    end;
  finally
    DownloadPage.Hide;
  end;
  if Result <> '' then exit;
  Child := ExpandConstant('{tmp}\TrueBench-0.9.0.11-Setup.exe');
  Params := '/SP- /SILENT /NORESTART /DIR="' + Dest + '"';
  if ShortcutPage.Values[0] then Params := Params + ' /TASKS="desktopicon"'
  else Params := Params + ' /TASKS=""';
  if not Exec(Child, Params, ExpandConstant('{tmp}'), SW_SHOW, ewWaitUntilTerminated, Code) then begin
    Result := 'Could not start the verified installer: ' + SysErrorMessage(Code); exit;
  end;
  if Code <> 0 then begin Result := 'Installation did not complete. Setup exit code: ' + IntToStr(Code); exit; end;
  if not FileExists(AddBackslash(Dest) + 'TrueBench.exe') then begin
    Result := 'The installer returned success but TrueBench.exe was not found.'; exit;
  end;
  Installed := True;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if (CurPageID = wpFinished) and Installed then begin
    WizardForm.FinishedLabel.Caption := 'TrueBench is installed. Open TrueBench from the Start menu or the desktop shortcut, if selected. Downloaded setup files are removed when this wizard closes.';
  end;
end;
