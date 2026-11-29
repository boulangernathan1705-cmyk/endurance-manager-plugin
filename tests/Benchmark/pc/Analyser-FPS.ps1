<#
  FPS et temps d'image de LMU à partir d'une capture PresentMon (outil libre d'Intel, compatible AMD et Windows 11,
  https://github.com/GameTechDev/PresentMon). Rien n'est installé ni réglé par ce script : il lit un fichier CSV.

  1. Capturer (PowerShell en administrateur, LMU lancé, pendant le scénario) :
       PresentMon.exe --process_name "Le Mans Ultimate.exe" --output_file "$env:USERPROFILE\Documents\Endurance Manager\Benchmark\fps-B.csv" --timed 600 --terminate_after_timed
     (CapFrameX, qui utilise PresentMon, convient aussi : exporter le CSV de la capture.)
  2. Analyser :
       .\Analyser-FPS.ps1 "$env:USERPROFILE\Documents\Endurance Manager\Benchmark\fps-B.csv" -Chauffe 60

  Résultat : FPS moyens, 1 % low (FPS moyens des 1 % d'images les plus lentes), temps d'image moyen, P95, P99,
  saccades (images plus de 2,5 fois plus longues que la médiane, et plus de 50 ms) ; un fichier .json à côté du CSV.
#>
param(
  [Parameter(Mandatory = $true)][string]$Fichier,
  [double]$Chauffe = 0   # secondes ignorées au début de la capture
)
$ErrorActionPreference = 'Stop'
$rows = Import-Csv $Fichier
if (-not $rows) { throw 'Capture vide.' }
$names = $rows[0].PSObject.Properties.Name
# PresentMon 1.x et 2.x : la durée entre deux images s'appelle MsBetweenPresents (FrameTime dans certaines versions).
$column = @('MsBetweenPresents', 'FrameTime', 'msBetweenPresents') | Where-Object { $names -contains $_ } | Select-Object -First 1
if (-not $column) { throw "Colonne du temps d'image introuvable (MsBetweenPresents ou FrameTime). Colonnes : $($names -join ', ')" }
$clock = @('TimeInSeconds', 'CPUStartTime') | Where-Object { $names -contains $_ } | Select-Object -First 1
$culture = [Globalization.CultureInfo]::InvariantCulture
$frames = New-Object System.Collections.Generic.List[double]
$start = $null
foreach ($r in $rows) {
  $ms = 0.0
  if (-not [double]::TryParse($r.$column, [Globalization.NumberStyles]::Float, $culture, [ref]$ms) -or $ms -le 0) { continue }
  if ($clock -and $Chauffe -gt 0) {
    $t = 0.0; [void][double]::TryParse($r.$clock, [Globalization.NumberStyles]::Float, $culture, [ref]$t)
    if ($clock -eq 'CPUStartTime' -and $t -gt 1000) { $t = $t / 1000 }   # ms dans PresentMon 2.x
    if ($null -eq $start) { $start = $t }
    if ($t - $start -lt $Chauffe) { continue }
  }
  $frames.Add($ms)
}
if ($frames.Count -lt 100) { throw "Trop peu d'images ($($frames.Count))." }
$sorted = $frames.ToArray(); [Array]::Sort($sorted)
function Pct($q) { $sorted[[math]::Min($sorted.Length - 1, [math]::Ceiling($q * $sorted.Length) - 1)] }
$total = ($frames | Measure-Object -Sum).Sum
$median = Pct 0.5
$worst = $sorted[[math]::Floor($sorted.Length * 0.99)..($sorted.Length - 1)]
$stutters = @($frames | Where-Object { $_ -gt 2.5 * $median -and $_ -gt 50 }).Count
$result = [ordered]@{
  fichier = Split-Path $Fichier -Leaf; images = $frames.Count; duree_s = [math]::Round($total / 1000, 1); chauffe_ignoree_s = $Chauffe
  fps_moyens = [math]::Round($frames.Count / ($total / 1000), 1)
  fps_1pct_low = [math]::Round(1000 / (($worst | Measure-Object -Average).Average), 1)
  temps_image_moyen_ms = [math]::Round($total / $frames.Count, 2)
  temps_image_p50_ms = [math]::Round($median, 2); temps_image_p95_ms = [math]::Round((Pct 0.95), 2); temps_image_p99_ms = [math]::Round((Pct 0.99), 2)
  temps_image_max_ms = [math]::Round($sorted[-1], 2); saccades = $stutters
}
$result | ConvertTo-Json | Set-Content ([IO.Path]::ChangeExtension($Fichier, '.json')) -Encoding UTF8
[pscustomobject]$result | Format-List
