<#
  Benchmark d'Endurance Manager en un seul endroit : on choisit le scénario, le script fait le reste.
  Lancé par « Lancer le benchmark.cmd » (double-clic). Il fait exactement les mêmes mesures que la procédure à la main
  (docs/tests-manuels-0.3.0.md) : 2 min de chauffe, puis en même temps la Mesure avancée du plugin, Mesurer-SimHub.ps1
  et PresentMon, pendant la durée du scénario, puis Analyser-FPS.ps1. Il ne change aucun réglage de Windows, de SimHub,
  de LMU ni du plugin : il clique à ta place sur Lancer / Arrêter / Exporter de la Mesure avancée.
#>
param([string]$Seul = '')   # tests : un scénario sans menu
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$out = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Endurance Manager\Benchmark'

# PresentMon lit les images du jeu par Windows (ETW) : il faut les droits administrateur. On les demande une fois.
$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $admin) {
  Start-Process powershell -Verb RunAs -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$($MyInvocation.MyCommand.Path)`"")
  return
}

$scenarios = [ordered]@{
  A = @{ min = 5;   jeu = $false; texte = 'LMU FERMÉ. Écran Endurance Manager ouvert et visible dans SimHub.' }
  B = @{ min = 10;  jeu = $true;  texte = 'En piste. Écran Endurance Manager visible sur ton écran secondaire.' }
  C = @{ min = 10;  jeu = $true;  texte = 'En piste. SimHub ouvert sur une AUTRE page qu''Endurance Manager.' }
  D = @{ min = 10;  jeu = $true;  texte = 'En piste. Fenêtre de SimHub RÉDUITE (barre des tâches).' }
  E = @{ min = 10;  jeu = $true;  texte = 'En piste. Écran Endurance Manager sur l''écran principal (si possible, pour info).' }
  F = @{ min = 15;  jeu = $true;  texte = 'SANS le plugin : SimHub fermé, renomme EnduranceManager.SimHub.dll en EnduranceManager.SimHub.dll.off dans le dossier de SimHub, relance SimHub, puis en piste. (Remets le nom après.)' }
  G = @{ min = 15;  jeu = $true;  texte = 'En piste. Plugin installé, TOUS les modules coupés.' }
  H = @{ min = 30;  jeu = $true;  texte = 'En piste. Utilisation normale du plugin.' }
  I = @{ min = 120; jeu = $true;  texte = 'En piste. Tous les modules utiles allumés, comme en endurance (2 h).' }
}
$done = @{}

# The plugin's screen server, on this PC only (the same requests as the Mesure avancée buttons).
function Find-Plugin {
  foreach ($port in 8686..8690) {
    try { Invoke-RestMethod "http://127.0.0.1:$port/etat?bb=0" -Headers @{ 'x-em' = '1' } -TimeoutSec 3 | Out-Null; return $port } catch { }
  }
  $null
}
function Send-Plugin($port, $body) {
  Invoke-RestMethod "http://127.0.0.1:$port/action" -Method Post -Headers @{ 'x-em' = '1' } -ContentType 'application/json; charset=utf-8' `
    -Body ([Text.Encoding]::UTF8.GetBytes(($body | ConvertTo-Json -Compress))) -TimeoutSec 30
}

function Get-PresentMon {
  $exe = Get-ChildItem $here -Filter 'PresentMon*.exe' -ErrorAction SilentlyContinue | Select-Object -First 1
  if ($exe) { return $exe.FullName }
  Write-Host ''
  Write-Host 'PresentMon (outil gratuit d''Intel, mesure les FPS) n''est pas dans ce dossier.' -ForegroundColor Yellow
  if ((Read-Host 'Le télécharger maintenant depuis GitHub ? (O/N)') -notmatch '^[oOyY]') { return $null }
  try {
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $release = Invoke-RestMethod 'https://api.github.com/repos/GameTechDev/PresentMon/releases/latest' -Headers @{ 'User-Agent' = 'benchmark' }
    $asset = $release.assets | Where-Object { $_.name -match '^PresentMon-[\d\.]+-x64\.exe$' } | Select-Object -First 1
    if (-not $asset) { throw 'fichier introuvable dans la dernière version' }
    $target = Join-Path $here $asset.name
    Invoke-WebRequest $asset.browser_download_url -OutFile $target -UseBasicParsing
    Write-Host "PresentMon téléchargé : $($asset.name)" -ForegroundColor Green
    return $target
  } catch {
    Write-Host "Téléchargement impossible ($($_.Exception.Message)). Télécharge « PresentMon-…-x64.exe » sur https://github.com/GameTechDev/PresentMon/releases et mets-le dans ce dossier. Les FPS ne seront pas mesurés cette fois." -ForegroundColor Yellow
    return $null
  }
}

function Wait-Minutes($minutes, $what) {
  $end = (Get-Date).AddMinutes($minutes)
  while ((Get-Date) -lt $end) {
    $left = $end - (Get-Date)
    Write-Host ("`r  $what : {0:00}:{1:00} restantes   " -f [math]::Floor($left.TotalMinutes), $left.Seconds) -NoNewline
    Start-Sleep -Seconds 1
  }
  Write-Host ''
}

function Run($letter) {
  $s = $scenarios[$letter]
  $seconds = $s.min * 60
  Write-Host ''
  Write-Host "=== Scénario $letter · $($s.min) min ===" -ForegroundColor Cyan
  Write-Host $s.texte
  Write-Host 'Ne change rien d''autre que ça (mêmes modules, overlays, dashs, voiture, circuit, réglages graphiques).'
  Read-Host 'Quand tu es prêt, appuie sur Entrée (puis ne touche plus à SimHub)' | Out-Null

  $port = Find-Plugin
  if ($letter -eq 'F' -and $port) { Write-Host 'Le plugin répond encore : en F, il doit être retiré (DLL renommée en .dll.off, SimHub relancé).' -ForegroundColor Red; return }
  if ($letter -ne 'F' -and -not $port) { Write-Host 'Le plugin ne répond pas : SimHub est-il lancé avec Endurance Manager ?' -ForegroundColor Red; return }
  if (-not (Get-Process -Name SimHubWPF -ErrorAction SilentlyContinue)) { Write-Host 'SimHub n''est pas lancé.' -ForegroundColor Red; return }
  $presentMon = if ($s.jeu) { Get-PresentMon } else { $null }

  # Same warm-up as the manual procedure: 2 min before any tool starts.
  Wait-Minutes 2 'Chauffe (roule normalement)'

  New-Item -ItemType Directory -Force $out | Out-Null
  $fps = Join-Path $out ("fps-$letter-" + (Get-Date -Format 'yyyy-MM-dd_HH-mm') + '.csv')
  if ($port) { Send-Plugin $port @{ do = 'perf'; on = $true; scenario = $letter } | Out-Null }
  $simhub = Start-Process powershell -WindowStyle Minimized -PassThru -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$(Join-Path $here 'Mesurer-SimHub.ps1')`"", '-Scenario', $letter, '-Minutes', $s.min, '-Chauffe', 0)
  $pm = $null
  if ($presentMon) {
    $pm = Start-Process $presentMon -WindowStyle Minimized -PassThru -ArgumentList @('--process_name', '"Le Mans Ultimate.exe"', '--output_file', "`"$fps`"", '--timed', $seconds, '--terminate_after_timed')
  }
  Write-Host ('Mesure lancée : ' + $(if ($port) { 'Mesure avancée du plugin, ' } else { '' }) + 'SimHub entier' + $(if ($pm) { ', FPS' } else { '' })) -ForegroundColor Green
  Wait-Minutes $s.min "Mesure $letter"

  if ($port) {
    Send-Plugin $port @{ do = 'perf'; on = $false } | Out-Null
    $r = Send-Plugin $port @{ do = 'perfExport' }
    Write-Host "Plugin : $($r.message)"
  }
  foreach ($p in @($simhub, $pm)) { if ($p) { $p.WaitForExit(120000) | Out-Null } }
  if ($pm -and (Test-Path $fps)) {
    try { & (Join-Path $here 'Analyser-FPS.ps1') $fps -Chauffe 0 } catch { Write-Host "FPS : $($_.Exception.Message)" -ForegroundColor Yellow }
  } elseif ($s.jeu) { Write-Host 'Pas de FPS pour ce scénario.' -ForegroundColor Yellow }
  $done[$letter] = $true
  Write-Host "Scénario $letter terminé." -ForegroundColor Green
}

function Pack {
  if (-not (Test-Path $out)) { Write-Host 'Aucune mesure pour l''instant.'; return }
  $zip = Join-Path ([Environment]::GetFolderPath('Desktop')) ('benchmark-endurance-manager-' + (Get-Date -Format 'yyyy-MM-dd_HH-mm') + '.zip')
  Compress-Archive -Path (Join-Path $out '*') -DestinationPath $zip -Force
  Write-Host "Fichier à m'envoyer : $zip" -ForegroundColor Green
  Start-Process explorer.exe "/select,`"$zip`""
}

if ($Seul) { Run $Seul.ToUpper(); return }
while ($true) {
  Write-Host ''
  Write-Host 'Endurance Manager · benchmark' -ForegroundColor Cyan
  foreach ($k in $scenarios.Keys) {
    $mark = if ($done[$k]) { '[fait]' } else { '      ' }
    $short = ($scenarios[$k].texte -split '\. ')[0..1] -join '. '
    Write-Host ("  {0} {1} {2,3} min  {3}" -f $k, $mark, $scenarios[$k].min, $short)
  }
  Write-Host '  Z        Préparer le fichier à envoyer (sur le Bureau)'
  Write-Host '  Q        Quitter'
  Write-Host 'Si tu manques de temps : B, C, D, F et H d''abord.'
  $choice = (Read-Host 'Ton choix').Trim().ToUpper()
  if ($choice -eq 'Q') { break }
  elseif ($choice -eq 'Z') { Pack }
  elseif ($scenarios.Contains($choice)) { try { Run $choice } catch { Write-Host "Erreur : $($_.Exception.Message)" -ForegroundColor Red } }
}
