# Packages a published win-x64 build: installer (<name>-setup.exe) and portable archive (<name>-portable.zip).
# Usage: package-windows.ps1 -Publish <dir> -Version <version> -Name <name> -Output <dir>
param(
    [Parameter(Mandatory)] [string] $Publish,
    [Parameter(Mandatory)] [string] $Version,
    [Parameter(Mandatory)] [string] $Name,
    [Parameter(Mandatory)] [string] $Output
)
$ErrorActionPreference = 'Stop'
$Publish = (Resolve-Path $Publish).Path
$Output = (Resolve-Path $Output).Path

# cimgui.dll needs the Visual C++ runtime: ship it next to the game, so players have nothing to install.
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = & $vswhere -latest -products * -property installationPath
$crt = Get-ChildItem "$vs\VC\Redist\MSVC\*\x64\Microsoft.VC*.CRT" -Directory |
    Where-Object { Test-Path "$($_.FullName)\vcruntime140_1.dll" } |
    Sort-Object FullName | Select-Object -Last 1
if (-not $crt) { throw 'Visual C++ runtime not found.' }
Copy-Item "$($crt.FullName)\vcruntime140.dll", "$($crt.FullName)\vcruntime140_1.dll" $Publish

$files = Get-ChildItem $Publish -Exclude '*.pdb'
Compress-Archive -Path $files -DestinationPath "$Output\$Name-portable.zip"

$iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
if (-not (Test-Path $iscc)) {
    choco install innosetup --yes --no-progress
    if ($LASTEXITCODE -ne 0) { throw 'Inno Setup installation failed.' }
}
$numeric = $Version.Split('-')[0]
& $iscc /Qp "/DVersion=$Version" "/DNumericVersion=$numeric" "/DPublishPath=$Publish" "/DOutputPath=$Output" `
    "/DOutputName=$Name-setup" "$PSScriptRoot\..\src\Slowtrip.App\Packaging\slowtrip.iss"
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup failed.' }
