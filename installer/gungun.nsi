; Gungun installer (NSIS 3).
;
; Why this exists: the MSIX needs a trusted code-signing certificate before Windows will install
; it, and a self-signed one is not trusted anywhere else. This installer is a plain .exe that
; copies the self-contained build into %LOCALAPPDATA%\Programs\Gungun and makes shortcuts - no
; administrator rights, no certificate import, no Windows App Installer.
;
; The silent contract, used by the in-app updater: `Gungun-Setup.exe /S /RELAUNCH`. `/S` shows no
; page at all, and `/RELAUNCH` is what starts the new build again afterwards - without it a silent
; upgrade would close a background app and leave nothing running, since the finish page never
; appears to offer the "Run" checkbox.
;
; Build with scripts/package-installer.ps1, which passes APP_VERSION, APP_SOURCE, OUT_DIR and
; ICON_FILE. Requires nothing but the self-contained publish folder.

Unicode true
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "FileFunc.nsh"

!ifndef APP_VERSION
  !define APP_VERSION "1.0.0"
!endif
!ifndef APP_SOURCE
  !define APP_SOURCE "..\build\installer\payload"
!endif
!ifndef OUT_DIR
  !define OUT_DIR "..\dist"
!endif
!ifndef ICON_FILE
  !define ICON_FILE "..\Gungun\Assets\gungun.ico"
!endif

Name "Gungun"
OutFile "${OUT_DIR}\Gungun-Setup-${APP_VERSION}.exe"
InstallDir "$LOCALAPPDATA\Programs\Gungun"
InstallDirRegKey HKCU "Software\Gungun" "InstallDir"
RequestExecutionLevel user
SetCompressor /SOLID lzma
SetCompressorDictSize 64
BrandingText "Gungun ${APP_VERSION}"
Icon "${ICON_FILE}"
UninstallIcon "${ICON_FILE}"
XPStyle on

VIProductVersion "${APP_VERSION}.0"
VIAddVersionKey "ProductName" "Gungun"
VIAddVersionKey "FileDescription" "Gungun setup"
VIAddVersionKey "FileVersion" "${APP_VERSION}"
VIAddVersionKey "ProductVersion" "${APP_VERSION}"
VIAddVersionKey "LegalCopyright" "MIT"

!define MUI_ICON "${ICON_FILE}"
!define MUI_UNICON "${ICON_FILE}"
!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\Gungun.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Start Gungun now (it opens hidden - press Alt + N)"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

!insertmacro MUI_LANGUAGE "English"

Var Relaunch

; Stops a running copy before any file is replaced. Two steps, because either one alone loses
; something: a forced kill loses the note that is being flushed, and a polite close alone leaves a
; wedged process holding CoreMessagingXP.dll and the rest of the Windows App SDK mapped, which makes
; the next File instruction fail with "error opening file for writing".
!macro StopGungun
  ; taskkill without /F posts WM_CLOSE, so the app runs its normal exit path.
  ExecWait '"$SYSDIR\taskkill.exe" /IM Gungun.exe'
  Sleep 1500

  ; Then guarantee it, whether or not the window was there to receive the message.
  ExecWait '"$SYSDIR\taskkill.exe" /F /IM Gungun.exe'

  ; The process is signalled a moment before its DLLs are unmapped.
  Sleep 700
!macroend

Function .onInit
  StrCpy $Relaunch "0"

  ; Only the in-app updater passes this, and it only does so when it had a running app to replace.
  ${GetOptions} $CMDLINE "/RELAUNCH" $0
  ${IfNot} ${Errors}
    StrCpy $Relaunch "1"
  ${EndIf}
FunctionEnd

Section "Gungun" SecMain
  SetShellVarContext current
  !insertmacro StopGungun

  SetOutPath "$INSTDIR"
  File /r "${APP_SOURCE}\*.*"

  CreateShortcut "$DESKTOP\Gungun.lnk" "$INSTDIR\Gungun.exe" "" "$INSTDIR\Assets\gungun.ico" 0
  CreateDirectory "$SMPROGRAMS\Gungun"
  CreateShortcut "$SMPROGRAMS\Gungun\Gungun.lnk" "$INSTDIR\Gungun.exe" "" "$INSTDIR\Assets\gungun.ico" 0
  CreateShortcut "$SMPROGRAMS\Gungun\Uninstall Gungun.lnk" "$INSTDIR\Uninstall.exe" "" "$INSTDIR\Uninstall.exe" 0

  WriteUninstaller "$INSTDIR\Uninstall.exe"

  WriteRegStr HKCU "Software\Gungun" "InstallDir" "$INSTDIR"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\Gungun" "DisplayName" "Gungun"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\Gungun" "DisplayVersion" "${APP_VERSION}"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\Gungun" "Publisher" "Gungun"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\Gungun" "DisplayIcon" "$INSTDIR\Assets\gungun.ico"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\Gungun" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\Gungun" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\Gungun" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\Gungun" "NoModify" 1
  WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\Gungun" "NoRepair" 1
SectionEnd

Section "Uninstall"
  SetShellVarContext current

  ; The app must be gone before its folder is: same graceful close, same fallback.
  !insertmacro StopGungun

  Delete "$DESKTOP\Gungun.lnk"
  Delete "$SMPROGRAMS\Gungun\Gungun.lnk"
  Delete "$SMPROGRAMS\Gungun\Uninstall Gungun.lnk"
  RMDir "$SMPROGRAMS\Gungun"

  ; Only delete a folder that is demonstrably this installation. InstallDir comes back from the
  ; registry, so a hand-edited or half-written key could otherwise point RMDir /r anywhere.
  ${If} ${FileExists} "$INSTDIR\Gungun.exe"
    RMDir /r "$INSTDIR"
  ${EndIf}

  ; The app's data lives in %LOCALAPPDATA%\Gungun (tasks, note, settings), not here, so neither an
  ; upgrade nor an uninstall touches it. Delete that folder by hand to start clean.
  DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\Gungun"
  DeleteRegKey HKCU "Software\Gungun"
SectionEnd

; Runs for a silent install too, which is the whole point: no finish page exists to tick.
Function .onInstSuccess
  ${If} $Relaunch == "1"
    Exec '"$INSTDIR\Gungun.exe"'
  ${EndIf}
FunctionEnd
