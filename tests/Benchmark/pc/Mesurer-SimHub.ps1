<#
  Mesure du plugin sur le vrai PC (SimHub, LMU, matériel) : scénarios B00 à B30 de docs/benchmark-0.3.0.md.
  Ne fait que lire les compteurs de Windows : aucun réglage n'est touché, rien n'est envoyé sur Internet.

  Fonctionne avec ou sans Endurance Manager (scénario F : SimHub sans le plugin ; le résumé dit alors « plugin absent »).
  Scénarios du benchmark comparatif (docs/tests-manuels-0.3.0.md) : A à E (place de l'interface), F à I (coût du plugin).
  Avec les FPS : lancer PresentMon en même temps, puis .\Analyser-FPS.ps1 (même dossier).

  Utilisation (PowerShell, SimHub lancé) :
    .\Mesurer-SimHub.ps1 -Scenario B04 -Minutes 10
    .\Mesurer-SimHub.ps1 -Scenario B20 -Minutes 360 -Chauffe 5     (session longue : 6 h)
  Les fichiers vont dans Documents\Endurance Manager\Benchmark :
    <date> B04.csv      une ligne par seconde (CPU, mémoire, poignées, fils, WebView2, disque du plugin)
    <date> B04.json     le résumé (moyenne, P50, P95, P99, max) et l'environnement
  Comparer deux mesures :  .\Comparer.ps1 avant.json apres.json

  CPU % = temps processeur de SimHub (tous ses fils) pendant la seconde / (1 s × nombre de cœurs logiques) × 100,
  c'est-à-dire la part de toute la machine, comme le Gestionnaire des tâches. « Coût du plugin » = scénario moins B00
  (SimHub sans le plugin), mesuré dans les mêmes conditions.
#>
param(
  [Parameter(Mandatory = $true)][string]$Scenario,
  [double]$Minutes = 10,
  [double]$Chauffe = 2,
  [string]$Note = ''
)
$ErrorActionPreference = 'Stop'
$out = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Endurance Manager\Benchmark'
New-Item -ItemType Directory -Force $out | Out-Null
$stamp = Get-Date -Format 'yyyy-MM-dd HH-mm'
$csv = Join-Path $out "$stamp $Scenario.csv"
$json = Join-Path $out "$stamp $Scenario.json"
$cores = [Environment]::ProcessorCount
$pluginData = Join-Path $env:LOCALAPPDATA 'EnduranceManager'
$docs = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Endurance Manager'

function Get-SimHub { Get-Process -Name SimHubWPF -ErrorAction SilentlyContinue | Select-Object -First 1 }
function Get-Size($path) { if (Test-Path $path) { (Get-ChildItem $path -Recurse -File -ErrorAction SilentlyContinue | Measure-Object Length -Sum).Sum } else { 0 } }
# WebView2 processes started by SimHub (the plugin's screen): their memory counts for the plugin's screen.
function Get-WebView($simhubId) {
  $children = Get-CimInstance Win32_Process -Filter "Name='msedgewebview2.exe'" -ErrorAction SilentlyContinue
  $mine = @(); $parents = @($simhubId)
  for ($i = 0; $i -lt 4; $i++) {
    $next = @($children | Where-Object { $parents -contains $_.ParentProcessId -and $mine.ProcessId -notcontains $_.ProcessId })
    if (-not $next) { break }
    $mine += $next; $parents = @($next.ProcessId)
  }
  $mine
}

$simhub = Get-SimHub
if (-not $simhub) { throw 'SimHub n''est pas lancé.' }
Write-Host "SimHub trouvé (PID $($simhub.Id)). Chauffe $Chauffe min, puis mesure $Minutes min. Ne touche à rien d'autre."
Start-Sleep -Seconds ([int]($Chauffe * 60))

$rows = New-Object System.Collections.Generic.List[object]
$last = $simhub.TotalProcessorTime; $lastAt = Get-Date
$deadline = (Get-Date).AddMinutes($Minutes)
"temps,cpu_pct,working_set_mo,prive_mo,poignees,fils,webview_mo,webview_cpu_pct,donnees_plugin_mo" | Set-Content $csv -Encoding UTF8
$webLast = @{}
while ((Get-Date) -lt $deadline) {
  Start-Sleep -Seconds 1
  $simhub = Get-SimHub
  if (-not $simhub) { Write-Warning 'SimHub s''est fermé : mesure arrêtée.'; break }
  $now = Get-Date; $cpu = $simhub.TotalProcessorTime
  $pct = ($cpu - $last).TotalMilliseconds / (($now - $lastAt).TotalMilliseconds * $cores) * 100
  $last = $cpu; $lastAt = $now
  $web = Get-WebView $simhub.Id
  $webMb = 0; $webPct = 0
  foreach ($w in $web) {
    $p = Get-Process -Id $w.ProcessId -ErrorAction SilentlyContinue
    if (-not $p) { continue }
    $webMb += $p.PrivateMemorySize64 / 1MB
    if ($webLast.ContainsKey($p.Id)) { $webPct += ($p.TotalProcessorTime - $webLast[$p.Id]).TotalMilliseconds / (1000 * $cores) * 100 }
    $webLast[$p.Id] = $p.TotalProcessorTime
  }
  # The plugin's files: sizes every minute only (reading the disk each second would cost more than it measures).
  if ($rows.Count % 60 -eq 0) { $dataMb = ((Get-Size $pluginData) + (Get-Size $docs)) / 1MB }
  $row = [pscustomobject]@{
    temps = $now.ToString('HH:mm:ss'); cpu_pct = [math]::Round($pct, 3)
    working_set_mo = [math]::Round($simhub.WorkingSet64 / 1MB, 1); prive_mo = [math]::Round($simhub.PrivateMemorySize64 / 1MB, 1)
    poignees = $simhub.HandleCount; fils = $simhub.Threads.Count
    webview_mo = [math]::Round($webMb, 1); webview_cpu_pct = [math]::Round($webPct, 3); donnees_plugin_mo = [math]::Round($dataMb, 2)
  }
  $rows.Add($row)
  "$($row.temps),$($row.cpu_pct),$($row.working_set_mo),$($row.prive_mo),$($row.poignees),$($row.fils),$($row.webview_mo),$($row.webview_cpu_pct),$($row.donnees_plugin_mo)" | Add-Content $csv -Encoding UTF8
}

function Stats($values) {
  $s = @($values | Sort-Object)
  if ($s.Count -eq 0) { return $null }
  $p = { param($q) $s[[math]::Min($s.Count - 1, [math]::Ceiling($q * $s.Count) - 1)] }
  [ordered]@{ moyenne = [math]::Round(($s | Measure-Object -Average).Average, 3); p50 = & $p 0.5; p95 = & $p 0.95; p99 = & $p 0.99; max = $s[-1]; premier = $values[0]; dernier = $values[-1] }
}
$pluginDll = Join-Path (Split-Path $simhub.Path) 'EnduranceManager.SimHub.dll'
$summary = [ordered]@{
  scenario = $Scenario; note = $Note; famille = 'PC réel (SimHub)'; date = (Get-Date).ToString('u'); minutes = $Minutes; chauffe_min = $Chauffe
  machine = [ordered]@{ processeur = (Get-CimInstance Win32_Processor | Select-Object -First 1).Name; coeurs = $cores; memoire_go = [math]::Round((Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory / 1GB); windows = (Get-CimInstance Win32_OperatingSystem).Caption }
  simhub = $simhub.MainModule.FileVersionInfo.ProductVersion
  plugin = if (Test-Path $pluginDll) { (Get-Item $pluginDll).VersionInfo.ProductVersion } else { 'absent' }
  echantillons = $rows.Count
  cpu_pct = Stats ($rows | ForEach-Object cpu_pct); working_set_mo = Stats ($rows | ForEach-Object working_set_mo); prive_mo = Stats ($rows | ForEach-Object prive_mo)
  poignees = Stats ($rows | ForEach-Object poignees); fils = Stats ($rows | ForEach-Object fils)
  webview_mo = Stats ($rows | ForEach-Object webview_mo); webview_cpu_pct = Stats ($rows | ForEach-Object webview_cpu_pct)
  donnees_plugin_mo = Stats ($rows | ForEach-Object donnees_plugin_mo)
  # Growth over the run: memory at the end minus the start, per hour (a leak shows as a steady growth).
  croissance_prive_mo_par_h = if ($rows.Count -gt 120) { [math]::Round(($rows[-1].prive_mo - $rows[59].prive_mo) / (($rows.Count - 60) / 3600), 2) } else { $null }
}
$summary | ConvertTo-Json -Depth 5 | Set-Content $json -Encoding UTF8
Write-Host "Fini : $json"
Write-Host ("CPU moyen {0} %  P95 {1} %  P99 {2} %  ·  mémoire privée moyenne {3} Mo, max {4} Mo" -f $summary.cpu_pct.moyenne, $summary.cpu_pct.p95, $summary.cpu_pct.p99, $summary.prive_mo.moyenne, $summary.prive_mo.max)
