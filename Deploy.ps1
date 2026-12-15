# Windows PowerShell 5.1 x64. Run from a trusted, administrator-managed directory.
[CmdletBinding(DefaultParameterSetName='Install')]
param(
    [Parameter(Mandatory,ParameterSetName='Install')]
    [ValidatePattern('^[0-9a-fA-F]{64}$')][string]$ManifestHash,
    [Parameter(ParameterSetName='Install')][switch]$VerifyOnly,
    [Parameter(Mandatory,ParameterSetName='Remove')][switch]$Uninstall
)
$ErrorActionPreference='Stop'
$name='LinkShareAgent'
$root=Join-Path $env:ProgramFiles $name
function Assert-Payload($Folder) {
    $items=@(Get-ChildItem -LiteralPath $Folder -Force)
    if ($items.Count -ne $files.Count) { throw 'Contenu inattendu / Unexpected payload' }
    foreach ($item in $items) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint -or $item.PSIsContainer -or
            $files[$item.Name] -ne (Get-FileHash -LiteralPath $item.FullName).Hash) {
            throw "Fichier invalide / Invalid file $($item.Name)"
        }
    }
}
function Set-AgentPath($Path) {
    $result=Invoke-CimMethod -InputObject $service -MethodName Change -Arguments @{PathName=$Path;StartMode='Automatic'}
    if ($result.ReturnValue) { throw "SCM $($result.ReturnValue)" }
}
function Start-Agent {
    Start-Service -Name $name
    (Get-Service $name).WaitForStatus('Running',[TimeSpan]::FromSeconds(30))
}
if (!$Uninstall) {
    $source=Join-Path $PSScriptRoot 'AgentPayload'
    $bytes=[IO.File]::ReadAllBytes((Join-Path $PSScriptRoot 'Manifest.txt'))
    $sha=[Security.Cryptography.SHA256]::Create()
    try { $actual=[BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-','') } finally { $sha.Dispose() }
    if ($actual -ne $ManifestHash) { throw 'Empreinte invalide / Manifest mismatch' }
    $files=@{}
    foreach ($line in ([Text.Encoding]::ASCII.GetString($bytes) -split '\r?\n')) {
        if (!$line) { continue }
        if ($line -notmatch '^([A-F0-9]{64}) ([A-Za-z0-9_][A-Za-z0-9_.-]*)$') { throw 'Manifest.txt' }
        $files.Add($Matches[2],$Matches[1])
    }
    if (!$files.ContainsKey('LinkShare.Agent.exe')) { throw 'LinkShare.Agent.exe' }
    Assert-Payload $source
    if ($VerifyOnly) { Write-Output 'Paquet valide / Valid package'; return }
}
if (![Environment]::Is64BitProcess -or !([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Administrateur x64 requis / Requires x64 administrator'
}
$service=Get-CimInstance Win32_Service -Filter "Name='$name'"
if ($service -and (!$service.PathName.StartsWith(('"' + $root + '\'),[StringComparison]::OrdinalIgnoreCase) -or
    $service.StartName -ne 'NT AUTHORITY\LocalService')) { throw 'Service inconnu / Unmanaged service' }
if ($Uninstall) {
    if ($service) {
        Stop-Service $name
        $result=Invoke-CimMethod -InputObject $service -MethodName Delete
        if ($result.ReturnValue) { throw "SCM $($result.ReturnValue)" }
    }
    Write-Output 'Service retire, fichiers conserves / Service removed, files retained'
    return
}
$dest=Join-Path $root $actual
if (!(Test-Path -LiteralPath $root)) { New-Item -ItemType Directory -Path $root | Out-Null }
if ((Get-Item -LiteralPath $root).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw $root }
if (!(Test-Path -LiteralPath $dest)) {
    $stage=New-Item -ItemType Directory -Path (Join-Path $root ([guid]::NewGuid().ToString('N')))
    foreach ($file in $files.Keys) { Copy-Item -LiteralPath (Join-Path $source $file) -Destination $stage.FullName }
    Assert-Payload $stage.FullName
    Rename-Item -LiteralPath $stage.FullName -NewName $actual
}
if ((Get-Item -LiteralPath $dest).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw $dest }
Assert-Payload $dest
$exe=Join-Path $dest 'LinkShare.Agent.exe'
$path='"' + $exe + '"'
& $exe --check
if ($LASTEXITCODE) { throw 'Verifier .NET Desktop 10 / Check .NET Desktop 10' }
if (![Diagnostics.EventLog]::SourceExists($name)) {
    [Diagnostics.EventLog]::CreateEventSource($name,'Application')
}
if ($service -and $service.PathName -eq $path) {
    Set-Service $name -StartupType Automatic
    Start-Agent
    return
}
try {
    if ($service) {
        Stop-Service $name
        Set-AgentPath $path
    } else {
        $result=Invoke-CimMethod -ClassName Win32_Service -MethodName Create -Arguments @{
            Name=$name;DisplayName='LinkShare Agent';PathName=$path;StartMode='Automatic'
            StartName='NT AUTHORITY\LocalService';ServiceType=[uint32]16;ErrorControl=[uint32]1
        }
        if ($result.ReturnValue) { throw "SCM $($result.ReturnValue)" }
    }
    Start-Agent
} catch {
    if ($service) {
        Set-AgentPath $service.PathName
        Start-Agent
    }
    throw
}
Write-Output 'Service actif / Service running'
