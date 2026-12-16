<#
.SYNOPSIS
    Installs (or removes) the Corefinity Revit add-in for the current Windows user.

.DESCRIPTION
    Builds Corefinity.Revit.sln in Release, copies the add-in to
    %APPDATA%\Autodesk\Revit\Addins\<RevitVersion>\Corefinity\ and writes Corefinity.addin next to it.
    Nothing is written to the Revit installation folder. Close Revit before running.

.EXAMPLE
    .\tools\Install-RevitAddin.ps1
    .\tools\Install-RevitAddin.ps1 -Uninstall
#>
[CmdletBinding()]
param(
    [string]$RevitVersion = '2026',
    [switch]$Uninstall,
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$addinsRoot = Join-Path $env:APPDATA "Autodesk\Revit\Addins\$RevitVersion"
$target = Join-Path $addinsRoot 'Corefinity'
$manifest = Join-Path $addinsRoot 'Corefinity.addin'

if (Get-Process -Name Revit -ErrorAction SilentlyContinue) {
    throw 'Revit is running. Close it first: Revit locks add-in files while it runs.'
}

if ($Uninstall) {
    if (Test-Path $manifest) { Remove-Item $manifest }
    if (Test-Path $target) { Remove-Item $target -Recurse }
    Write-Host "Removed the Corefinity add-in from $addinsRoot."
    return
}

if (-not $NoBuild) {
    dotnet build (Join-Path $repo 'Corefinity.Revit.sln') -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
}

$output = Get-ChildItem (Join-Path $repo 'src\Corefinity.Revit.Addin\bin\Release') -Directory | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $output -or -not (Test-Path (Join-Path $output.FullName 'Corefinity.Revit.Addin.dll'))) {
    throw 'Build output not found. Build Corefinity.Revit.sln in Release first.'
}

New-Item -ItemType Directory -Force $target | Out-Null
Get-ChildItem $output.FullName -File | Where-Object { $_.Extension -in '.dll', '.json', '.pdb' } | Copy-Item -Destination $target -Force

$assembly = Join-Path $target 'Corefinity.Revit.Addin.dll'
$xml = Get-Content (Join-Path $repo 'src\Corefinity.Revit.Addin\Manifest\Corefinity.addin') -Raw
$xml = $xml.Replace('ASSEMBLY_PATH', [System.Security.SecurityElement]::Escape($assembly))
[System.IO.File]::WriteAllText($manifest, $xml, (New-Object System.Text.UTF8Encoding($false)))

Write-Host "Installed the Corefinity add-in for Revit $RevitVersion."
Write-Host "  Manifest: $manifest"
Write-Host "  Files:    $target"
Write-Host 'Start Revit. On first start Revit asks whether to load the add-in; choose Load Once or Always Load.'
