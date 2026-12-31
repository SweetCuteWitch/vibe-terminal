# Portable build for another PC (no .NET needed there): dist\VibeTerminal-win-x64.zip
# = VibeTerminal.exe (runtime inside, one file) + VibeTerminal.Hook.exe (NativeAOT) + instructions.
# Needs the .NET 10 SDK and Visual Studio Build Tools with C++ (NativeAOT links with them).
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
# NativeAOT finds the C++ linker through vswhere.exe, which is not on PATH by default.
$env:PATH = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer;$env:PATH"
$out = "dist\VibeTerminal"
if (Test-Path dist) { Remove-Item dist -Recurse -Force }

dotnet publish src/VibeTerminal -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishReadyToRun=true -p:DebugType=none -o $out
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
dotnet publish src/VibeTerminal.Hook -c Release -r win-x64 -p:PublishAot=true -p:DebugType=none -o dist\hook
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

# Keep only the two programs: drop the engine package's .pdb and the leftovers of the non-AOT hook.
Get-ChildItem $out | Where-Object { $_.Name -ne "VibeTerminal.exe" } | Remove-Item -Force
Copy-Item dist\hook\VibeTerminal.Hook.exe $out
Remove-Item dist\hook -Recurse -Force
Copy-Item packaging\portable-readme.txt "$out\Как запустить.txt"

Compress-Archive -Path "$out\*" -DestinationPath dist\VibeTerminal-win-x64.zip
Write-Host "Done: $PSScriptRoot\dist\VibeTerminal-win-x64.zip"
