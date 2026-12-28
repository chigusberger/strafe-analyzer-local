param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$solution = Join-Path $PSScriptRoot "strafe analyzer.sln"

if (-not (Test-Path $solution)) {
    throw "Solution not found: $solution"
}

$msbuild = Get-Command msbuild.exe -ErrorAction SilentlyContinue
if (-not $msbuild) {
    $vswhere = Join-Path "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer" "vswhere.exe"
    if (Test-Path $vswhere) {
        $vs = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -property installationPath
        if ($vs) {
            $candidate = Join-Path $vs "MSBuild\Current\Bin\MSBuild.exe"
            if (Test-Path $candidate) { $msbuild = Get-Item $candidate }
        }
    }
}

if (-not $msbuild) {
    throw "MSBuild was not found. Install Visual Studio 2022 with the Desktop development with C++ workload."
}

& $msbuild.Source $solution /m "/p:Configuration=$Configuration" /p:Platform=Win32 /verbosity:minimal
if ($LASTEXITCODE -ne 0) {
    throw "MSBuild failed with exit code $LASTEXITCODE"
}

Write-Host "Build completed. Expected output: Release\strafe analyzer.dll"
