!include "MUI2.nsh"

!define APP_NAME "Red Alert Doctor"
!define APP_VERSION "1.2.0"
!define APP_EXE "RedAlertDoctor.exe"
!define PUBLISHER "Red Alert 3 Community Tools"
!define UNINST_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\RedAlertDoctor"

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
!define MUI_WELCOMEPAGE_TEXT "Red Alert Doctor diagnoses and fixes Red Alert 3 multiplayer conflicts (C&C:Online / Tacitus vs RA3 Battle.net), manages dedicated per-network profiles with graphics inheritance, unlocks campaign missions, and offers an optional Zero-Conflict Mirror.$\r$\n$\r$\nEvery fix is backed up automatically, and the built-in Selective Uninstaller lets you choose which changes to keep or revert at any time."

!define MUI_FINISHPAGE_RUN "$INSTDIR\${APP_EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "Launch ${APP_NAME} now"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

Section "Red Alert Doctor (Core Application)" SecCore
  SectionIn RO
  SetOutPath "$INSTDIR"
  File "..\publish\win-x64\${APP_EXE}"
  File "..\src\RedAlertDoctor.App\Assets\red_alert_doctor.ico"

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
  !insertmacro MUI_DESCRIPTION_TEXT ${SecCore} "Installs Red Alert Doctor and registers the Selective Uninstaller in Windows Installed Apps."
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
