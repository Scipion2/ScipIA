; Installer of ScipIA for Windows. Creer-Installateur.sh prepares the content, then calls makensis.
Unicode true
Target amd64-unicode
RequestExecutionLevel user
SetCompressor /SOLID lzma
ManifestDPIAware true

!include MUI2.nsh
!include LogicLib.nsh
!include WinVer.nsh
!include x64.nsh
!include Sections.nsh
!include FileFunc.nsh

!define REGISTRY_KEY "Software\ScipIA"
!define REMOVE_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\ScipIA"
!define DRIVE_FIXED 3
; Seconds left to ScipIA to close before an update
!define CLOSING_LIMIT 90

; 1 when ScipIA updates itself: no question, no new shortcut
Var IsUpdate
Var IsReopening

Name "ScipIA"
OutFile "${TARGET}"
InstallDir "C:\ScipIA"
BrandingText "ScipIA ${VERSION}"
ShowInstDetails show
VIProductVersion "${VERSION}.0"
VIAddVersionKey /LANG=1036 "ProductName" "ScipIA"
VIAddVersionKey /LANG=1036 "FileDescription" "Installation de ScipIA"
VIAddVersionKey /LANG=1036 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=1036 "LegalCopyright" ""

;[Section Pages]

!define MUI_ICON "${CONTENT}\Sources\ScipIA.Launcher\ScipIA.ico"
!define MUI_UNICON "${CONTENT}\Sources\ScipIA.Launcher\ScipIA.ico"
!define MUI_WELCOMEFINISHPAGE_BITMAP "Bienvenue.bmp"
!define MUI_HEADERIMAGE
!define MUI_HEADERIMAGE_RIGHT
!define MUI_HEADERIMAGE_BITMAP "Entete.bmp"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "Installer ScipIA ${VERSION}"
!define MUI_WELCOMEPAGE_TEXT "ScipIA est un assistant IA qui fonctionne sur ce PC, sans envoyer tes demandes sur internet.$\r$\n$\r$\nUne ancienne version est mise à jour. Tes projets, tes modèles et tes journaux restent en place.$\r$\n$\r$\nLe moteur et les modèles ne sont pas dans cet installateur. Deux moyens de les ajouter :$\r$\n$\r$\n- copier les dossiers Modeles et Outils d'un autre PC à côté de cet installateur$\r$\n$\r$\n- les télécharger depuis les paramètres de ScipIA, après ton accord"
!define MUI_DIRECTORYPAGE_TEXT_TOP "Les modèles pèsent de 3 à 22 Go chacun : choisis un disque qui a de la place. Le dossier doit être vide, ou contenir déjà ScipIA."
!define MUI_PAGE_CUSTOMFUNCTION_LEAVE IsFolderAccepted
!define MUI_FINISHPAGE_RUN "$INSTDIR\Launcher\ScipIA.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Ouvrir ScipIA"
!define MUI_FINISHPAGE_TITLE "ScipIA est installé"
!define MUI_FINISHPAGE_TEXT "Au premier démarrage, ScipIA lit la carte graphique et la mémoire, puis propose les modèles qui conviennent à ce PC. Paramètres montre aussi ce qui manque."

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_COMPONENTS
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "French"

;[Section Checks]

!macro SetClosedChecked
    ; ScipIA keeps this file open as long as it runs
    ClearErrors
    ${If} ${FileExists} "$INSTDIR\Journaux\session.lock"
        FileOpen $R0 "$INSTDIR\Journaux\session.lock" a
        ${If} ${Errors}
            MessageBox MB_OK|MB_ICONEXCLAMATION "ScipIA est ouverte. Ferme-la, puis recommence." /SD IDOK
            SetErrorLevel 3
            Abort "ScipIA est ouverte."
        ${EndIf}
        FileClose $R0
    ${EndIf}
!macroend
; Stops when ScipIA is running from the folder.

Function SetClosingWaited

    ; $R3 counts the seconds, both files are free only once ScipIA has really ended
    ${For} $R3 1 ${CLOSING_LIMIT}
        ; Reading the error flag also clears it, so the answer is kept in $R5
        StrCpy $R5 0
        ${If} ${FileExists} "$INSTDIR\Journaux\session.lock"
            ClearErrors
            FileOpen $R0 "$INSTDIR\Journaux\session.lock" a
            ${If} ${Errors}
                StrCpy $R5 1
            ${Else}
                FileClose $R0
            ${EndIf}
        ${EndIf}
        ${If} ${FileExists} "$INSTDIR\App\Windows\ScipIA.User.Desktop.dll"
            ClearErrors
            FileOpen $R0 "$INSTDIR\App\Windows\ScipIA.User.Desktop.dll" a
            ${If} ${Errors}
                StrCpy $R5 1
            ${Else}
                FileClose $R0
            ${EndIf}
        ${EndIf}
        ${If} $R5 == 0
            Return
        ${EndIf}
        Sleep 1000
    ${Next}

FunctionEnd
; Waits for the end of the ScipIA that started this update.

Function SetUpdateReported

    ; $R4 holds the text
    FileOpen $R0 "$INSTDIR\Journaux\mise-a-jour.log" a
    FileSeek $R0 0 END
    ${GetTime} "" "L" $0 $1 $2 $3 $4 $5 $6
    FileWriteUTF16LE $R0 "$2-$1-$0 $4:$5 - ${VERSION} : $R4$\r$\n"
    FileClose $R0

FunctionEnd
; Writes one line about the update.

Function GetFolderProblem

    ; Returns the reason in $R1, empty when the folder can be used
    StrCpy $R1 ""

    ${If} ${FileExists} "$INSTDIR\*.*"
    ${AndIfNot} ${FileExists} "$INSTDIR\ScipIA.root"
        ${DirState} "$INSTDIR" $R0
        ${If} $R0 == 1
            StrCpy $R1 "Ce dossier contient déjà autre chose. Choisis un dossier vide, par exemple $INSTDIR\ScipIA."
            Return
        ${EndIf}
    ${EndIf}

    StrCpy $R2 1
    ${If} ${FileExists} "$INSTDIR\*.*"
        StrCpy $R2 0
    ${EndIf}

    ClearErrors
    CreateDirectory "$INSTDIR"
    FileOpen $R0 "$INSTDIR\essai.tmp" w
    ${If} ${Errors}
        StrCpy $R1 "Impossible d'écrire dans $INSTDIR. Choisis un autre dossier, par exemple C:\ScipIA."
    ${Else}
        FileClose $R0
        Delete "$INSTDIR\essai.tmp"
    ${EndIf}

    ; Nothing stays behind if the user goes back
    ${If} $R2 == 1
        RMDir "$INSTDIR"
    ${EndIf}

FunctionEnd
; Refuses a folder used by something else, or protected by Windows.

Function IsFolderAccepted

    Call GetFolderProblem
    ${If} $R1 != ""
        MessageBox MB_OK|MB_ICONEXCLAMATION "$R1"
        Abort
    ${EndIf}

FunctionEnd
; Checks the folder when the page is left.

;[Section Content]

InstType "Complète"

Section "ScipIA" MainSection

    SectionIn RO 1
    Call GetFolderProblem
    ${If} $R1 != ""
        DetailPrint "$R1"
        SetErrorLevel 4
        Abort "$R1"
    ${EndIf}
    ${If} $IsUpdate == 1
        Call SetClosingWaited
    ${EndIf}
    !insertmacro SetClosedChecked

    ; The old version is put aside, not deleted: it comes back if something goes wrong
    RMDir /r "$INSTDIR\App.ancien"
    ${If} ${FileExists} "$INSTDIR\App\*.*"
        ClearErrors
        Rename "$INSTDIR\App" "$INSTDIR\App.ancien"
        ${If} ${Errors}
            StrCpy $R4 "impossible, un fichier de ScipIA est encore utilise"
            Call SetUpdateReported
            MessageBox MB_OK|MB_ICONEXCLAMATION "Un fichier de ScipIA est encore utilisé. Ferme les fenêtres de ScipIA, puis recommence." /SD IDOK
            SetErrorLevel 3
            Abort "Un fichier de ScipIA est encore utilisé."
        ${EndIf}
    ${EndIf}

    ClearErrors
    SetOutPath "$INSTDIR"
    File "${CONTENT}\ScipIA.root"
    File "${CONTENT}\LISEZMOI.md"
    SetOutPath "$INSTDIR\App"
    File /r "${CONTENT}\App\*.*"

    ; Made for this computer, not present in the installer
    ${If} ${FileExists} "$INSTDIR\App.ancien\Linux\*.*"
        Rename "$INSTDIR\App.ancien\Linux" "$INSTDIR\App\Linux"
    ${EndIf}

    ${If} ${Errors}
    ${OrIfNot} ${FileExists} "$INSTDIR\App\Windows\ScipIA.User.Desktop.exe"
        SetOutPath "$INSTDIR"
        RMDir /r "$INSTDIR\App"
        Rename "$INSTDIR\App.ancien" "$INSTDIR\App"
        StrCpy $R4 "echec de la copie, l'ancienne version est remise en place"
        Call SetUpdateReported
        MessageBox MB_OK|MB_ICONEXCLAMATION "La copie a échoué. Vérifie la place libre, puis recommence. L'ancienne version est toujours là." /SD IDOK
        SetErrorLevel 6
        Abort "La copie a échoué."
    ${EndIf}

    RMDir /r "$INSTDIR\App.ancien"
    SetOutPath "$INSTDIR\Launcher"
    File "${CONTENT}\Launcher\*.*"
    SetOutPath "$INSTDIR\Telephone"
    File "${CONTENT}\Telephone\ScipIA.apk"
    CreateDirectory "$INSTDIR\Projets"
    CreateDirectory "$INSTDIR\Modeles"
    CreateDirectory "$INSTDIR\Outils"
    CreateDirectory "$INSTDIR\Journaux"

    SetOutPath "$INSTDIR\Launcher"
    CreateShortCut "$SMPROGRAMS\ScipIA.lnk" "$INSTDIR\Launcher\ScipIA.exe"
    WriteUninstaller "$INSTDIR\Desinstaller-ScipIA.exe"
    WriteRegStr HKCU "${REGISTRY_KEY}" "Folder" "$INSTDIR"
    WriteRegStr HKCU "${REMOVE_KEY}" "DisplayName" "ScipIA"
    WriteRegStr HKCU "${REMOVE_KEY}" "DisplayVersion" "${VERSION}"
    WriteRegStr HKCU "${REMOVE_KEY}" "DisplayIcon" "$INSTDIR\Launcher\ScipIA.exe"
    WriteRegStr HKCU "${REMOVE_KEY}" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "${REMOVE_KEY}" "UninstallString" '"$INSTDIR\Desinstaller-ScipIA.exe"'
    WriteRegDWORD HKCU "${REMOVE_KEY}" "NoModify" 1
    WriteRegDWORD HKCU "${REMOVE_KEY}" "NoRepair" 1

    ${If} $IsUpdate == 1
        StrCpy $R4 "installee"
        Call SetUpdateReported
    ${EndIf}

SectionEnd
; Writes the application. Projects, models, tools and journals are never replaced.

Section "Raccourci sur le bureau" DesktopSection

    SectionIn 1
    SetOutPath "$INSTDIR\Launcher"
    CreateShortCut "$DESKTOP\ScipIA.lnk" "$INSTDIR\Launcher\ScipIA.exe"

SectionEnd
; Adds the icon of the desktop.

Section "Tailscale, pour relier le téléphone" NetworkSection

    SectionIn 1
    ${If} ${Silent}
        ; Without a window, nobody could answer Windows
        DetailPrint "Tailscale n'est pas installé en mode silencieux."
    ${Else}
        DetailPrint "Installation de Tailscale. Windows va te demander ton accord."
        ExecWait '"$INSTDIR\App\dotnet\dotnet.exe" "$INSTDIR\App\ScipIA.User.Console.dll" tailscale'
        ${IfNot} ${FileExists} "$PROGRAMFILES64\Tailscale\tailscale-ipn.exe"
            MessageBox MB_OK|MB_ICONINFORMATION "Tailscale n'a pas été installé. ScipIA fonctionne sans lui. Pour relier un téléphone, clique plus tard sur Installer Tailscale, dans la page Téléphone."
        ${EndIf}
    ${EndIf}

SectionEnd
; ScipIA downloads the official setup program of Tailscale, checks it, then opens it.

Section /o "Modèles et outils posés à côté" CopySection

    ${If} ${FileExists} "$EXEDIR\Modeles\*.gguf"
        DetailPrint "Copie des modèles, cela peut durer plusieurs minutes."
        ClearErrors
        CopyFiles "$EXEDIR\Modeles\*.gguf" "$INSTDIR\Modeles"
        ${If} ${Errors}
            MessageBox MB_OK|MB_ICONEXCLAMATION "La copie des modèles n'est pas complète. Vérifie la place libre, puis relance l'installateur." /SD IDOK
            SetErrorLevel 5
        ${EndIf}
        ${IfNot} ${FileExists} "$INSTDIR\Modeles\catalogue.json"
            CopyFiles /SILENT "$EXEDIR\Modeles\catalogue.json" "$INSTDIR\Modeles"
        ${EndIf}
    ${EndIf}

    ${If} ${FileExists} "$EXEDIR\Outils\*.*"
        DetailPrint "Copie des outils."
        ClearErrors
        CopyFiles "$EXEDIR\Outils\*.*" "$INSTDIR\Outils"
        ${If} ${Errors}
            MessageBox MB_OK|MB_ICONEXCLAMATION "La copie des outils n'est pas complète. Vérifie la place libre, puis relance l'installateur." /SD IDOK
            SetErrorLevel 5
        ${EndIf}
    ${EndIf}

SectionEnd
; Copies the folders brought from another computer, so nothing has to be downloaded.

!macro SetSourcesAside NAME
    ${If} ${FileExists} "$INSTDIR\${NAME}\*.*"
        RMDir /r "$INSTDIR\${NAME}.ancien"
        ClearErrors
        Rename "$INSTDIR\${NAME}" "$INSTDIR\${NAME}.ancien"
        ${If} ${Errors}
            MessageBox MB_OK|MB_ICONEXCLAMATION "Le dossier ${NAME} est utilisé par un autre programme. Ferme-le, puis relance l'installateur." /SD IDOK
            SetErrorLevel 6
            Return
        ${EndIf}
    ${EndIf}
!macroend
; Keeps the previous code aside: mixed with the new one, it would no longer compile.

Section /o "Code source de ScipIA" SourceSection

    !insertmacro SetSourcesAside "Sources"
    !insertmacro SetSourcesAside "Tests"
    SetOutPath "$INSTDIR"
    File "${CONTENT}\Directory.Build.props"
    SetOutPath "$INSTDIR\Sources"
    File /r /x bin /x obj /x signature.* "${CONTENT}\Sources\*.*"
    SetOutPath "$INSTDIR\Tests"
    File /r /x bin /x obj "${CONTENT}\Tests\*.*"

SectionEnd
; Adds what is needed to read or rebuild ScipIA.

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
!insertmacro MUI_DESCRIPTION_TEXT ${MainSection} "L'application, le .NET qui la fait fonctionner et l'application du téléphone."
!insertmacro MUI_DESCRIPTION_TEXT ${DesktopSection} "Une icône sur le bureau, en plus du menu Démarrer."
!insertmacro MUI_DESCRIPTION_TEXT ${NetworkSection} "Le réseau privé entre ce PC et ton téléphone. Télécharge environ 170 Mo depuis tailscale.com."
!insertmacro MUI_DESCRIPTION_TEXT ${CopySection} "Copie les dossiers Modeles et Outils placés à côté de l'installateur. Aucun téléchargement."
!insertmacro MUI_DESCRIPTION_TEXT ${SourceSection} "Le code et les tests de ScipIA. Inutile pour s'en servir. Le code déjà présent est gardé dans Sources.ancien."
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Function .onInstSuccess

    ${If} $IsReopening == 1
        Exec '"$INSTDIR\Launcher\ScipIA.exe"'
    ${EndIf}

FunctionEnd
; Opens the new version when the user chose to update at once.

Function .onInstFailed

    ${If} $IsReopening == 1
        Exec '"$INSTDIR\Launcher\ScipIA.exe"'
    ${EndIf}

FunctionEnd
; The previous version is still there.

Function .onInit

    StrCpy $IsUpdate 0
    StrCpy $IsReopening 0
    ${GetParameters} $R0
    ClearErrors
    ${GetOptions} $R0 "/MAJ" $R1
    ${IfNot} ${Errors}
        StrCpy $IsUpdate 1
        SectionSetFlags ${DesktopSection} 0
        SectionSetFlags ${NetworkSection} 0
    ${EndIf}
    ClearErrors
    ${GetOptions} $R0 "/OUVRIR" $R1
    ${IfNot} ${Errors}
        StrCpy $IsReopening 1
    ${EndIf}

    ${IfNot} ${RunningX64}
    ${OrIfNot} ${AtLeastWin10}
        MessageBox MB_OK|MB_ICONSTOP "ScipIA demande Windows 10 ou 11 en 64 bits." /SD IDOK
        SetErrorLevel 2
        Abort
    ${EndIf}

    ; A folder given with /D= is kept
    ${If} $INSTDIR == "C:\ScipIA"
        ReadRegStr $R0 HKCU "${REGISTRY_KEY}" "Folder"
        System::Call 'kernel32::GetDriveTypeW(w "D:\")i.R1'
        ${If} $R0 != ""
        ${AndIf} ${FileExists} "$R0\ScipIA.root"
            StrCpy $INSTDIR $R0
        ${ElseIf} ${FileExists} "D:\ScipIA\ScipIA.root"
            StrCpy $INSTDIR "D:\ScipIA"
        ${ElseIf} ${FileExists} "C:\ScipIA\ScipIA.root"
            StrCpy $INSTDIR "C:\ScipIA"
        ${ElseIf} $R1 == ${DRIVE_FIXED}
            StrCpy $INSTDIR "D:\ScipIA"
        ${EndIf}
    ${EndIf}

    ; Already there: it updates itself, nothing to do
    ${If} ${FileExists} "$PROGRAMFILES64\Tailscale\tailscale-ipn.exe"
        SectionSetFlags ${NetworkSection} ${SF_RO}
    ${EndIf}

    ${If} ${FileExists} "$EXEDIR\Modeles\*.gguf"
    ${OrIf} ${FileExists} "$EXEDIR\Outils\*.*"
        ; Running the installer from the folder of ScipIA itself has nothing to copy
        ${If} $EXEDIR != $INSTDIR
            !insertmacro SelectSection ${CopySection}
        ${EndIf}
    ${Else}
        SectionSetFlags ${CopySection} ${SF_RO}
    ${EndIf}

FunctionEnd
; Finds the folder to use and what lies next to the installer.

;[Section Removal]

Function un.onInit

    ${IfNot} ${FileExists} "$INSTDIR\ScipIA.root"
        MessageBox MB_OK|MB_ICONSTOP "Ce dossier n'est pas celui de ScipIA. Rien n'est supprimé." /SD IDOK
        SetErrorLevel 4
        Abort
    ${EndIf}
    !insertmacro SetClosedChecked

FunctionEnd
; Never removes anything from another folder.

Section "un.ScipIA" RemoveMain

    SectionIn RO
    RMDir /r "$INSTDIR\App"
    RMDir /r "$INSTDIR\Launcher"
    Delete "$INSTDIR\Telephone\ScipIA.apk"
    RMDir "$INSTDIR\Telephone"
    Delete "$INSTDIR\LISEZMOI.md"
    Delete "$INSTDIR\Desinstaller-ScipIA.exe"
    Delete "$SMPROGRAMS\ScipIA.lnk"
    Delete "$DESKTOP\ScipIA.lnk"
    DeleteRegKey HKCU "${REMOVE_KEY}"
    DeleteRegKey HKCU "${REGISTRY_KEY}"

SectionEnd
; Removes the application only.

Section /o "un.Modèles et outils" RemoveModels

    RMDir /r "$INSTDIR\Modeles"
    RMDir /r "$INSTDIR\Outils"

SectionEnd
; Removes the downloads, only when asked.

Section /o "un.Code source" RemoveSources

    RMDir /r "$INSTDIR\Sources"
    RMDir /r "$INSTDIR\Tests"
    RMDir /r "$INSTDIR\Sources.ancien"
    RMDir /r "$INSTDIR\Tests.ancien"
    RMDir /r "$INSTDIR\Installation"
    Delete "$INSTDIR\Directory.Build.props"

SectionEnd
; Removes the code of ScipIA, only when asked.

Section /o "un.Projets et journaux" RemoveProjects

    RMDir /r "$INSTDIR\Projets"
    RMDir /r "$INSTDIR\Journaux"

SectionEnd
; Removes the work of the user, only when asked.

Section "-un.End"

    RMDir "$INSTDIR\Projets"
    RMDir "$INSTDIR\Modeles"
    RMDir "$INSTDIR\Outils"
    RMDir "$INSTDIR\Journaux"

    ; The marker stays with what is kept, so ScipIA can be installed there again
    StrCpy $R0 0
    FindFirst $R1 $R2 "$INSTDIR\*.*"
    ${DoWhile} $R2 != ""
        ${If} $R2 != "."
        ${AndIf} $R2 != ".."
            IntOp $R0 $R0 + 1
        ${EndIf}
        FindNext $R1 $R2
    ${Loop}
    FindClose $R1

    ${If} $R0 == 1
        Delete "$INSTDIR\ScipIA.root"
        SetOutPath "$TEMP"
        RMDir "$INSTDIR"
    ${EndIf}

SectionEnd
; Removes the empty folders.

!insertmacro MUI_UNFUNCTION_DESCRIPTION_BEGIN
!insertmacro MUI_DESCRIPTION_TEXT ${RemoveMain} "L'application et ses raccourcis."
!insertmacro MUI_DESCRIPTION_TEXT ${RemoveModels} "Plusieurs dizaines de Go. Il faudra les télécharger de nouveau."
!insertmacro MUI_DESCRIPTION_TEXT ${RemoveSources} "Le code de ScipIA, avec tes modifications."
!insertmacro MUI_DESCRIPTION_TEXT ${RemoveProjects} "Tous les projets créés avec ScipIA. Impossible à annuler."
!insertmacro MUI_UNFUNCTION_DESCRIPTION_END
