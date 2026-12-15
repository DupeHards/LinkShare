$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    dotnet build LinkShare.slnx -c Release
    if ($LASTEXITCODE) { throw 'Compilation impossible' }
    dotnet Tests/bin/Release/net10.0-windows/LinkShare.Tests.dll
    if ($LASTEXITCODE) { throw 'Tests Core en echec' }
    dotnet Desktop/bin/Release/net10.0-windows/LinkShare.dll --smoke
    if ($LASTEXITCODE) { throw 'Echec du test WPF' }
    dotnet Server/bin/Release/net10.0-windows/LinkShare.Server.dll --test-tls
    if ($LASTEXITCODE) { throw 'Central TLS' }
    dotnet publish Desktop/LinkShare.csproj -c Release -r win-x64 --self-contained false -o artifacts/LinkShare
    if ($LASTEXITCODE) { throw 'Publication impossible' }
    & ./Package.ps1
} finally { Pop-Location }
