; SlideGenius kurulum sihirbazı
Unicode true
!define APP "SlideGenius"
!define VER "1.0.0"
!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APP}"
!include MUI2.nsh
!include x64.nsh
!include WinVer.nsh
!include FileFunc.nsh
!include LogicLib.nsh
!include Sections.nsh
Name "${APP}"
OutFile "..\dist\SlideGenius-Setup.exe"
InstallDir "$LOCALAPPDATA\Programs\${APP}"
InstallDirRegKey HKCU "Software\${APP}" "Klasor"
RequestExecutionLevel user
SetCompressor /SOLID lzma
SetCompressorDictSize 32
VIProductVersion "1.0.0.0"
VIAddVersionKey /LANG=1055 "ProductName" "${APP}"
VIAddVersionKey /LANG=1055 "FileDescription" "${APP} Kurulumu"
VIAddVersionKey /LANG=1055 "FileVersion" "${VER}"
VIAddVersionKey /LANG=1055 "ProductVersion" "${VER}"
VIAddVersionKey /LANG=1055 "CompanyName" "Furkan Baykal"
VIAddVersionKey /LANG=1055 "LegalCopyright" "© 2026 Furkan Baykal"
!define MUI_ICON "..\assets\slidegenius.ico"
!define MUI_UNICON "..\assets\slidegenius.ico"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "SlideGenius ${VER} kurulumu"
!define MUI_WELCOMEPAGE_TEXT "Bu sihirbaz SlideGenius'u bilgisayarına kurar.$\r$\n$\r$\nGerekli her şey paketin içindedir; ayrıca .NET, PowerPoint veya LibreOffice kurman gerekmez.$\r$\n$\r$\nDevam etmek için İleri'ye tıkla."
!define MUI_FINISHPAGE_RUN "$INSTDIR\SlideGenius.exe"
!define MUI_FINISHPAGE_RUN_TEXT "SlideGenius'u başlat"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_LICENSE "..\LICENSE"
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_COMPONENTS
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Turkish"

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "SlideGenius 64 bit Windows gerektirir." /SD IDOK
    Abort
  ${EndIf}
  ${IfNot} ${AtLeastWin10}
    MessageBox MB_ICONSTOP "SlideGenius Windows 10 veya 11 gerektirir." /SD IDOK
    Abort
  ${EndIf}
FunctionEnd

!macro KapaliMi un
Function ${un}KapaliMi
  tekrar:
  ${If} ${FileExists} "$INSTDIR\SlideGenius.exe"
    ClearErrors
    FileOpen $0 "$INSTDIR\SlideGenius.exe" a
    ${If} ${Errors}
      MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "SlideGenius açık görünüyor. Kapatıp yeniden dene." /SD IDCANCEL IDRETRY tekrar
      Abort
    ${EndIf}
    FileClose $0
  ${EndIf}
FunctionEnd
!macroend
!insertmacro KapaliMi ""
!insertmacro KapaliMi "un."

Section "SlideGenius (gerekli)" S1
  SectionIn RO
  Call KapaliMi
  SetOutPath "$INSTDIR"
  RMDir /r "$INSTDIR\libvlc"
  RMDir /r "$INSTDIR\resources"
  File /r "..\dist\SlideGenius\*.*"
  WriteUninstaller "$INSTDIR\Kaldir.exe"
  WriteRegStr HKCU "Software\${APP}" "Klasor" "$INSTDIR"
  WriteRegStr HKCU "${KEY}" "DisplayName" "${APP}"
  WriteRegStr HKCU "${KEY}" "DisplayVersion" "${VER}"
  WriteRegStr HKCU "${KEY}" "Publisher" "Furkan Baykal"
  WriteRegStr HKCU "${KEY}" "DisplayIcon" "$INSTDIR\SlideGenius.exe"
  WriteRegStr HKCU "${KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${KEY}" "UninstallString" '"$INSTDIR\Kaldir.exe"'
  WriteRegStr HKCU "${KEY}" "QuietUninstallString" '"$INSTDIR\Kaldir.exe" /S'
  WriteRegDWORD HKCU "${KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${KEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegDWORD HKCU "${KEY}" "EstimatedSize" "$0"
SectionEnd
Section "Başlat menüsü kısayolu" S2
  CreateShortcut "$SMPROGRAMS\${APP}.lnk" "$INSTDIR\SlideGenius.exe"
SectionEnd
Section "Masaüstü kısayolu" S3
  CreateShortcut "$DESKTOP\${APP}.lnk" "$INSTDIR\SlideGenius.exe"
SectionEnd
Section ".sgx dosyalarını SlideGenius ile aç" S4
  WriteRegStr HKCU "Software\Classes\.sgx" "" "SlideGenius.Proje"
  WriteRegStr HKCU "Software\Classes\SlideGenius.Proje" "" "SlideGenius projesi"
  WriteRegStr HKCU "Software\Classes\SlideGenius.Proje\DefaultIcon" "" "$INSTDIR\SlideGenius.exe,0"
  WriteRegStr HKCU "Software\Classes\SlideGenius.Proje\shell\open\command" "" '"$INSTDIR\SlideGenius.exe" "%1"'
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
SectionEnd

Section "un.SlideGenius" U1
  SectionIn RO
  Call un.KapaliMi
  ; Yalnız bilinen dosyalar silinir; klasöre sonradan konan dosyalara dokunulmaz
  RMDir /r "$INSTDIR\libvlc"
  RMDir /r "$INSTDIR\resources"
  RMDir /r "$INSTDIR\tr"
  RMDir /r "$INSTDIR\en"
  Delete "$INSTDIR\*.dll"
  Delete "$INSTDIR\SlideGenius.*"
  Delete "$INSTDIR\createdump.exe"
  Delete "$INSTDIR\LISANSLAR.txt"
  Delete "$INSTDIR\*.pdb"
  Delete "$INSTDIR\*.xml"
  Delete "$INSTDIR\Kaldir.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\${APP}.lnk"
  Delete "$DESKTOP\${APP}.lnk"
  DeleteRegKey HKCU "${KEY}"
  DeleteRegKey HKCU "Software\${APP}"
  ReadRegStr $0 HKCU "Software\Classes\.sgx" ""
  ${If} $0 == "SlideGenius.Proje"
    DeleteRegKey HKCU "Software\Classes\.sgx"
  ${EndIf}
  DeleteRegKey HKCU "Software\Classes\SlideGenius.Proje"
SectionEnd
Section /o "un.Ayarları, yedekleri ve kendi şablonlarımı da sil" U2
  RMDir /r "$LOCALAPPDATA\SlideGenius"
SectionEnd
!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${S1} "Uygulama, yazı tipleri, sözlükler ve medya motoru."
  !insertmacro MUI_DESCRIPTION_TEXT ${S2} "Başlat menüsüne ekler."
  !insertmacro MUI_DESCRIPTION_TEXT ${S3} "Masaüstüne ekler."
  !insertmacro MUI_DESCRIPTION_TEXT ${S4} "Proje dosyasına çift tıklayınca SlideGenius açılır."
!insertmacro MUI_FUNCTION_DESCRIPTION_END
!insertmacro MUI_UNFUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${U1} "Program dosyaları ve kısayollar."
  !insertmacro MUI_DESCRIPTION_TEXT ${U2} "İşaretlemezsen ayarların, sürüm geçmişin ve şablonların kalır."
!insertmacro MUI_UNFUNCTION_DESCRIPTION_END
