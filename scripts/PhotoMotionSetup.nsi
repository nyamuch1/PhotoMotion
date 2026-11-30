Unicode true
RequestExecutionLevel user
SetCompressor /SOLID zlib
ShowInstDetails hide

!include "MUI2.nsh"
!include "x64.nsh"

Name "PhotoMotion Wallpaper"
Caption "PhotoMotion Wallpaper Setup"
OutFile "${PM_SETUP}"
InstallDir "$LOCALAPPDATA\Programs\PhotoMotion Wallpaper"
VIProductVersion "${PM_VERSION}.0"
VIAddVersionKey /LANG=2052 "ProductName" "PhotoMotion Wallpaper"
VIAddVersionKey /LANG=2052 "FileDescription" "PhotoMotion Wallpaper Setup"
VIAddVersionKey /LANG=2052 "FileVersion" "${PM_VERSION}"
VIAddVersionKey /LANG=2052 "ProductVersion" "${PM_VERSION}"
VIAddVersionKey /LANG=2052 "LegalCopyright" "Copyright (c) 2026 nyamuch1"

!define MUI_ABORTWARNING
!define MUI_ICON "${PM_ICON}"
!define MUI_FINISHPAGE_RUN "$INSTDIR\App\${PM_EXE}"
!define MUI_FINISHPAGE_RUN_PARAMETERS "--configure"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_LANGUAGE "SimpChinese"

Function .onInit
  SetShellVarContext current
  StrCpy $INSTDIR "$LOCALAPPDATA\Programs\PhotoMotion Wallpaper"
  !if "${PM_RUNTIME}" == "win-arm64"
    ${IfNot} ${IsNativeARM64}
      MessageBox MB_ICONSTOP "This package requires Windows on ARM64."
      Abort
    ${EndIf}
  !else
    ${IfNot} ${RunningX64}
      MessageBox MB_ICONSTOP "This package requires 64-bit Windows."
      Abort
    ${EndIf}
  !endif
FunctionEnd

Section "PhotoMotion Wallpaper"
  SetShellVarContext current
  InitPluginsDir
  SetOutPath "$PLUGINSDIR"
  File /r /x "libSkiaSharp.pdb" "${PM_PAYLOAD}\*"

  StrCpy $1 "$WINDIR\Sysnative\WindowsPowerShell\v1.0\powershell.exe"
  IfFileExists "$1" shell_found
  StrCpy $1 "$SYSDIR\WindowsPowerShell\v1.0\powershell.exe"
shell_found:
  nsExec::ExecToLog '"$1" -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "$PLUGINSDIR\Install-PhotoMotion.ps1"'
  Pop $0
  StrCmp $0 "0" 0 install_failed
  IfFileExists "$INSTDIR\App\${PM_EXE}" installed
install_failed:
  SetDetailsView show
  SetErrorLevel 1
  Abort "Installation failed. See the setup details and close PhotoMotion from the tray if it is running."
installed:
  SetOutPath "$INSTDIR\App"
SectionEnd
