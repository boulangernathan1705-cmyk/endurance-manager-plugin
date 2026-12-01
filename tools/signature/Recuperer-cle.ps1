<#
  Remet la clé privée de signature dans le presse-papiers depuis la copie de secours chiffrée (même compte Windows),
  par exemple pour la recoller dans GitHub. Usage : .\Recuperer-cle.ps1 (prend la plus récente).
#>
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Security
$folder = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Endurance Manager\Signature'
$file = Get-ChildItem $folder -Filter '*.cle-privee.dpapi' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $file) { throw "Aucune copie de secours dans $folder." }
$secret = [Text.Encoding]::UTF8.GetString([System.Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($file.FullName), $null, 'CurrentUser'))
Set-Clipboard -Value $secret
$secret = $null
Read-Host "Clé $($file.BaseName) dans le presse-papiers. Entrée pour le vider"
Set-Clipboard -Value ' '
