$ErrorActionPreference='Stop'
$base=(Resolve-Path artifacts/Release).Path+'\LinkShare-1.0.0-rc.1-win-x64'
$dir=Join-Path $env:ProgramFiles 'LinkShare'
if (Test-Path $dir) {throw 'Use a clean disposable Windows machine'}
function Invoke-SetupCheck([string]$File,[string]$Options) {
    $result=Start-Process -FilePath $File -ArgumentList $Options -WindowStyle Hidden -Wait -PassThru
    if ($result.ExitCode -ne 0) {throw "Setup failed $File $Options $($result.ExitCode)"}
}
function Test-InstalledFiles {
    foreach ($item in Get-ChildItem artifacts/LinkShare -File -Recurse) {
        $target=Join-Path $dir ([IO.Path]::GetRelativePath((Resolve-Path artifacts/LinkShare).Path,$item.FullName))
        if ((Get-FileHash $target).Hash -ne (Get-FileHash $item.FullName).Hash) {throw $target}
    }
    dotnet "$dir\LinkShare.dll" --smoke
    if ($LASTEXITCODE) {throw 'Installed application'}
    & "$dir\Deploy.ps1" -ManifestHash (Get-Content "$dir\SHA256.txt") -VerifyOnly
}
Invoke-SetupCheck msiexec.exe "/i ""$base.msi"" /qn /norestart /lv* artifacts\install.log"
Test-InstalledFiles
Invoke-SetupCheck msiexec.exe "/x ""$base.msi"" /qn /norestart"
if (Test-Path "$dir\LinkShare.exe") { throw 'MSI removal' }
Invoke-SetupCheck "$base.exe" '/quiet /norestart'
Test-InstalledFiles
Invoke-SetupCheck "$base.exe" '/uninstall /quiet /norestart'
if (Test-Path "$dir\LinkShare.exe") { throw 'EXE removal' }
Write-Output 'OK MSI and EXE install, content, WPF startup and removal'
