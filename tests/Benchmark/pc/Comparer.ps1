<#
  Compare deux résumés de Mesurer-SimHub.ps1 (même scénario, même PC) : .\Comparer.ps1 avant.json apres.json
  Refuse de comparer deux PC ou deux scénarios différents.
#>
param([Parameter(Mandatory = $true)][string]$Avant, [Parameter(Mandatory = $true)][string]$Apres)
$a = Get-Content $Avant -Raw -Encoding UTF8 | ConvertFrom-Json
$b = Get-Content $Apres -Raw -Encoding UTF8 | ConvertFrom-Json
if ($a.machine.processeur -ne $b.machine.processeur) { throw "PC différents ($($a.machine.processeur) / $($b.machine.processeur)) : pas comparable." }
if ($a.scenario -ne $b.scenario) { Write-Warning "Scénarios différents ($($a.scenario) / $($b.scenario))." }
"| Indicateur | Avant ($($a.plugin)) | Après ($($b.plugin)) | Évolution |"
"|---|---|---|---|"
foreach ($k in 'cpu_pct', 'prive_mo', 'working_set_mo', 'poignees', 'fils', 'webview_mo', 'webview_cpu_pct') {
  foreach ($s in 'moyenne', 'p95', 'p99', 'max') {
    $x = [double]$a.$k.$s; $y = [double]$b.$k.$s
    $d = if ($x -ne 0) { '{0:+0.0;-0.0} %' -f (($y - $x) / $x * 100) } else { 'n/a' }
    "| $k $s | $x | $y | $d |"
  }
}
"| croissance mémoire Mo/h | $($a.croissance_prive_mo_par_h) | $($b.croissance_prive_mo_par_h) | |"
