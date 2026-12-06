# « Migrer vers EM » (bouton de l'écran du plugin, CommandEngine.Migrate) : attend que le pilote quitte SimHub (et Stream
# Deck si une de ses pages change), migre avec le code du moteur (lancer.ps1), puis relance ce qui était ouvert. Rien
# n'est modifié tant que SimHub tourne. -Rollback : remet les fichiers d'avant la dernière migration.
param(
    [Parameter(Mandatory = $true)][string]$SimHub,
    [Parameter(Mandatory = $true)][string]$Engine,
    [string]$Version = '',
    [int]$SimHubPid = 0,
    [switch]$Rollback
)
[Console]::OutputEncoding = [Text.Encoding]::UTF8
try { $Host.UI.RawUI.WindowTitle = 'Endurance Manager · migration des commandes' } catch { }
$tool = Join-Path $env:LOCALAPPDATA 'EnduranceManager\migration\outil'
$deckData = Join-Path $env:APPDATA 'Elgato\StreamDeck'
New-Item -ItemType Directory -Force $tool | Out-Null
Copy-Item -LiteralPath $Engine (Join-Path $tool 'EnduranceManager.Commands.dll') -Force
Copy-Item -LiteralPath (Join-Path $SimHub 'Newtonsoft.Json.dll') $tool -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'lancer.ps1') $tool -Force
$engineCopy = Join-Path $tool 'EnduranceManager.Commands.dll'

function Cli([string[]]$arguments) {
    $script:lines = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $tool 'lancer.ps1') -Engine $engineCopy @arguments
    $code = $LASTEXITCODE
    $script:lines | ForEach-Object { Write-Host $_ }
    return $code
}
function Finish($text) { Write-Host ''; Write-Host $text; Read-Host 'Appuie sur Entrée pour fermer' | Out-Null; exit }

Write-Host ($(if ($Rollback) { 'Retour aux anciens noms des commandes.' } else { 'Migration des commandes vers les noms Endurance Manager.' }))
Write-Host 'Quitte SimHub (icône près de l''horloge › Quitter) : la suite démarre dès qu''il est fermé.'
$deadline = (Get-Date).AddMinutes(15)
while (Get-Process SimHubWPF -ErrorAction SilentlyContinue) {
    if ((Get-Date) -gt $deadline) { Finish 'SimHub est resté ouvert : rien n''a été modifié. Relance la migration depuis le plugin.' }
    Start-Sleep -Seconds 1
}
Start-Sleep -Seconds 2

$common = @("simhub=$SimHub", "deck=$deckData", "version=$Version")
$deck = Get-Process StreamDeck -ErrorAction SilentlyContinue | Select-Object -First 1
$deckPath = $null
if ($deck) { try { $deckPath = $deck.Path } catch { } }
$needsDeck = $true
if (-not $Rollback) {
    $null = Cli (@('status') + $common)
    $needsDeck = [bool]($script:lines | Where-Object { $_ -match 'DECK=1' })
}
if ($needsDeck -and (Get-Process StreamDeck -ErrorAction SilentlyContinue)) {
    Write-Host 'Stream Deck doit être fermé (ses pages changent) : fermeture...'
    Get-Process StreamDeck -ErrorAction SilentlyContinue | ForEach-Object { try { $null = $_.CloseMainWindow() } catch { } }
    Start-Sleep -Seconds 3
    while (Get-Process StreamDeck -ErrorAction SilentlyContinue) { Read-Host 'Quitte Stream Deck (icône près de l''horloge › Quitter), puis appuie sur Entrée' | Out-Null }
}

$code = if ($Rollback) { Cli (@('rollback') + $common) } else { Cli (@('apply') + $common) }
Start-Process (Join-Path $SimHub 'SimHubWPF.exe') -WorkingDirectory $SimHub
if ($deckPath -and -not (Get-Process StreamDeck -ErrorAction SilentlyContinue)) { Start-Process -FilePath $deckPath -ErrorAction SilentlyContinue }
switch ($code) {
    0 { Finish ($(if ($Rollback) { 'Anciens fichiers remis. SimHub redémarre.' } else { 'Migration faite et vérifiée. SimHub redémarre avec les noms Endurance Manager.' })) }
    1 { Finish 'Migration bloquée, rien n''a été modifié (voir ci-dessus). Envoie cette fenêtre en capture au support.' }
    3 { Finish 'Restauration incomplète : ne touche pas à tes boutons et envoie cette fenêtre en capture au support.' }
    default { Finish 'Migration annulée, tes fichiers d''origine ont été remis. Envoie cette fenêtre en capture au support.' }
}
