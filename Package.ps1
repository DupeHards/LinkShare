param([switch]$OfflineSdk)
$ErrorActionPreference='Stop'
$flags=@()
if ($OfflineSdk) { $flags+='-p:OfflineSdk=true' }
dotnet publish Agent/LinkShare.Agent.csproj -c Release --no-build -o artifacts/Agent @flags
if ($LASTEXITCODE) { throw 'Agent' }
$bundle='artifacts/LinkShare'
$payload=New-Item -ItemType Directory -Force -Path "$bundle/AgentPayload"
Copy-Item artifacts/Agent/* -Destination $payload.FullName
Copy-Item Deploy.ps1,LISEZMOI.md,LISEZMOI.en.md -Destination $bundle
Get-ChildItem $payload.FullName -File | Sort-Object Name | ForEach-Object {
    (Get-FileHash -LiteralPath $_.FullName).Hash+' '+$_.Name
} | Set-Content "$bundle/Manifest.txt" -Encoding ASCII
$hash=(Get-FileHash "$bundle/Manifest.txt").Hash
Set-Content "$bundle/SHA256.txt" $hash -Encoding ASCII
& "$bundle/Deploy.ps1" -ManifestHash $hash -VerifyOnly
