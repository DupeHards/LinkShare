param([switch]$Machine)
$ErrorActionPreference='Stop'
$store=if ($Machine) { 'Cert:\LocalMachine\My' } else { 'Cert:\CurrentUser\My' }
$sha=[Security.Cryptography.SHA256]::Create()
try {
    Get-ChildItem -Path $store | Where-Object { $_.HasPrivateKey } | ForEach-Object {
        [pscustomobject]@{
            'Sujet / Subject'=$_.Subject
            'Expiration / Expiry'=$_.NotAfter
            'Usage / Purpose'=($_.EnhancedKeyUsageList.ObjectId -join ', ')
            'SHA256'=[BitConverter]::ToString($sha.ComputeHash($_.RawData)).Replace('-','')
        }
    } | Format-List
} finally { $sha.Dispose() }
