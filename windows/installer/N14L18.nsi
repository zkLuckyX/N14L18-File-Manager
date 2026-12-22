; N14L18 File Manager — Offline Windows x64 Installer (NSIS Modern UI 2)
; Self-contained, per-user by default (no administrator elevation required).
; Does NOT register file associations, background services, or startup tasks.
; Preserves user settings under %LOCALAPPDATA%\N14L18\ on uninstall unless explicitly opted in.

Unicode True

!define APP_NAME "N14L18"
!define APP_DESC "N14L18 File Manager"
!define APP_VERSION "1.0.0"
!define APP_PUBLISHER "N14L18"
!define APP_EXE "N14L18.exe"
!define PUBLISH_DIR "..\artifacts\publish\win-x64"
!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APP_NAME}"

!include "MUI2.nsh"

Name "${APP_NAME} ${APP_VERSION}"
OutFile "..\artifacts\installer\N14L18-${APP_VERSION}-win-x64-Setup.exe"
InstallDir "$LOCALAPPDATA\Programs\${APP_NAME}"
InstallDirRegKey HKCU "Software\${APP_NAME}" "InstallDir"
RequestExecutionLevel user
SetCompressor /SOLID lzma

; Branding & Icons
!define MUI_ICON "..\assets\icons\N14L18.ico"
!define MUI_UNICON "..\assets\icons\N14L18.ico"
!define MUI_ABORTWARNING

; Installer pages
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_RUN "$INSTDIR\${APP_EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "Launch ${APP_NAME}"
!insertmacro MUI_PAGE_FINISH

; Uninstaller pages
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

!insertmacro MUI_LANGUAGE "English"

Section "${APP_NAME} (Required)" SecMain
    SectionIn RO
    SetOutPath "$INSTDIR"

    ; Copy entire self-contained Windows x64 publish directory
    File /r "${PUBLISH_DIR}\*.*"

    ; Store install directory for upgrades/uninstall
    WriteRegStr HKCU "Software\${APP_NAME}" "InstallDir" "$INSTDIR"

    ; Start Menu shortcuts
    CreateDirectory "$SMPROGRAMS\${APP_NAME}"
    CreateShortcut "$SMPROGRAMS\${APP_NAME}\${APP_NAME}.lnk" "$INSTDIR\${APP_EXE}" "" "$INSTDIR\${APP_EXE}" 0
    CreateShortcut "$SMPROGRAMS\${APP_NAME}\Uninstall ${APP_NAME}.lnk" "$INSTDIR\Uninstall.exe"

    ; Add/Remove Programs metadata (per-user HKCU)
    WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayName" "${APP_DESC}"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayVersion" "${APP_VERSION}"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "Publisher" "${APP_PUBLISHER}"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\${APP_EXE}"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
    WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoModify" 1
    WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoRepair" 1

    WriteUninstaller "$INSTDIR\Uninstall.exe"
SectionEnd

Section "Desktop Shortcut" SecDesktop
    CreateShortcut "$DESKTOP\${APP_NAME}.lnk" "$INSTDIR\${APP_EXE}" "" "$INSTDIR\${APP_EXE}" 0
SectionEnd

Section "Uninstall"
    ; Remove shortcuts
    Delete "$DESKTOP\${APP_NAME}.lnk"
    Delete "$SMPROGRAMS\${APP_NAME}\${APP_NAME}.lnk"
    Delete "$SMPROGRAMS\${APP_NAME}\Uninstall ${APP_NAME}.lnk"
    RMDir "$SMPROGRAMS\${APP_NAME}"

    ; Remove installed binaries
    RMDir /r "$INSTDIR"

    ; Remove registry keys
    DeleteRegKey HKCU "${UNINSTALL_KEY}"
    DeleteRegKey HKCU "Software\${APP_NAME}"

    ; Never delete user settings/bookmarks/logs without explicit consent
    MessageBox MB_YESNO|MB_ICONQUESTION|MB_DEFBUTTON2 \
        "Keep your ${APP_NAME} settings, bookmarks, and logs under %LOCALAPPDATA%\${APP_NAME}\?$\r$\n$\r$\nChoose Yes to keep them (recommended), or No to remove them." \
        IDYES KeepUserData
        RMDir /r "$LOCALAPPDATA\${APP_NAME}"
    KeepUserData:
SectionEnd
