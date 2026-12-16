$ErrorActionPreference='Stop'
$base=(Resolve-Path artifacts/Release).Path+'\LinkShare-1.0.0-win-x64'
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

if ($env:CHECK_OLD_PACKAGES -eq 'yes' -and $env:GH_TOKEN -and $env:GITHUB_REPOSITORY -eq 'DupeHards/LinkShare') {
    $old=Join-Path $PWD 'artifacts/Previous'
    gh release download v1.0.0-rc.1 --repo $env:GITHUB_REPOSITORY --dir $old --pattern '*.msi' --pattern '*.exe'
    if ($LASTEXITCODE) {throw 'Cannot download RC1'}
    $previous=Join-Path $old 'LinkShare-1.0.0-rc.1-win-x64'
    if ((Get-FileHash "$previous.msi").Hash -ne '23363a5acdb84a702bb119220402ea085f316b39854849b748dea0af200ca8aa' -or
        (Get-FileHash "$previous.exe").Hash -ne '42bc49a7312a9db7106f7717495b6dcd371ffe11a2813cb36b641a8732728099') {throw 'RC1 package mismatch'}
    Invoke-SetupCheck msiexec.exe "/i ""$previous.msi"" /qn /norestart"
    Invoke-SetupCheck msiexec.exe "/i ""$base.msi"" /qn /norestart /lv* artifacts\upgrade.log"
    Test-InstalledFiles
    Invoke-SetupCheck msiexec.exe "/x ""$base.msi"" /qn /norestart"
    if (Test-Path "$dir\LinkShare.exe") {throw 'MSI upgrade removal'}
    Invoke-SetupCheck "$previous.exe" '/quiet /norestart'
    Invoke-SetupCheck "$base.exe" '/quiet /norestart'
    Test-InstalledFiles
    Invoke-SetupCheck "$base.exe" '/uninstall /quiet /norestart'
    if (Test-Path "$dir\LinkShare.exe") {throw 'EXE upgrade removal'}
    Write-Output 'OK RC1 to 1.0.0 MSI and EXE upgrades'
    $old=Join-Path $PWD 'artifacts/PreviousPairing'
    gh release download v1.0.1 --repo $env:GITHUB_REPOSITORY --dir $old --pattern '*.msi' --pattern '*.exe'
    if ($LASTEXITCODE) {throw 'Cannot download 1.0.1'}
    $previous=Join-Path $old 'LinkShare-1.0.1-win-x64'
    if ((Get-FileHash "$previous.msi").Hash -ne 'f266db90cd4481af31fc6711b5eae54c6837eee13c45decae8d0ec94497170a4' -or
        (Get-FileHash "$previous.exe").Hash -ne '7625d535da7e7bf218417e43263a06a31dca5ab559e4692385e209b5bcdae0c1') {throw '1.0.1 package mismatch'}
    Invoke-SetupCheck msiexec.exe "/i ""$previous.msi"" /qn /norestart"
    Invoke-SetupCheck msiexec.exe "/i ""$base.msi"" /qn /norestart /lv* artifacts\upgrade.log"
    Test-InstalledFiles
    Invoke-SetupCheck msiexec.exe "/x ""$base.msi"" /qn /norestart"
    if (Test-Path "$dir\LinkShare.exe") {throw 'MSI upgrade removal'}
    Invoke-SetupCheck "$previous.exe" '/quiet /norestart'
    Invoke-SetupCheck "$base.exe" '/quiet /norestart'
    Test-InstalledFiles
    Invoke-SetupCheck "$base.exe" '/uninstall /quiet /norestart'
    if (Test-Path "$dir\LinkShare.exe") {throw 'EXE upgrade removal'}
    Write-Output 'OK 1.0.1 to 1.0.0 MSI and EXE upgrades'
}
