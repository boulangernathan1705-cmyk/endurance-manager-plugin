@echo off
rem Installe ou met à jour le plugin Endurance Manager dans SimHub : double-clic, rien d'autre. Télécharge la dernière
rem DLL sur le site qui a donné ce fichier (ou prend celle posée à côté), ferme SimHub, sauvegarde la version en place,
rem migre les noms des commandes, installe la DLL vérifiée (empreinte SHA-256) puis relance SimHub. Une seule opération
rem journalisée : coupée n'importe où, elle est défaite au lancement suivant (DLL, ancien moteur et noms d'avant remis
rem et vérifiés) ; rien n'est relancé tant que l'état n'est pas vérifié. La partie PowerShell est en bas du fichier.
set "EM_SELF=%~f0"
set "EM_MODE=%~1"
powershell -NoProfile -ExecutionPolicy Bypass -Command "iex ((Get-Content -LiteralPath $env:EM_SELF -Raw -Encoding UTF8) -split '#\s*POWERSHELL\s*#')[1]"
exit /b

# POWERSHELL #
[Console]::OutputEncoding = [Text.Encoding]::UTF8
# The site this file came from: written in by the site's « Espace pilote » page when it hands the file out.
$site = '@@SITE@@'
$dll = Join-Path (Split-Path $env:EM_SELF) 'EnduranceManager.SimHub.dll'
$simhub = (Get-ItemProperty 'HKCU:\Software\SimHub' -ErrorAction SilentlyContinue).InstallDirectory
if (-not $simhub) { $simhub = 'C:\Program Files (x86)\SimHub' }
$target = Join-Path $simhub 'EnduranceManager.SimHub.dll'
$alone = Join-Path $simhub 'FMTCompanion.dll'
$aside = Join-Path $env:LOCALAPPDATA 'EnduranceManager\Ancien moteur'
# The install journal: written before anything changes (names or DLL), removed once the whole install is verified, or
# once it is undone and verified. Its presence at the next run means an install was cut: it is finished if everything is
# checked in place, otherwise undone (previous DLL, former standalone engine, former names) before anything else.
$state = Join-Path $env:LOCALAPPDATA 'EnduranceManager\Installation'
$journal = Join-Path $state 'en-cours.json'
# Run again as administrator, only for the SimHub folder: 'copie' installs, 'restaurer' puts the previous DLL back.
$mode = $env:EM_MODE
$elevated = $mode -eq 'copie' -or $mode -eq 'restaurer'
# CI only (EM_NONINTERACTIF=1): no question asked, the answer is always « fermer sans rien faire ». EM_TEST_COUPURE (CI
# only, with EM_NONINTERACTIF) stops the installer dead at one step, as a power cut would.
$quiet = $env:EM_NONINTERACTIF -eq '1'
function Cut($step) { if ($quiet -and $env:EM_TEST_COUPURE -eq $step) { Write-Host "[test] coupure : $step"; [Environment]::Exit(9) } }
# CI only: EM_TEST_ETAT=absent|<état> makes the migration's state answer missing or unknown during an undo.

function Sha($path) { if (Test-Path -LiteralPath $path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash } else { $null } }
function Done($text) { Write-Host ''; Write-Host $text; if (-not $elevated -and -not $quiet) { Read-Host 'Appuie sur Entrée pour fermer' | Out-Null } }
function Read-Journal { Get-Content -LiteralPath $journal -Raw -Encoding UTF8 -ErrorAction Stop | ConvertFrom-Json -ErrorAction Stop }
# Every step stops on any error (full disk, refused access, PowerShell error), then the journal is read back and must
# say exactly what was meant: otherwise it throws, and the caller changes nothing more.
function Write-Journal($data) {
    New-Item -ItemType Directory -Force $state -ErrorAction Stop | Out-Null
    $temp = "$journal.tmp"
    $text = $data | ConvertTo-Json -Depth 5 -ErrorAction Stop
    Set-Content -LiteralPath $temp -Value $text -Encoding UTF8 -ErrorAction Stop
    Move-Item -LiteralPath $temp $journal -Force -ErrorAction Stop
    $back = Read-Journal
    if (($back | ConvertTo-Json -Depth 5) -ne ($text | ConvertFrom-Json | ConvertTo-Json -Depth 5)) { throw 'journal relu différent de celui écrit' }
}
function Drop-Journal { Remove-Item -LiteralPath $journal -Force -ErrorAction Stop; if (Test-Path -LiteralPath $journal) { throw 'journal impossible à retirer' } }

# Write a DLL into SimHub's folder in one step: a full copy next to it, checked, then swapped in (File.Replace).
function Put-Dll($source, $sha) {
    $new = "$target.em-new"
    Copy-Item -LiteralPath $source -Destination $new -Force -ErrorAction Stop
    Unblock-File -LiteralPath $new
    if ((Sha $new) -ne $sha) { Remove-Item -LiteralPath $new -Force -ErrorAction SilentlyContinue; throw 'copie non conforme' }
    try { if (Test-Path -LiteralPath $target) { [IO.File]::Replace($new, $target, [NullString]::Value) } else { [IO.File]::Move($new, $target) } }
    finally { Remove-Item -LiteralPath $new -Force -ErrorAction SilentlyContinue }
    if ((Sha $target) -ne $sha) { throw 'DLL installée non conforme' }
}
# The install itself: the DLL, then an old standalone copy of the commands engine (from before it was built in, it would
# run twice) set aside to the place the journal already names, never deleted, its move checked.
function Copy-Plugin {
    $j = Read-Journal
    Put-Dll $dll $j.expected
    Cut 'apres-dll'
    if ($j.aloneSaved -and (Test-Path -LiteralPath $alone)) {
        New-Item -ItemType Directory -Force (Split-Path $j.aloneSaved) | Out-Null
        Move-Item -LiteralPath $alone $j.aloneSaved -ErrorAction Stop
        if ((Test-Path -LiteralPath $alone) -or (Sha $j.aloneSaved) -ne $j.aloneSha) { throw 'ancien moteur mal mis de côté' }
    }
}
# Back to what was there before, checked: the DLL (none: removed) and the standalone engine if it was set aside.
function Restore-Dll {
    $j = Read-Journal
    if (-not (Dll-Back)) {
        if ($j.previous) { Put-Dll $j.previous $j.previousSha }
        elseif (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Force -ErrorAction Stop }
    }
    if ($j.aloneSha -and -not (Test-Path -LiteralPath $alone) -and $j.aloneSaved -and (Test-Path -LiteralPath $j.aloneSaved)) {
        Copy-Item -LiteralPath $j.aloneSaved $alone -ErrorAction Stop
        if ((Sha $alone) -ne $j.aloneSha) { Remove-Item -LiteralPath $alone -Force -ErrorAction SilentlyContinue; throw 'ancien moteur mal remis' }
        Remove-Item -LiteralPath $j.aloneSaved -Force -ErrorAction SilentlyContinue
        Write-Host 'Ancien moteur remis a sa place.'
    }
}
# Directly, or as administrator when SimHub's folder needs it (refused: nothing done). The result is always checked by
# the caller, never assumed.
function In-SimHub($action, $elevatedMode) {
    try { & $action; return }
    catch { Write-Host "($($_.Exception.Message))"; Write-Host "Le dossier de SimHub demande les droits administrateur : accepte la fenêtre de Windows." }
    try { Start-Process $env:EM_SELF -ArgumentList $elevatedMode -Verb RunAs -Wait -WindowStyle Hidden } catch { Write-Host "(droits administrateur refusés)" }
}
function Installed-Ok { $j = Read-Journal; (Sha $target) -eq $j.expected -and -not (Test-Path -LiteralPath $alone) }
function Dll-Back { $j = Read-Journal; if ($j.previous) { (Sha $target) -eq $j.previousSha } else { -not (Test-Path -LiteralPath $target) } }
function Previous-Ok { $j = Read-Journal; (Dll-Back) -and (-not $j.aloneSha -or (Sha $alone) -eq $j.aloneSha) }

if ($mode -eq 'copie') { Copy-Plugin; return }
if ($mode -eq 'restaurer') { Restore-Dll; return }

# One installer at a time: a second one waits for nothing and changes nothing.
New-Item -ItemType Directory -Force $state | Out-Null
try { $installLock = [IO.File]::Open((Join-Path $state 'verrou'), 'OpenOrCreate', 'ReadWrite', 'None') }
catch { Done "Un autre installeur Endurance Manager est déjà en cours. Attends qu'il finisse, puis relance celui-ci si besoin."; return }

# The latest build from the site, checked against the size and fingerprint the site gives, next to this file.
if ($site -match '^https://') {
    Write-Host "Téléchargement du plugin depuis $site..."
    try {
        [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
        $info = Invoke-RestMethod "$site/downloads/simhub/v0/plugin.json" -UseBasicParsing
        $part = "$dll.part"
        Invoke-WebRequest "$site/downloads/simhub/v0/EnduranceManager.SimHub.dll" -OutFile $part -UseBasicParsing
        if ((Get-Item $part).Length -ne $info.size -or (Sha $part) -ne $info.sha256.ToUpper()) { Remove-Item $part; throw 'fichier abîmé' }
        Move-Item $part $dll -Force
        Write-Host "Version $($info.version) téléchargée."
    }
    catch { Done "Le téléchargement n'a pas marché ($($_.Exception.Message)). Vérifie ta connexion et relance cet installeur. SimHub n'a pas été modifié."; return }
}

if (-not (Test-Path $dll)) { Done "Le fichier EnduranceManager.SimHub.dll doit être dans le même dossier que cet installeur."; return }
if (-not (Test-Path (Join-Path $simhub 'SimHubWPF.exe'))) { Done "SimHub est introuvable ($simhub). Installe SimHub, lance-le une fois, puis relance cet installeur."; return }
$expected = Sha $dll

Write-Host 'Installation du plugin Endurance Manager dans SimHub'
$running = Get-Process SimHubWPF -ErrorAction SilentlyContinue
if ($running) {
    # Asked politely first; SimHub can stay in the tray or wait on a question, so after 15 s it is stopped: its settings
    # are saved as it goes.
    Write-Host 'Fermeture de SimHub...'
    $running | ForEach-Object { $null = $_.CloseMainWindow() }
    $running | ForEach-Object { $null = $_.WaitForExit(15000) }
    if (Get-Process SimHubWPF -ErrorAction SilentlyContinue) {
        Write-Host 'SimHub ne se ferme pas tout seul : arrêt forcé.'
        Get-Process SimHubWPF -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
        Start-Sleep 2
    }
    while (-not $quiet -and (Get-Process SimHubWPF -ErrorAction SilentlyContinue)) { Read-Host 'SimHub est encore ouvert : ferme-le, puis appuie sur Entrée' | Out-Null }
}

# The one migration of the commands' names (docs/identite-em.md), with the engine carried by the DLL being installed.
# Exit codes of Migrator.Cli: 0 done or nothing to do, 1 blocked before any change, 2 cancelled and restored (checked),
# 3 restore incomplete, 4 state uncertain. Only 0, 1 and 2 leave files SimHub and Stream Deck can open.
$tool = Join-Path $env:LOCALAPPDATA 'EnduranceManager\migration\outil'
$migrationRoot = Join-Path $env:LOCALAPPDATA 'EnduranceManager\Migration'
$deckData = Join-Path $env:APPDATA 'Elgato\StreamDeck'
$names = @("simhub=$simhub", "deck=$deckData")
$deckPath = $null
function Migration-Tool {
    New-Item -ItemType Directory -Force $tool | Out-Null
    $plugin = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll))
    foreach ($item in @(@('commands/EnduranceManager.Commands.dll', 'EnduranceManager.Commands.dll'), @('migration/lancer.ps1', 'lancer.ps1'))) {
        $stream = $plugin.GetManifestResourceStream($item[0])
        if ($null -eq $stream) { throw "$($item[0]) absent du plugin" }
        try { $file = [IO.File]::Create((Join-Path $tool $item[1])); try { $stream.CopyTo($file) } finally { $file.Dispose() } } finally { $stream.Dispose() }
    }
    Copy-Item (Join-Path $simhub 'Newtonsoft.Json.dll') $tool -Force -ErrorAction Stop
}
function Migration([string[]]$arguments) {
    $script:migrationLines = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $tool 'lancer.ps1') -Engine (Join-Path $tool 'EnduranceManager.Commands.dll') @arguments
    $code = $LASTEXITCODE
    $script:migrationLines | ForEach-Object { Write-Host $_ }
    return $code
}
# The migration's state, or $null when it cannot be known (no answer, tool error, a state this installer does not know).
$knownStates = @('Fresh', 'Legacy', 'Migrated', 'Mixed', 'Interrupted')
function Migration-State {
    $code = Migration (@('status') + $names)
    $line = $script:migrationLines | Where-Object { $_ -like 'ETAT=*' } | Select-Object -First 1
    if ($quiet -and $script:testState -and $env:EM_TEST_ETAT) { $line = if ($env:EM_TEST_ETAT -eq 'absent') { $null } else { 'ETAT=' + $env:EM_TEST_ETAT } }
    $value = if ($line) { $line -replace '^ETAT=', '' } else { $null }
    if (($code -ne 0 -and $code -ne 1) -or $knownStates -notcontains $value) { return $null }
    return $value
}
$mapperFile = Join-Path $simhub 'PluginsData\Common\ControlMapperPlugin.GeneralSettingsV2.json'
# The migration's backups only (named by their date), never the tool's folder next to them.
function Backups { if (Test-Path -LiteralPath $migrationRoot) { @(Get-ChildItem -LiteralPath $migrationRoot -Directory | Where-Object { $_.Name -match '^\d{8}-\d{6}-\d{3}$' } | ForEach-Object { $_.Name }) } else { @() } }
# Only when every file is checked: Stream Deck was closed by this installer, it comes back. Never after codes 3 and 4 or
# an undo that did not finish.
function Restart-Deck { if ($deckPath -and -not (Get-Process StreamDeck -ErrorAction SilentlyContinue)) { Start-Process -FilePath $deckPath -ErrorAction SilentlyContinue } }
# After codes 3 and 4: nothing is started again. The pilot can ask for the files saved before to be put back.
function Repair($what) {
    Write-Host ''
    Write-Host "$what Ne relance pas SimHub ni Stream Deck pour l'instant."
    while ($true) {
        if ($quiet -or (Read-Host 'R = remettre les fichiers sauvegardés maintenant, Entrée = fermer sans rien faire') -notmatch '^[rR]') {
            Done "Rien n'a été relancé. Relance cet installeur plus tard (il reprend), ou envoie une capture de cette fenêtre au support ; sauvegardes dans %LOCALAPPDATA%\EnduranceManager."
            return
        }
        if (Get-Process SimHubWPF, StreamDeck -ErrorAction SilentlyContinue) { Write-Host "SimHub ou Stream Deck est ouvert : quitte-les d'abord."; continue }
        if ((Migration (@('recover') + $names)) -eq 0) { Done 'Fichiers remis et vérifiés. Relance cet installeur pour reprendre.'; return }
        Write-Host "La remise n'a pas abouti."
    }
}
# The install named by the journal, undone and checked: DLL and standalone engine back, an interrupted migration
# finished, then the migration this install made undone (the backup the journal names, or the one and only backup that
# appeared after the journal). Back means: the same migration state as before the install AND the same Control Mapper
# file (the buttons' links) to the byte. Anything not provable (no answer, unknown or other state, two candidate backups,
# a file that differs) keeps the journal: nothing is declared undone, the next run starts again. Returns $true when back.
function Undo-Install {
    $j = Read-Journal
    if (-not (Previous-Ok)) { In-SimHub { Restore-Dll } 'restaurer' }
    if (-not (Previous-Ok)) { Write-Host "La version d'avant n'a pas pu être remise (dossier de SimHub). Copie : $($j.previous)"; return $false }
    Cut 'pendant-retour'
    $script:testState = $true
    try {
        $now = Migration-State
        if ($null -eq $now) { Write-Host 'État des noms impossible à lire : rien n''est déclaré remis.'; return $false }
        if ($now -eq 'Interrupted') {
            if ((Migration (@('recover') + $names)) -ne 0) { Write-Host 'Migration interrompue : remise des fichiers impossible.'; return $false }
            $now = Migration-State
            if ($null -eq $now -or $now -eq 'Interrupted') { Write-Host 'Migration interrompue : remise non vérifiée.'; return $false }
        }
        if ($j.migrationBackup) { $mine = @(Split-Path -Leaf $j.migrationBackup) }
        else { $before = @($j.backupsBefore); $mine = @(Backups | Where-Object { $before -notcontains $_ }) }
        if ($mine.Count -gt 1) { Write-Host "Plusieurs sauvegardes possibles pour cette installation ($($mine -join ', ')) : aucune n'est choisie au hasard."; return $false }
        if ($now -ne $j.stateBefore -and $mine.Count -eq 1) {
            if ((Migration (@('rollback', "backup=$(Join-Path $migrationRoot $mine[0])") + $names)) -ne 0) { Write-Host 'Retour aux anciens noms impossible.'; return $false }
            $now = Migration-State
        }
        if ($now -ne $j.stateBefore) { Write-Host "Noms non revenus à l'état d'avant (attendu $($j.stateBefore), lu $(if ($now) { $now } else { 'rien' }))."; return $false }
        if ((Sha $mapperFile) -ne $j.mapperSha) { Write-Host 'Associations des boutons (Control Mapper) différentes de celles d''avant.'; return $false }
    } finally { $script:testState = $false }
    try { Drop-Journal } catch { Write-Host "($($_.Exception.Message))"; return $false }
    return $true
}

try { Migration-Tool } catch { Done "Préparation de la migration impossible ($($_.Exception.Message)). SimHub n'a pas été modifié."; return }

# An install cut earlier (power cut, window closed, refused rights): kept if every part is in place and checked, otherwise
# undone before anything else.
if (Test-Path -LiteralPath $journal) {
    try { $j = Read-Journal } catch { Done "Journal d'une installation précédente illisible ($journal). Rien n'a été touché ; ne lance pas SimHub et envoie une capture au support."; return }
    $nowState = Migration-State
    if ($j.phase -eq 'copie' -and (Installed-Ok) -and ($nowState -eq 'Migrated' -or ($nowState -eq 'Fresh' -and -not $j.migrated))) {
        Write-Host 'Installation précédente : terminée et vérifiée.'
        try { Drop-Journal } catch { Done "Journal impossible à retirer ($($_.Exception.Message)). Rien d'autre n'a été fait."; return }
    } else {
        Write-Host 'Installation précédente interrompue : remise de la version d''avant.'
        if (-not (Undo-Install)) { Done "L'installation coupée n'a pas pu être défaite entièrement. Ne lance ni SimHub ni Stream Deck ; relance cet installeur (il reprend), ou envoie une capture au support."; return }
        Write-Host 'Version d''avant remise et vérifiée.'
    }
}

Write-Host 'Vérification des noms des commandes...'
$null = Migration (@('status') + $names)
if (($script:migrationLines | Where-Object { $_ -match 'DECK=1' }) -and (Get-Process StreamDeck -ErrorAction SilentlyContinue)) {
    $deckPath = (Get-Process StreamDeck | Select-Object -First 1).Path
    Write-Host 'Stream Deck doit être fermé (ses pages changent) : fermeture...'
    Get-Process StreamDeck -ErrorAction SilentlyContinue | ForEach-Object { try { $null = $_.CloseMainWindow() } catch { } }
    Start-Sleep 3
    while (Get-Process StreamDeck -ErrorAction SilentlyContinue) { Read-Host 'Quitte Stream Deck (icône près de l''horloge › Quitter), puis appuie sur Entrée' | Out-Null }
}

# Before anything changes: the version in place saved and checked, the journal written. A failure here changes nothing.
$previous = $null; $previousSha = $null; $aloneSha = $null; $aloneSaved = $null
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
try {
    if (Test-Path -LiteralPath $target) {
        $saved = Join-Path $state $stamp
        New-Item -ItemType Directory -Force $saved -ErrorAction Stop | Out-Null
        $previous = Join-Path $saved 'EnduranceManager.SimHub.dll'
        Copy-Item -LiteralPath $target $previous -Force -ErrorAction Stop
        $previousSha = Sha $target
        if ((Sha $previous) -ne $previousSha) { throw 'copie de la version actuelle non conforme' }
    }
    if (Test-Path -LiteralPath $alone) { $aloneSha = Sha $alone; $aloneSaved = Join-Path $aside "ancien-moteur-$stamp.dll" }
    # The state the undo must find again: the migration's state and the buttons' links (Control Mapper), known for sure.
    $stateBefore = Migration-State
    if ($null -eq $stateBefore -or $stateBefore -eq 'Interrupted') { throw "état des noms non vérifiable ($(if ($stateBefore) { $stateBefore } else { 'pas de réponse' }))" }
    Write-Journal ([ordered]@{ at = (Get-Date -Format o); phase = 'migration'; expected = $expected; previous = $previous; previousSha = $previousSha
                               aloneSha = $aloneSha; aloneSaved = $aloneSaved; migrated = $false; backupsBefore = @(Backups)
                               stateBefore = $stateBefore; mapperSha = (Sha $mapperFile); migrationBackup = $null })
} catch {
    # Nothing has changed yet: a half-written journal is taken away (and its removal checked) before saying so.
    $left = $false
    foreach ($file in @($journal, "$journal.tmp")) { try { if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file -Force -Recurse -ErrorAction Stop } } catch { $left = $true } }
    if ($left) { Done "Préparation impossible ($($_.Exception.Message)) et journal partiel impossible à retirer ($journal). Rien n'a été modifié ; retire ce fichier ou envoie une capture au support."; return }
    Restart-Deck
    Done "Préparation de l'installation impossible ($($_.Exception.Message) ; disque plein ou accès refusé ?) : aucune migration lancée, rien n'a été modifié."
    return
}
Cut 'avant-migration'

$migration = Migration (@('apply') + $names)
$migrated = [bool]($script:migrationLines | Where-Object { $_ -eq 'MIGRE=1' })
switch ($migration) {
    0 { }
    { $_ -eq 1 -or $_ -eq 2 } {
        # Nothing changed (1) or everything put back and checked (2): the journal goes, Stream Deck comes back.
        try { Drop-Journal } catch { Done "Journal impossible à retirer ($($_.Exception.Message)) : relance cet installeur."; return }
        Restart-Deck
        if ($migration -eq 1) { Done "Migration des noms bloquée avant toute modification (voir ci-dessus). Le plugin n'a pas été mis à jour ; ta version actuelle reste en place." }
        else { Done "Migration des noms annulée : tes fichiers ont été remis et vérifiés. Le plugin n'a pas été mis à jour ; ta version actuelle reste en place." }
        return
    }
    3 { Repair 'Migration des noms : restauration incomplète.'; return }
    default { Repair 'Migration des noms : état incertain.'; return }
}
Cut 'apres-migration'
# The migration's own backup, named in the journal: the undo will use exactly this one.
$backupLine = $script:migrationLines | Where-Object { $_ -like 'SAUVEGARDE=*' } | Select-Object -First 1
try {
    $j = Read-Journal; $j.phase = 'copie'; $j.migrated = $migrated
    $j.migrationBackup = if ($backupLine) { $backupLine -replace '^SAUVEGARDE=', '' } else { $null }
    Write-Journal $j
} catch {
    Write-Host "Journal impossible à mettre à jour ($($_.Exception.Message)) : retour à la version d'avant."
    if (-not (Undo-Install)) { Done "Retour à la version d'avant non vérifié. Ne lance ni SimHub ni Stream Deck ; relance cet installeur (il reprend), ou envoie une capture au support."; return }
    Restart-Deck
    Done "L'installation n'a pas pu se faire. Ta version d'avant est remise et vérifiée."
    return
}

In-SimHub { Copy-Plugin } 'copie'
Cut 'apres-copie'
if (-not (Installed-Ok)) {
    # The previous version comes back, checked; it reads the former names, so the migration just made is undone.
    if (-not (Undo-Install)) { Done "L'installation a échoué et n'a pas pu être défaite entièrement. Ne lance ni SimHub ni Stream Deck ; relance cet installeur (il reprend), ou envoie une capture au support."; return }
    Restart-Deck
    Done "L'installation n'a pas pu se faire. Ta version d'avant est remise et vérifiée."
    return
}
try { Drop-Journal } catch { Done "Plugin installé et vérifié, mais journal impossible à retirer ($($_.Exception.Message)) : relance cet installeur (il le reconnaîtra) avant de lancer SimHub."; return }
Restart-Deck

Write-Host 'Plugin installé et vérifié, SimHub redémarre.'
Start-Process (Join-Path $simhub 'SimHubWPF.exe') -WorkingDirectory $simhub
# The site's « Espace pilote » page opens, to link the plugin to the team (optional: the plugin works without the site).
if ($site -match '^https://') { Start-Process "$site/simhub.html#installer" }
Done "C'est fait. Dans SimHub, accepte le plugin « Endurance Manager » s'il te le demande. Pour le relier à ton équipe (facultatif) : sur le site, Espace pilote → « Crée ton code », puis ouvre Endurance Manager dans SimHub : il trouve le code tout seul."
