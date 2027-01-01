Unicode true
RequestExecutionLevel user
SetCompressor /SOLID lzma

!include MUI2.nsh
!include WinVer.nsh
!include x64.nsh

!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\SeventhMoonLabs.CADRA"
Name "CADRA ${CADRA_VERSION}"
OutFile "${CADRA_SETUP}"
InstallDir "$LOCALAPPDATA\Programs\CADRA"
InstallDirRegKey HKCU "${UNINSTALL_KEY}" "InstallLocation"
VIProductVersion "${CADRA_VERSION}.0"
VIAddVersionKey "ProductName" "CADRA"
VIAddVersionKey "ProductVersion" "${CADRA_VERSION}"
VIAddVersionKey "FileDescription" "CADRA Setup for Windows x64"
VIAddVersionKey "FileVersion" "${CADRA_VERSION}.0"
VIAddVersionKey "CompanyName" "Seventh Moon Labs"
VIAddVersionKey "LegalCopyright" "Copyright Seventh Moon Labs"

!define MUI_ICON "${CADRA_ICON}"
!define MUI_UNICON "${CADRA_ICON}"
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "French"
!insertmacro MUI_LANGUAGE "English"

LangString SystemRequired ${LANG_FRENCH} "CADRA nécessite Windows 11 x64."
LangString SystemRequired ${LANG_ENGLISH} "CADRA requires Windows 11 x64."

Function .onInit
  ${IfNot} ${AtLeastWin11}
  ${OrIfNot} ${IsNativeAMD64}
    MessageBox MB_OK|MB_ICONSTOP "$(SystemRequired)" /SD IDOK
    Abort
  ${EndIf}
FunctionEnd

Section "CADRA"
  SetShellVarContext current
  SetOutPath "$INSTDIR"
  SetOverwrite on
  File /r "${CADRA_PUBLISH}\*"
  WriteUninstaller "$INSTDIR\Uninstall.exe"

  CreateShortcut "$SMPROGRAMS\CADRA.lnk" "$INSTDIR\CADRA.exe"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayName" "CADRA"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayVersion" "${CADRA_VERSION}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "Publisher" "Seventh Moon Labs"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\CADRA.exe"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoRepair" 1
SectionEnd

Section "Uninstall"
  SetShellVarContext current
  !include "${CADRA_UNINSTALL_FILES}"
  Delete "$SMPROGRAMS\CADRA.lnk"
  DeleteRegKey HKCU "${UNINSTALL_KEY}"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
SectionEnd
