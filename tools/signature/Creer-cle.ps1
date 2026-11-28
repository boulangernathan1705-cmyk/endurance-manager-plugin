<#
  Crée la clé de signature des mises à jour du plugin (à faire UNE fois, par Nathan, sur son PC). docs/publier.md.
  - La clé privée part dans le presse-papiers, à coller dans GitHub : dépôt endurance-manager-plugin › Settings ›
    Secrets and variables › Actions › New repository secret, nom UPDATE_SIGNING_KEY. Elle n'est écrite nulle part en
    clair et ne doit jamais aller dans le dépôt ni dans un message.
  - Une copie de secours chiffrée pour ton compte Windows (DPAPI) est gardée dans Documents\Endurance Manager\Signature.
  - La clé publique (sans danger) est écrite dans cle-publique.txt à côté : la donner à l'IA, qui l'ajoute au plugin
    (src/UpdateTrust.cs). Tant qu'elle n'y est pas, la CI refuse de signer.
  Fonctionne avec le PowerShell de Windows (5.1) : aucun outil à installer.
#>
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Security
$id = 'em-' + (Get-Date -Format 'yyyy-MM')
$params = New-Object System.Security.Cryptography.CngKeyCreationParameters
$params.ExportPolicy = [System.Security.Cryptography.CngExportPolicies]::AllowPlaintextExport
$cng = [System.Security.Cryptography.CngKey]::Create([System.Security.Cryptography.CngAlgorithm]::ECDsaP256, $null, $params)
$ecdsa = New-Object System.Security.Cryptography.ECDsaCng($cng)
$p = $ecdsa.ExportParameters($true)
$secret = (@{ kid = $id; d = [Convert]::ToBase64String($p.D); x = [Convert]::ToBase64String($p.Q.X); y = [Convert]::ToBase64String($p.Q.Y) } | ConvertTo-Json -Compress)
$public = "[`"$id`"] = (`"$([Convert]::ToBase64String($p.Q.X))`", `"$([Convert]::ToBase64String($p.Q.Y))`"),"

$folder = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Endurance Manager\Signature'
New-Item -ItemType Directory -Force $folder | Out-Null
$protected = [System.Security.Cryptography.ProtectedData]::Protect([Text.Encoding]::UTF8.GetBytes($secret), $null, 'CurrentUser')
[IO.File]::WriteAllBytes((Join-Path $folder "$id.cle-privee.dpapi"), $protected)
Set-Content -Path (Join-Path $folder 'cle-publique.txt') -Value $public -Encoding UTF8
Set-Clipboard -Value $secret
$secret = $null
Write-Host "Clé $id créée."
Write-Host "1. La clé privée est dans le presse-papiers : colle-la dans le secret GitHub UPDATE_SIGNING_KEY."
Write-Host "2. Donne à l'IA le fichier $folder\cle-publique.txt (clé publique, sans danger)."
Write-Host "Secours chiffré pour ton compte Windows : $folder\$id.cle-privee.dpapi"
Read-Host "Appuie sur Entrée une fois le secret enregistré dans GitHub (le presse-papiers sera vidé)"
Set-Clipboard -Value ' '
Write-Host "Presse-papiers vidé. Pense à effacer l'historique du presse-papiers (Win+V) s'il est activé."
