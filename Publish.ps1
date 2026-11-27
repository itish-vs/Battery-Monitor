#Requires -Version 5.1
[CmdletBinding()]
param(
    [ValidateSet('win-x64', 'win-arm64', 'win-x86')]
    [string]$Runtime = 'win-x64',
    [switch]$FrameworkDependent,
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'Run this script on Windows.' }
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'Install the .NET 10 SDK first.' }

# Resolve global.json from the project folder, even when invoked elsewhere.
Push-Location -LiteralPath $PSScriptRoot
try {
    $sdkVersion = & dotnet --version
    if ($LASTEXITCODE -ne 0 -or "$sdkVersion" -notmatch '^10\.0\.\d+$') {
        throw 'Install a stable .NET 10 SDK (10.0.100 or newer within .NET 10). See global.json.'
    }
    Write-Host "Using .NET SDK $sdkVersion"

    $project = Join-Path $PSScriptRoot 'BatteryMonitor.csproj'
    $mode = if ($FrameworkDependent) { 'framework-dependent' } else { 'self-contained' }
    $selfContained = if ($FrameworkDependent) { 'false' } else { 'true' }
    if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
        $stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
        $OutputDirectory = Join-Path $PSScriptRoot "publish\$Runtime-$mode-$stamp"
    } elseif (-not [System.IO.Path]::IsPathRooted($OutputDirectory)) {
        $OutputDirectory = Join-Path $PSScriptRoot $OutputDirectory
    }
    $destination = [System.IO.Path]::GetFullPath($OutputDirectory)
    if (Test-Path -LiteralPath $destination) {
        if (-not (Test-Path -LiteralPath $destination -PathType Container)) { throw "Output path is not a directory: $destination" }
        if (@(Get-ChildItem -LiteralPath $destination -Force).Count -gt 0) { throw "Output directory must be empty: $destination. Choose a new directory to preserve existing files." }
    }

    $stage = Join-Path ([System.IO.Path]::GetTempPath()) ("BatteryMonitor-" + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $stage | Out-Null
    try {
        $publishArgs = @(
            'publish', $project, '-c', 'Release', '-r', $Runtime,
            '--self-contained', $selfContained, '-o', $stage,
            '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true',
            '-p:IncludeAllContentForSelfExtract=false', '-p:PublishTrimmed=false',
            '-p:EnableCompressionInSingleFile=false', '-p:DebugType=none', '-p:DebugSymbols=false'
        )
        & dotnet @publishArgs
        if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed (exit code $LASTEXITCODE)." }

        $required = @('BatteryMonitor.exe', 'appsettings.json', 'Resources\Full Battery.wav', 'Resources\Low Battery.wav')
        foreach ($relative in $required) {
            if (-not (Test-Path -LiteralPath (Join-Path $stage $relative) -PathType Leaf)) { throw "Missing publish file: $relative" }
        }
        # Fail rather than silently ship an incomplete single-file application.
        $extra = @(Get-ChildItem -LiteralPath $stage -Recurse -Force -File | Where-Object {
            $relative = $_.FullName.Substring($stage.Length + 1)
            $relative -notin $required
        })
        if ($extra.Count -gt 0) { throw ("Unexpected publish files: " + ($extra.FullName -join ', ')) }
        if (-not (Test-Path -LiteralPath $destination)) { New-Item -ItemType Directory -Path $destination | Out-Null }
        if (@(Get-ChildItem -LiteralPath $destination -Force).Count -gt 0) { throw "Output directory became non-empty: $destination" }
        New-Item -ItemType Directory -Path (Join-Path $destination 'Resources') | Out-Null
        foreach ($relative in $required) {
            Copy-Item -LiteralPath (Join-Path $stage $relative) -Destination (Join-Path $destination $relative)
        }
        Write-Host "Published: $destination"
        Get-ChildItem -LiteralPath $destination -Recurse -File | Select-Object FullName, Length | Format-Table -AutoSize
    } finally {
        Remove-Item -LiteralPath $stage -Recurse -Force
    }
} finally {
    Pop-Location
}
