# Builds Vibe Terminal into .\publish for this PC (needs the .NET 10 Desktop Runtime).
# For another PC without .NET use publish-portable.ps1.
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
dotnet publish src/VibeTerminal -c Release -r win-x64 --self-contained false -p:PublishReadyToRun=true -o publish
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Get-ChildItem publish -Filter *.pdb | Remove-Item -Force

# Hook helper as NativeAOT (~20 ms per Claude event instead of ~150 ms). Needs the C++ build tools; NativeAOT finds
# the linker through vswhere.exe. Without them the regular helper from the step above stays.
$env:PATH = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer;$env:PATH"
dotnet publish src/VibeTerminal.Hook -c Release -r win-x64 -p:PublishAot=true -p:DebugType=none -o publish-hook
if ($LASTEXITCODE -eq 0) { Copy-Item publish-hook\VibeTerminal.Hook.exe publish -Force }
else { Write-Warning "NativeAOT hook not built (C++ build tools missing?) - keeping the regular one" }
Remove-Item publish-hook -Recurse -Force -ErrorAction SilentlyContinue
Write-Host "Done: $PSScriptRoot\publish\VibeTerminal.exe"
