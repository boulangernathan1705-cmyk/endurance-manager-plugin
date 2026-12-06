# Lance la migration des noms (code C# du moteur de commandes : src/commands/Migration/Migrator.cs) hors de SimHub.
# Utilisé par l'installeur et par migrer.ps1. Le moteur et Newtonsoft.Json.dll (copié depuis SimHub) sont dans le même
# dossier : le chargement trouve la dépendance à côté. Arguments : status|apply|rollback simhub=<dossier> [deck=<dossier>]
# [backup-root=<dossier>] [backup=<dossier>] [version=x] [force]. Code de sortie : celui de Migrator.Cli.
param(
    [Parameter(Mandatory = $true)][string]$Engine,
    [Parameter(ValueFromRemainingArguments = $true)][string[]]$Rest
)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
try {
    $folder = Split-Path -Parent $Engine
    $json = Join-Path $folder 'Newtonsoft.Json.dll'
    if (Test-Path -LiteralPath $json) { [void][Reflection.Assembly]::LoadFrom($json) }
    $assembly = [Reflection.Assembly]::LoadFrom($Engine)
    $type = $assembly.GetType('EnduranceManager.Commands.Migration.Migrator', $true)
    $code = [int]$type.GetMethod('Cli').Invoke($null, @(, [string[]]$Rest))
} catch {
    Write-Host ('Migration impossible à lancer : ' + $_.Exception.GetBaseException().Message)
    $code = 2
}
exit $code
