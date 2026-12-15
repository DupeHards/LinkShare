$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    dotnet build LinkShare.slnx -c Release
    if ($LASTEXITCODE) { throw 'Compilation impossible' }
    dotnet Tests/bin/Release/net10.0-windows/LinkShare.Tests.dll
    if ($LASTEXITCODE) { throw 'Tests Core en echec' }
    dotnet Desktop/bin/Release/net10.0-windows/LinkShare.dll --smoke
    if ($LASTEXITCODE) { throw 'Echec du test WPF' }
    dotnet publish Desktop/LinkShare.csproj -c Release --no-build -o artifacts/LinkShare
    if ($LASTEXITCODE) { throw 'Publication impossible' }
    Copy-Item -Path LISEZMOI.md,LISEZMOI.en.md -Destination artifacts/LinkShare -ErrorAction Stop
} finally { Pop-Location }
