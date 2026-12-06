@echo off
rem Installe ou met à jour le plugin Endurance Manager dans SimHub : double-clic, rien d'autre. Télécharge la dernière
rem DLL sur le site qui a donné ce fichier (ou prend celle posée à côté), ferme SimHub, migre les noms des commandes,
rem installe la DLL vérifiée (empreinte SHA-256, ancienne version sauvegardée et remise en cas d'échec) puis relance
rem SimHub. La partie PowerShell est en bas du fichier.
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
# The install journal: written before SimHub's folder changes, removed once the installed DLL is verified. Its presence
# at the next run means an install was cut: the previous DLL (and names) come back first.
$state = Join-Path $env:LOCALAPPDATA 'EnduranceManager\Installation'
$journal = Join-Path $state 'en-cours.json'
# Run again as administrator, only for the SimHub folder: 'copie' installs, 'restaurer' puts the previous DLL back.
$mode = $env:EM_MODE
$elevated = $mode -eq 'copie' -or $mode -eq 'restaurer'
# CI only (EM_NONINTERACTIF=1): no question asked, the answer is always « fermer sans rien faire ».
$quiet = $env:EM_NONINTERACTIF -eq '1'

function Sha($path) { if (Test-Path -LiteralPath $path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash } else { $null } }
function Done($text) { Write-Host ''; Write-Host $text; if (-not $elevated -and -not $quiet) { Read-Host 'Appuie sur Entrée pour fermer' | Out-Null } }
function Read-Journal { Get-Content -LiteralPath $journal -Raw -Encoding UTF8 | ConvertFrom-Json }
function Write-Journal($data) {
    New-Item -ItemType Directory -Force $state | Out-Null
    $temp = "$journal.tmp"
    $data | ConvertTo-Json | Set-Content -LiteralPath $temp -Encoding UTF8
    Move-Item -LiteralPath $temp $journal -Force
}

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
# The install itself. An old standalone copy of the commands engine (from before it was built in) would run twice: it is
# set aside, never deleted, and its move is checked.
function Copy-Plugin {
    $j = Read-Journal
    Put-Dll $dll $j.expected
    if (Test-Path -LiteralPath $alone) {
        $sha = Sha $alone
        New-Item -ItemType Directory -Force $aside | Out-Null
        $dest = Join-Path $aside ('ancien-moteur-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.dll')
        Move-Item -LiteralPath $alone $dest -ErrorAction Stop
        if ((Test-Path -LiteralPath $alone) -or (Sha $dest) -ne $sha) { throw 'ancien moteur mal mis de côté' }
    }
}
# Back to the DLL that was there before (none: removed), checked.
function Restore-Dll {
    $j = Read-Journal
    if ($j.previous) { Put-Dll $j.previous $j.previousSha }
    elseif (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Force -ErrorAction Stop }
}
# Directly, or as administrator when SimHub's folder needs it. The result is always checked here, never assumed.
function In-SimHub($action, $elevatedMode) {
    try { & $action; return }
    catch { Write-Host "($($_.Exception.Message))"; Write-Host "Le dossier de SimHub demande les droits administrateur : accepte la fenêtre de Windows." }
    try { Start-Process $env:EM_SELF -ArgumentList $elevatedMode -Verb RunAs -Wait -WindowStyle Hidden } catch { }
}
function Installed-Ok { $j = Read-Journal; (Sha $target) -eq $j.expected -and -not (Test-Path -LiteralPath $alone) }
function Previous-Ok { $j = Read-Journal; if ($j.previous) { (Sha $target) -eq $j.previousSha } else { -not (Test-Path -LiteralPath $target) } }

if ($mode -eq 'copie') { Copy-Plugin; return }
if ($mode -eq 'restaurer') { Restore-Dll; return }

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
function Restart-Deck { if ($deckPath -and -not (Get-Process StreamDeck -ErrorAction SilentlyContinue)) { Start-Process -FilePath $deckPath -ErrorAction SilentlyContinue } }
# After codes 3 and 4: nothing is started again. The pilot can ask for the files saved before to be put back.
function Repair($what) {
    Write-Host ''
    Write-Host "$what Ne relance pas SimHub ni Stream Deck pour l'instant."
    while ($true) {
        if ($quiet -or (Read-Host 'R = remettre les fichiers sauvegardés maintenant, Entrée = fermer sans rien faire') -notmatch '^[rR]') {
            Done "Rien n'a été relancé. Envoie une capture de cette fenêtre au support ; sauvegardes dans %LOCALAPPDATA%\EnduranceManager."
            return
        }
        if (Get-Process SimHubWPF, StreamDeck -ErrorAction SilentlyContinue) { Write-Host "SimHub ou Stream Deck est ouvert : quitte-les d'abord."; continue }
        if ((Migration (@('recover') + $names)) -eq 0) { Restart-Deck; Done 'Fichiers remis et vérifiés. Relance cet installeur pour reprendre.'; return }
        Write-Host "La remise n'a pas abouti."
    }
}

try { Migration-Tool } catch { Done "Préparation de la migration impossible ($($_.Exception.Message)). SimHub n'a pas été modifié."; return }

# An install cut earlier (power cut, window closed): finished if its DLL is in place and checked, otherwise the previous
# DLL and the former names come back before anything else.
if (Test-Path -LiteralPath $journal) {
    $j = Read-Journal
    if ((Sha $target) -eq $j.expected -and -not (Test-Path -LiteralPath $alone)) {
        Write-Host 'Installation précédente : terminée et vérifiée.'
        Remove-Item -LiteralPath $journal -Force
    } else {
        Write-Host 'Installation précédente interrompue : remise de la version d''avant.'
        In-SimHub { Restore-Dll } 'restaurer'
        if (-not (Previous-Ok)) { Done "La version d'avant n'a pas pu être remise (dossier de SimHub). Ne lance pas SimHub ; envoie une capture au support. Copie : $($j.previous)"; return }
        # Names back too, unless already done before the cut (state no longer « Migrated »).
        $null = Migration (@('status') + $names)
        if ($j.migrated -and ($script:migrationLines -contains 'ETAT=Migrated')) {
            $undo = Migration (@('rollback') + $names)
            if ($undo -ne 0) { Repair 'Retour aux anciens noms impossible.'; return }
        }
        Remove-Item -LiteralPath $journal -Force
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
$migration = Migration (@('apply') + $names)
$migrated = [bool]($script:migrationLines | Where-Object { $_ -eq 'MIGRE=1' })
switch ($migration) {
    0 { }
    1 { Restart-Deck; Done "Migration des noms bloquée avant toute modification (voir ci-dessus). Le plugin n'a pas été mis à jour ; ta version actuelle reste en place."; return }
    2 { Restart-Deck; Done "Migration des noms annulée : tes fichiers ont été remis et vérifiés. Le plugin n'a pas été mis à jour ; ta version actuelle reste en place."; return }
    3 { Repair 'Migration des noms : restauration incomplète.'; return }
    default { Repair 'Migration des noms : état incertain.'; return }
}

# The previous DLL saved and fingerprinted, the journal written, then SimHub's folder changes.
$previous = $null; $previousSha = $null
if (Test-Path -LiteralPath $target) {
    $saved = Join-Path $state (Get-Date -Format 'yyyyMMdd-HHmmss')
    New-Item -ItemType Directory -Force $saved | Out-Null
    $previous = Join-Path $saved 'EnduranceManager.SimHub.dll'
    Copy-Item -LiteralPath $target $previous -Force
    $previousSha = Sha $target
    if ((Sha $previous) -ne $previousSha) { $undo = if ($migrated) { Migration (@('rollback') + $names) } else { 0 }; Restart-Deck; Done "Sauvegarde de la version actuelle impossible : rien n'a été installé$(if ($undo -ne 0) { ' (retour aux anciens noms à vérifier : capture au support)' })."; return }
}
Write-Journal ([ordered]@{ at = (Get-Date -Format o); expected = $expected; previous = $previous; previousSha = $previousSha; migrated = $migrated })

In-SimHub { Copy-Plugin } 'copie'
if (-not (Installed-Ok)) {
    # The previous version comes back, checked; it reads the former names, so the migration just made is undone.
    In-SimHub { Restore-Dll } 'restaurer'
    if (-not (Previous-Ok)) { Done "L'installation a échoué et la version d'avant n'a pas pu être remise. Ne lance pas SimHub ; relance cet installeur (il reprend), ou envoie une capture au support."; return }
    $undo = if ($migrated) { Migration (@('rollback') + $names) } else { 0 }
    if ($undo -ne 0) { Repair "L'installation a échoué ; retour aux anciens noms impossible."; return }
    Remove-Item -LiteralPath $journal -Force
    Restart-Deck
    Done "L'installation n'a pas pu se faire. Ta version d'avant est remise et vérifiée."
    return
}
Remove-Item -LiteralPath $journal -Force
Restart-Deck

Write-Host 'Plugin installé et vérifié, SimHub redémarre.'
Start-Process (Join-Path $simhub 'SimHubWPF.exe') -WorkingDirectory $simhub
# The site's « Espace pilote » page opens, to link the plugin to the team (optional: the plugin works without the site).
if ($site -match '^https://') { Start-Process "$site/simhub.html#installer" }
Done "C'est fait. Dans SimHub, accepte le plugin « Endurance Manager » s'il te le demande. Pour le relier à ton équipe (facultatif) : sur le site, Espace pilote → « Crée ton code », puis ouvre Endurance Manager dans SimHub : il trouve le code tout seul."
