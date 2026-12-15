$ErrorActionPreference='Stop'
$dir='artifacts/LinkShare'
$deploy="$dir/Deploy.ps1"
$hash=Get-Content "$dir/SHA256.txt"
if (Get-Service LinkShareAgent -ErrorAction SilentlyContinue) { throw 'Existing service' }
try {
    & $deploy -ManifestHash $hash
    $s=Get-Service LinkShareAgent
    if ($s.Status -ne 'Running' -or $s.StartType -ne 'Automatic') { throw 'Startup' }
    $pidBefore=(Get-CimInstance Win32_Service -Filter "Name='LinkShareAgent'").ProcessId
    & $deploy -ManifestHash $hash
    if ($pidBefore -ne (Get-CimInstance Win32_Service -Filter "Name='LinkShareAgent'").ProcessId) { throw 'Unexpected restart' }
    $s.ExecuteCommand(128)
    Start-Sleep -Seconds 4
    $logs=@(Get-WinEvent -FilterHashtable @{LogName='Application';ProviderName='LinkShareAgent';Id=800})
    if ($logs.Count -lt 2 -or !($logs[0].Properties[0].Value | ConvertFrom-Json).Version) { throw 'Missing report' }
    $s.Dispose()
    Copy-Item $dir artifacts/Update -Recurse
    Add-Content artifacts/Update/Manifest.txt '' -Encoding ASCII
    $next=(Get-FileHash artifacts/Update/Manifest.txt).Hash
    $rejected=$false
    try { & ./artifacts/Update/Deploy.ps1 -ManifestHash $hash } catch { $rejected=$true }
    if (!$rejected) { throw 'Bad manifest accepted' }
    & ./artifacts/Update/Deploy.ps1 -ManifestHash $next
    if ((Get-CimInstance Win32_Service -Filter "Name='LinkShareAgent'").PathName -notlike "*$next*") { throw 'Update' }
    & $deploy -ManifestHash $hash
} finally {
    & $deploy -Uninstall
}
if (Get-Service LinkShareAgent -ErrorAction SilentlyContinue) { throw 'Removal' }
