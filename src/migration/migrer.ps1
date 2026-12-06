# « Migrer vers EM » (bouton de l'écran du plugin, CommandEngine.Migrate) : attend que le pilote quitte SimHub (et Stream
# Deck si une de ses pages change), migre avec le code du moteur (lancer.ps1), puis relance ce qui était ouvert. Rien
# n'est modifié tant que SimHub tourne. -Rollback : remet les fichiers d'avant la dernière migration.
# -Auto (lancé par le plugin quand le pilote ferme SimHub, choix de Nathan du 06/12/2026) : fenêtre réduite, SimHub n'est
# pas relancé, rien n'est demandé au pilote ; si SimHub revient (redémarrage d'une mise à jour) ou si Stream Deck ne se
# ferme pas, rien n'est fait et l'essai a lieu à la prochaine fermeture. Un échec arrête les essais automatiques
# (auto-arret.txt) jusqu'au bouton « Migrer vers EM ».
param(
    [Parameter(Mandatory = $true)][string]$SimHub,
    [Parameter(Mandatory = $true)][string]$Engine,
    [string]$Version = '',
    [int]$SimHubPid = 0,
    [switch]$Rollback,
    [switch]$Auto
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
# Automatic try that cannot run now: nothing changed, next close of SimHub tries again.
function Later($why) { if ($Auto) { Write-Host $why; Start-Sleep -Seconds 3; exit } }
$autoStop = Join-Path $env:LOCALAPPDATA 'EnduranceManager\migration\auto-arret.txt'

Write-Host ($(if ($Rollback) { 'Retour aux anciens noms des commandes.' } else { 'Migration des commandes vers les noms Endurance Manager.' }))
if (-not $Auto) { Write-Host 'Quitte SimHub (icône près de l''horloge › Quitter) : la suite démarre dès qu''il est fermé.' }
$deadline = (Get-Date).AddMinutes($(if ($Auto) { 2 } else { 15 }))
while (Get-Process SimHubWPF -ErrorAction SilentlyContinue) {
    if ((Get-Date) -gt $deadline) { Later 'SimHub est resté ouvert : migration à la prochaine fermeture.'; Finish 'SimHub est resté ouvert : rien n''a été modifié. Relance la migration depuis le plugin.' }
    Start-Sleep -Seconds 1
}
Start-Sleep -Seconds $(if ($Auto) { 8 } else { 2 })
if ($Auto -and (Get-Process SimHubWPF -ErrorAction SilentlyContinue)) { Later 'SimHub a redémarré : migration à la prochaine fermeture.' }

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
    Start-Sleep -Seconds $(if ($Auto) { 10 } else { 3 })
    if ($Auto -and (Get-Process StreamDeck -ErrorAction SilentlyContinue)) { Later 'Stream Deck ne se ferme pas : migration à la prochaine fermeture de SimHub.' }
    while (Get-Process StreamDeck -ErrorAction SilentlyContinue) { Read-Host 'Quitte Stream Deck (icône près de l''horloge › Quitter), puis appuie sur Entrée' | Out-Null }
}

$code = if ($Rollback) { Cli (@('rollback') + $common) } else { Cli (@('apply') + $common) }
if (-not $Auto) { Start-Process (Join-Path $SimHub 'SimHubWPF.exe') -WorkingDirectory $SimHub }
if ($deckPath -and -not (Get-Process StreamDeck -ErrorAction SilentlyContinue)) { Start-Process -FilePath $deckPath -ErrorAction SilentlyContinue }
if ($Auto) {
    if ($code -eq 0) { Write-Host 'Migration vers les noms Endurance Manager faite et vérifiée.'; Start-Sleep -Seconds 5; exit }
    try { Set-Content -LiteralPath $autoStop -Value "$(Get-Date -Format o) code $code" -Encoding UTF8 } catch { }
}
switch ($code) {
    0 { Finish ($(if ($Rollback) { 'Anciens fichiers remis. SimHub redémarre.' } else { 'Migration faite et vérifiée. SimHub redémarre avec les noms Endurance Manager.' })) }
    1 { Finish 'Migration bloquée, rien n''a été modifié (voir ci-dessus). Envoie cette fenêtre en capture au support.' }
    3 { Finish 'Restauration incomplète : ne touche pas à tes boutons et envoie cette fenêtre en capture au support.' }
    default { Finish 'Migration annulée, tes fichiers d''origine ont été remis. Envoie cette fenêtre en capture au support.' }
}
