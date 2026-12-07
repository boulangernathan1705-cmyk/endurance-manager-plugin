# Lance la migration des noms (code C# du moteur de commandes : src/commands/Migration/Migrator.cs) hors de SimHub.
# Utilisé par l'installeur et par migrer.ps1. Le moteur et Newtonsoft.Json.dll (copié depuis SimHub) sont dans le même
# dossier : le chargement trouve la dépendance à côté. Arguments : status|apply|rollback simhub=<dossier> [deck=<dossier>]
# [backup-root=<dossier>] [backup=<dossier>] [version=x] [force]. Code de sortie : celui de Migrator.Cli (0 fait,
# 1 bloquée sans modification, 2 annulée et restaurée vérifiée, 3 restauration incomplète, 4 état incertain).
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
    $method = $assembly.GetType('EnduranceManager.Commands.Migration.Migrator', $true).GetMethod('Cli')
} catch {
    # Nothing ran: the pilot's files are as they were (code 1, blocked).
    Write-Host ('Outil de migration impossible à charger, rien n''a été modifié : ' + $_.Exception.GetBaseException().Message)
    exit 1
}
try { $code = [int]$method.Invoke($null, @(, [string[]]$Rest)) }
catch {
    # Cli handles its own errors: an exception here means it stopped somewhere unknown (code 4, state uncertain).
    Write-Host ('État incertain, la migration s''est arrêtée : ' + $_.Exception.GetBaseException().Message)
    $code = 4
}
exit $code
