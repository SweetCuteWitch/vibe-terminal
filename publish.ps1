# Builds a ready-to-run Vibe Terminal into .\publish (needs the .NET 10 runtime on the machine).
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
dotnet publish src/VibeTerminal -c Release -r win-x64 --self-contained false -p:PublishReadyToRun=true -o publish
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Get-ChildItem publish -Filter *.pdb | Remove-Item -Force
Write-Host "Done: $PSScriptRoot\publish\VibeTerminal.exe"
