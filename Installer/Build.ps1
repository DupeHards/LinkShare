# Run with PowerShell 7 from the repository root, after build.ps1.
param([string]$SigningThumbprint)
$ErrorActionPreference='Stop'
if ($SigningThumbprint -and $SigningThumbprint -notmatch '^[a-fA-F0-9]{40}$') { throw 'Invalid certificate thumbprint' }
$out=New-Item -ItemType Directory -Force artifacts/Release
$build=New-Item -ItemType Directory -Force artifacts/SetupBuild
$src=(Resolve-Path artifacts/LinkShare).Path
$base=Join-Path $out.FullName 'LinkShare-1.0.0-rc.1-win-x64'
$msi="$base.msi"
$exe="$base.exe"
$env:DOTNET_ROLL_FORWARD='Major'
$wix=Join-Path $build.FullName 'wix.exe'
function Invoke-InstallerTool {
    & $wix @args
    if ($LASTEXITCODE) {throw "WiX $LASTEXITCODE"}
}
function Set-PackageSignature([string]$File) {
    $cert=Get-Item "Cert:\CurrentUser\My\$SigningThumbprint"
    if (!$cert.HasPrivateKey -or $cert.NotAfter -lt (Get-Date)) { throw 'Signing certificate unavailable' }
    $signature=Set-AuthenticodeSignature -FilePath $File -Certificate $cert -HashAlgorithm SHA256 -TimestampServer 'http://timestamp.digicert.com'
    if ($signature.Status -ne 'Valid' -or !$signature.TimeStamperCertificate) { throw 'Signing failed' }
}
if (!(Test-Path $wix)) {
    dotnet tool install wix --version 4.0.6 --tool-path $build.FullName
    if ($LASTEXITCODE) {throw 'WiX installation'}
}
Invoke-InstallerTool extension add WixToolset.Bal.wixext/4.0.6
$components=[Text.StringBuilder]::new()
$directories=[Text.StringBuilder]::new()
foreach ($dir in @('','Server','AgentPayload')) {
    $id=if ($dir) { $dir+'Dir' } else { 'INSTALLFOLDER' }
    if ($dir) { [void]$directories.AppendFormat('<Directory Id="{0}" Name="{1}"/>',$id,$dir) }
    foreach ($item in Get-ChildItem (Join-Path $src $dir) -File | Sort-Object Name) {
        $key='F'+[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes("$dir/$($item.Name)"))).Substring(0,32)
        $file=[Security.SecurityElement]::Escape($item.FullName)
        [void]$components.AppendFormat('<Component Id="{0}" Directory="{1}" Guid="*"><File Id="{0}" Source="{2}" KeyPath="yes"/></Component>',$key,$id,$file)
    }
}
$xml='<Wix xmlns="http://wixtoolset.org/schemas/v4/wxs"><Fragment><DirectoryRef Id="INSTALLFOLDER">'+$directories+'</DirectoryRef><ComponentGroup Id="Payload">'+$components+'</ComponentGroup></Fragment></Wix>'
$payload=Join-Path $build.FullName 'Payload.wxs'
Set-Content -LiteralPath $payload -Value $xml -Encoding utf8
Invoke-InstallerTool build Installer/Product.wxs $payload -arch x64 -o $msi -pdbtype none -intermediateFolder $build.FullName
if ($SigningThumbprint) { Set-PackageSignature $msi }
Invoke-InstallerTool build Installer/Bundle.wxs -ext WixToolset.Bal.wixext -d "Msi=$msi" -arch x64 -o $exe -pdbtype none -intermediateFolder $build.FullName
if ($SigningThumbprint) {
    $engine=Join-Path $build.FullName 'engine.exe'
    Invoke-InstallerTool burn detach $exe -engine $engine
    Set-PackageSignature $engine
    Invoke-InstallerTool burn reattach $exe -engine $engine -o "$build\final.exe"
    Copy-Item "$build\final.exe" $exe -Force
    Set-PackageSignature $exe
}
Compress-Archive -Path "$src\*" -DestinationPath "$base.zip" -Force
@($msi,$exe,"$base.zip") | ForEach-Object {
    (Get-FileHash -LiteralPath $_).Hash.ToLowerInvariant()+'  '+[IO.Path]::GetFileName($_)
} | Set-Content "$out\SHA256SUMS.txt" -Encoding ASCII
