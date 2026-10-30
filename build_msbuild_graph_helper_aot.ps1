#Requires -Version 5.1
<#
.SYNOPSIS
    Publish MSBuildGraphHelper to bin\publish-aot\<RID>\ (build only; no deploy copy).

.DESCRIPTION
    Publishes a framework-dependent, single-file managed executable for win-x64 into:
      .\bin\publish-aot\win-x64\MSBuildGraphHelper.exe

    Requires the .NET 10 runtime on the machine (project targets net10.0).

    This script does not copy the executable to the repo pipesim folder. Use
    build_solution_project.ps1 (Ensure-GraphHelperExecutable) or copy manually.

    Native AOT is not used (ProjectGraph + MSBuild.Locator need a managed host).
#>
[CmdletBinding()]
param(
    [ValidateSet('Release', 'Debug')]
    [string]$Configuration = 'Release',

    [string]$RuntimeIdentifier = 'win-x64'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Test-DotNet10SdkAvailable {
    $sdkLines = & dotnet --list-sdks
    foreach ($line in $sdkLines) {
        if ($line -match '^\s*10\.') {
            return $true
        }
    }
    return $false
}

$projectDir = $PSScriptRoot
$projectFile = Join-Path $projectDir 'MSBuildGraphHelper.csproj'
$publishDir = Join-Path $projectDir "bin\publish-aot\$RuntimeIdentifier"

if (-not (Test-DotNet10SdkAvailable)) {
    Write-Error @"
.NET 10 SDK not found. Install from https://dotnet.microsoft.com/download/dotnet/10.0
Then verify: dotnet --list-sdks
"@
    exit 1
}

if (-not (Test-Path -LiteralPath $projectFile)) {
    Write-Error "Project not found: $projectFile"
    exit 1
}

Write-Host "Publishing framework-dependent single-file ($Configuration | $RuntimeIdentifier | net10.0)..."
& dotnet publish $projectFile `
    -c $Configuration `
    -r $RuntimeIdentifier `
    -o $publishDir `
    -p:SelfContained=false `
    -p:PublishSingleFile=true

if ($LASTEXITCODE -ne 0) {
    Write-Error "dotnet publish failed with exit code $LASTEXITCODE."
    exit $LASTEXITCODE
}

$publishedExe = Join-Path $publishDir 'MSBuildGraphHelper.exe'
if (-not (Test-Path -LiteralPath $publishedExe)) {
    Write-Error "Published executable not found: $publishedExe"
    exit 1
}

Write-Host "Published: $publishedExe"
Write-Host "Publish folder: $publishDir"

exit 0
