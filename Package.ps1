param([switch]$OfflineSdk)
$ErrorActionPreference='Stop'
$flags=@()
if ($OfflineSdk) { $flags+='-p:OfflineSdk=true' }
if ($OfflineSdk) { $flags+='--no-build' } else { $flags+=@('-r','win-x64','--self-contained','false') }
dotnet publish Agent/LinkShare.Agent.csproj -c Release -o artifacts/Agent @flags
if ($LASTEXITCODE) { throw 'Agent' }
$bundle='artifacts/LinkShare'
dotnet publish Server/LinkShare.Server.csproj -c Release -o "$bundle/Server" @flags
if ($LASTEXITCODE) { throw 'Server' }
$payload=New-Item -ItemType Directory -Force -Path "$bundle/AgentPayload"
Get-ChildItem artifacts/Agent -File | Copy-Item -Destination $payload.FullName
Copy-Item Deploy.ps1,Certificates.ps1,LISEZMOI.md,LISEZMOI.en.md -Destination $bundle
Copy-Item Server/server.example.json -Destination "$bundle/Server"
Get-ChildItem $payload.FullName -File | Sort-Object Name | ForEach-Object {
    (Get-FileHash -LiteralPath $_.FullName).Hash+' '+$_.Name
} | Set-Content "$bundle/Manifest.txt" -Encoding ASCII
$hash=(Get-FileHash "$bundle/Manifest.txt").Hash
Set-Content "$bundle/SHA256.txt" $hash -Encoding ASCII
& "$bundle/Deploy.ps1" -ManifestHash $hash -VerifyOnly
