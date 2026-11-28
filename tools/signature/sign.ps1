<#
  Signe le manifeste des mises à jour (appelé par la CI sur main, .github/workflows/plugin.yml). Jamais en local.
  Entrées : variable UPDATE_SIGNING_KEY (secret GitHub, JSON {kid,d,x,y}), -Payload (JSON du manifeste), -Out.
  Vérifie aussi que la clé publique correspondante est bien dans src/UpdateTrust.cs, sinon s'arrête en l'affichant.
#>
param([Parameter(Mandatory = $true)][string]$Payload, [Parameter(Mandatory = $true)][string]$Out, [string]$Trust = 'src/UpdateTrust.cs')
$ErrorActionPreference = 'Stop'
$key = $env:UPDATE_SIGNING_KEY | ConvertFrom-Json
$p = [System.Security.Cryptography.ECParameters]::new()
$p.Curve = [System.Security.Cryptography.ECCurve+NamedCurves]::nistP256
$p.D = [Convert]::FromBase64String($key.d)
$q = [System.Security.Cryptography.ECPoint]::new(); $q.X = [Convert]::FromBase64String($key.x); $q.Y = [Convert]::FromBase64String($key.y); $p.Q = $q
$ecdsa = [System.Security.Cryptography.ECDsa]::Create($p)
$line = "[`"$($key.kid)`"] = (`"$($key.x)`", `"$($key.y)`"),"
if (-not ((Get-Content $Trust -Raw).Contains($line))) {
  "::error::La clé publique $($key.kid) n'est pas dans $Trust. À ajouter dans UpdateTrust.Production : $line"
  exit 1
}
$bytes = [Text.Encoding]::UTF8.GetBytes((Get-Content $Payload -Raw -Encoding UTF8).Trim())
$signature = $ecdsa.SignData($bytes, [System.Security.Cryptography.HashAlgorithmName]::SHA256)
if (-not $ecdsa.VerifyData($bytes, $signature, [System.Security.Cryptography.HashAlgorithmName]::SHA256)) { throw 'Signature non vérifiable.' }
[ordered]@{ payload = [Convert]::ToBase64String($bytes); signature = [Convert]::ToBase64String($signature); cle = $key.kid } | ConvertTo-Json -Compress | Set-Content $Out -Encoding UTF8
"Manifeste signé avec la clé $($key.kid)."
