!include "MUI2.nsh"
!include "x64.nsh"

!define APP_NAME "Red Alert Doctor"
!define APP_VERSION "1.2.2"
!define APP_EXE "RedAlertDoctor.exe"
!define PUBLISHER "Red Alert 3 Community Tools"
!define UNINST_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\RedAlertDoctor"
!define DOTNET8_URL "https://aka.ms/dotnet/8.0/windowsdesktop-runtime-win-x64.exe"
!define DOTNET8_PAGE "https://dotnet.microsoft.com/en-us/download/dotnet/8.0"

Name "${APP_NAME} v${APP_VERSION}"
OutFile "..\dist\RedAlertDoctor-Setup-v${APP_VERSION}.exe"
InstallDir "$LOCALAPPDATA\Programs\RedAlertDoctor"
InstallDirRegKey HKCU "${UNINST_KEY}" "InstallLocation"
RequestExecutionLevel user
Unicode True
SetCompressor /SOLID lzma

!define MUI_ICON "..\src\RedAlertDoctor.App\Assets\red_alert_doctor.ico"
!define MUI_UNICON "..\src\RedAlertDoctor.App\Assets\red_alert_doctor.ico"
!define MUI_ABORTWARNING

!define MUI_WELCOMEPAGE_TITLE "Welcome to ${APP_NAME} Setup"
!define MUI_WELCOMEPAGE_TEXT "Red Alert Doctor diagnoses and fixes Red Alert 3 multiplayer conflicts (C&C:Online / Tacitus vs RA3 Battle.net), manages dedicated per-network profiles with graphics inheritance, unlocks campaign missions, and offers an optional Zero-Conflict Mirror.$\r$\n$\r$\nSupports English, Hebrew (RTL), and Russian, plus System/Dark/Light themes. Every fix is backed up automatically."

!define MUI_FINISHPAGE_RUN "$INSTDIR\${APP_EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "Launch ${APP_NAME} now"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_OK|MB_ICONSTOP "Red Alert Doctor requires 64-bit Windows 10 or Windows 11."
    Abort
  ${EndIf}
FunctionEnd

Function HasDotNet8DesktopRuntime
  ; Returns "1" on stack if .NET 8 Windows Desktop Runtime (x64) is present, otherwise "0"
  FindFirst $0 $1 "$PROGRAMFILES64\dotnet\shared\Microsoft.WindowsDesktop.App\8.*"
  StrCmp $1 "" check_local
    FindClose $0
    Push "1"
    Return

  check_local:
  FindFirst $0 $1 "$LOCALAPPDATA\Microsoft\dotnet\shared\Microsoft.WindowsDesktop.App\8.*"
  StrCmp $1 "" not_present
    FindClose $0
    Push "1"
    Return

  not_present:
  Push "0"
FunctionEnd

Function EnsureDotNet8DesktopRuntime
  Call HasDotNet8DesktopRuntime
  Pop $R0
  StrCmp $R0 "1" already_installed

  MessageBox MB_YESNO|MB_ICONINFORMATION "Red Alert Doctor requires Microsoft .NET 8 Desktop Runtime (x64), which is not installed on this PC yet.$\r$\n$\r$\nDownload and install it automatically from Microsoft now? (~55 MB one-time Windows component; Windows will ask for Administrator permission.)" IDNO skip_dotnet

  Delete "$TEMP\dotnet8-desktop-runtime-x64.exe"
  DetailPrint "Downloading Microsoft .NET 8 Desktop Runtime (x64)..."

  ; Primary download via built-in Windows curl.exe (zero PowerShell quoting issues)
  nsExec::ExecToLog '"$SYSDIR\curl.exe" -L --fail --silent --show-error -o "$TEMP\dotnet8-desktop-runtime-x64.exe" "${DOTNET8_URL}"'
  Pop $2
  IfFileExists "$TEMP\dotnet8-desktop-runtime-x64.exe" run_dotnet try_ps

  try_ps:
  DetailPrint "Trying PowerShell download fallback..."
  nsExec::ExecToLog 'powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -Command "[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12; Invoke-WebRequest -UseBasicParsing -Uri $\"${DOTNET8_URL}$\" -OutFile $\"$TEMP\dotnet8-desktop-runtime-x64.exe$\""'
  Pop $2
  IfFileExists "$TEMP\dotnet8-desktop-runtime-x64.exe" run_dotnet download_failed

  run_dotnet:
  DetailPrint "Installing Microsoft .NET 8 Desktop Runtime (x64) — please approve Windows UAC prompt..."
  ; MUST use ExecShellWait "runas" because our installer runs asInvoker while Microsoft's runtime installer requires Admin UAC!
  ExecShellWait "runas" "$TEMP\dotnet8-desktop-runtime-x64.exe" "/install /passive /norestart"
  Delete "$TEMP\dotnet8-desktop-runtime-x64.exe"

  Call HasDotNet8DesktopRuntime
  Pop $R1
  StrCmp $R1 "1" install_ok
    MessageBox MB_OK|MB_ICONEXCLAMATION "Microsoft .NET 8 Desktop Runtime (x64) was not detected after setup (UAC may have been cancelled).$\r$\n$\r$\nOpening Microsoft's official download page so you can install '.NET Desktop Runtime 8.0 (x64)' manually."
    ExecShell "open" "${DOTNET8_PAGE}"
    Return

  install_ok:
  DetailPrint "Microsoft .NET 8 Desktop Runtime (x64) installed successfully."
  Return

  download_failed:
  MessageBox MB_OK|MB_ICONEXCLAMATION "Could not download .NET 8 Desktop Runtime automatically (check internet/firewall).$\r$\n$\r$\nOpening Microsoft's official download page — install '.NET Desktop Runtime 8.0 (x64)' and then launch Red Alert Doctor."
  ExecShell "open" "${DOTNET8_PAGE}"
  Return

  skip_dotnet:
  MessageBox MB_OK|MB_ICONINFORMATION "Note: Red Alert Doctor will ask to install .NET 8 Desktop Runtime (x64) the first time you open it."
  Return

  already_installed:
  DetailPrint ".NET 8 Desktop Runtime (x64) is already installed."
FunctionEnd

Section "Red Alert Doctor (Core Application)" SecCore
  SectionIn RO
  SetOutPath "$INSTDIR"
  File "..\publish\win-x64\${APP_EXE}"
  File "..\src\RedAlertDoctor.App\Assets\red_alert_doctor.ico"

  Call EnsureDotNet8DesktopRuntime

  WriteUninstaller "$INSTDIR\Uninstall.exe"

  WriteRegStr HKCU "${UNINST_KEY}" "DisplayName" "${APP_NAME}"
  WriteRegStr HKCU "${UNINST_KEY}" "DisplayVersion" "${APP_VERSION}"
  WriteRegStr HKCU "${UNINST_KEY}" "Publisher" "${PUBLISHER}"
  WriteRegStr HKCU "${UNINST_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINST_KEY}" "DisplayIcon" "$INSTDIR\red_alert_doctor.ico"
  WriteRegStr HKCU "${UNINST_KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegDWORD HKCU "${UNINST_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINST_KEY}" "NoRepair" 1

  CreateDirectory "$SMPROGRAMS\${APP_NAME}"
  CreateShortcut "$SMPROGRAMS\${APP_NAME}\${APP_NAME}.lnk" "$INSTDIR\${APP_EXE}" "" "$INSTDIR\red_alert_doctor.ico"
  CreateShortcut "$SMPROGRAMS\${APP_NAME}\Uninstall ${APP_NAME}.lnk" "$INSTDIR\Uninstall.exe" "" "$INSTDIR\red_alert_doctor.ico"
SectionEnd

Section "Desktop Shortcut" SecDesktop
  CreateShortcut "$DESKTOP\${APP_NAME}.lnk" "$INSTDIR\${APP_EXE}" "" "$INSTDIR\red_alert_doctor.ico"
SectionEnd

Section "Quick-Launch Network Shortcuts (C&C:Online + Battle.net)" SecQuickLaunch
  CreateShortcut "$DESKTOP\Play RA3 - C&C Online.lnk" "$INSTDIR\${APP_EXE}" "--quick-launch cco" "$INSTDIR\red_alert_doctor.ico"
  CreateShortcut "$DESKTOP\Play RA3 - Battle.net.lnk" "$INSTDIR\${APP_EXE}" "--quick-launch bn" "$INSTDIR\red_alert_doctor.ico"
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecCore} "Installs Red Alert Doctor (lightweight ~1.4 MB build; automatically downloads & installs Microsoft .NET 8 Desktop Runtime if missing) and registers the Selective Uninstaller."
  !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} "Places a Red Alert Doctor shortcut (with the Dr. Natasha icon) on your Desktop."
  !insertmacro MUI_DESCRIPTION_TEXT ${SecQuickLaunch} "Places 1-click 'Play RA3 - C&C Online' and 'Play RA3 - Battle.net' shortcuts on your Desktop that automatically switch profiles, close background auto-injectors, and launch cleanly."
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Function un.onInit
  IfFileExists "$INSTDIR\${APP_EXE}" 0 done
  ExecWait '"$INSTDIR\${APP_EXE}" --uninstall-wizard' $0
  IntCmp $0 0 done
    Abort
  done:
FunctionEnd

Section "Uninstall"
  Delete "$DESKTOP\${APP_NAME}.lnk"
  Delete "$DESKTOP\Play RA3 - C&C Online.lnk"
  Delete "$DESKTOP\Play RA3 - Battle.net.lnk"
  Delete "$SMPROGRAMS\${APP_NAME}\${APP_NAME}.lnk"
  Delete "$SMPROGRAMS\${APP_NAME}\Uninstall ${APP_NAME}.lnk"
  RMDir "$SMPROGRAMS\${APP_NAME}"

  Delete "$INSTDIR\${APP_EXE}"
  Delete "$INSTDIR\red_alert_doctor.ico"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"

  DeleteRegKey HKCU "${UNINST_KEY}"
SectionEnd
