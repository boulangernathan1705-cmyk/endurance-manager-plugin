@echo off
rem Installe ou met à jour Endurance Manager : sauvegarde, copie atomique et vérification SHA-256.
rem La configuration des pilotes, les associations et le Stream Deck ne sont jamais modifiés.
rem Utiliser uniquement sur une installation neuve ou une configuration Endurance Manager validée.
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
# Journal de la DLL uniquement ; les journaux antérieurs à ce format ne sont jamais interprétés.
$state = Join-Path $env:LOCALAPPDATA 'EnduranceManager\Installation'
$journal = Join-Path $state 'en-cours.json'
# Run again as administrator, only for the SimHub folder: 'copie' installs, 'restaurer' puts the previous DLL back.
$mode = $env:EM_MODE
$elevated = $mode -eq 'copie' -or $mode -eq 'restaurer'
# CI only (EM_NONINTERACTIF=1): no question asked, the answer is always « fermer sans rien faire ». EM_TEST_COUPURE (CI
# only, with EM_NONINTERACTIF) stops the installer dead at one step, as a power cut would.
$quiet = $env:EM_NONINTERACTIF -eq '1'
function Cut($step) { if ($quiet -and $env:EM_TEST_COUPURE -eq $step) { Write-Host "[test] coupure : $step"; [Environment]::Exit(9) } }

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
# Installation et retour de la DLL, sans toucher aux configurations.
function Copy-Plugin {
    $j = Read-Journal
    if ($j.schema -ne 2) { throw 'Journal incompatible' }
    if (Get-Process SimHubWPF -ErrorAction SilentlyContinue) { throw 'SimHub est ouvert' }
    Put-Dll $dll $j.expected
    Cut 'apres-dll'
}
function Restore-Dll {
    $j = Read-Journal
    if ($j.schema -ne 2) { throw 'Journal incompatible' }
    if (Get-Process SimHubWPF -ErrorAction SilentlyContinue) { throw 'SimHub est ouvert' }
    if (-not (Dll-Back)) {
        if ($j.previous) { Put-Dll $j.previous $j.previousSha }
        elseif (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Force -ErrorAction Stop }
    }
}
# Directly, or as administrator when SimHub's folder needs it (refused: nothing done). The result is always checked by
# the caller, never assumed.
function In-SimHub($action, $elevatedMode) {
    try { & $action; return }
    catch { Write-Host "($($_.Exception.Message))"; Write-Host "Le dossier de SimHub demande les droits administrateur : accepte la fenêtre de Windows." }
    if ($quiet) { return }
    try { Start-Process $env:EM_SELF -ArgumentList $elevatedMode -Verb RunAs -Wait -WindowStyle Hidden } catch { Write-Host "(droits administrateur refusés)" }
}
function Installed-Ok { $j = Read-Journal; $j.schema -eq 2 -and (Sha $target) -eq $j.expected }
function Dll-Back { $j = Read-Journal; if ($j.previous) { (Sha $target) -eq $j.previousSha } else { -not (Test-Path -LiteralPath $target) } }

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

if (Get-Process SimHubWPF -ErrorAction SilentlyContinue) { Done 'SimHub est encore ouvert. Aucune modification effectuée.'; return }

function Undo-Install {
    $j = Read-Journal
    if ($j.schema -ne 2) { return $false }
    if (-not (Dll-Back)) { In-SimHub { Restore-Dll } 'restaurer' }
    if (-not (Dll-Back)) { Write-Host "Version précédente non restaurée : $($j.previous)"; return $false }
    Cut 'pendant-retour'
    try { Drop-Journal } catch { Write-Host $_.Exception.Message; return $false }
    return $true
}
if (Test-Path -LiteralPath $journal) {
    try { $j = Read-Journal } catch { Done "Journal illisible ($journal). Rien n'a été modifié."; return }
    if ($j.schema -ne 2) { Done "Journal d'une ancienne installation : termine sa procédure de récupération avec son installeur avant de reprendre. Rien n'a été modifié."; return }
    if (Installed-Ok) {
        Write-Host 'Installation précédente : terminée et vérifiée.'
        try { Drop-Journal } catch { Done "Journal impossible à retirer : $($_.Exception.Message)"; return }
    } else {
        Write-Host 'Installation précédente interrompue : remise de la version d''avant.'
        if (-not (Undo-Install)) { Done 'Retour non vérifié. Ne relance pas SimHub ; conserve les sauvegardes.'; return }
        Write-Host 'Version d''avant remise et vérifiée.'
    }
}
# Sauvegarde de la DLL précédente avant toute écriture dans SimHub.
$previous = $null; $previousSha = $null
try {
    if (Test-Path -LiteralPath $target) {
        $saved = Join-Path $state ([Guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Force $saved -ErrorAction Stop | Out-Null
        $previous = Join-Path $saved 'EnduranceManager.SimHub.dll'
        Copy-Item -LiteralPath $target $previous -ErrorAction Stop
        $previousSha = Sha $target
        if ((Sha $previous) -ne $previousSha) { throw 'copie de la version actuelle non conforme' }
    }
    Write-Journal ([ordered]@{ schema = 2; at = (Get-Date -Format o); expected = $expected; previous = $previous; previousSha = $previousSha })
} catch {
    $left = $false
    foreach ($file in @($journal, "$journal.tmp")) {
        try { if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file -Force -Recurse -ErrorAction Stop } } catch { $left = $true }
    }
    if ($left) { Done "Préparation impossible et journal partiel impossible à retirer ($journal). Rien n'a été modifié."; return }
    Done "Préparation de l'installation impossible ($($_.Exception.Message)) : rien n'a été modifié."
    return
}
Cut 'avant-copie'
In-SimHub { Copy-Plugin } 'copie'
Cut 'apres-copie'
if (-not (Installed-Ok)) {
    if (-not (Undo-Install)) { Done "Installation échouée, retour non vérifié. Ne relance pas SimHub ; conserve les sauvegardes."; return }
    Done "L'installation n'a pas pu se faire. Ta version d'avant est remise et vérifiée."
    return
}
try { Drop-Journal } catch { Done "DLL vérifiée mais journal impossible à retirer. Relance l'installeur avant SimHub."; return }

Write-Host 'Plugin installé et vérifié, SimHub redémarre.'
Start-Process (Join-Path $simhub 'SimHubWPF.exe') -WorkingDirectory $simhub
# The site's « Espace pilote » page opens, to link the plugin to the team (optional: the plugin works without the site).
if ($site -match '^https://') { Start-Process "$site/simhub.html#installer" }
Done "C'est fait. Dans SimHub, accepte le plugin « Endurance Manager » s'il te le demande. Pour le relier à ton équipe (facultatif) : sur le site, Espace pilote → « Crée ton code », puis ouvre Endurance Manager dans SimHub : il trouve le code tout seul."
