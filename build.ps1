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

Write-Host "Restoring NuGet packages..."
& $msbuild.Source $solution /t:Restore /p:RestorePackagesConfig=true "/p:Configuration=$Configuration" /p:Platform=x64 /verbosity:minimal
if ($LASTEXITCODE -ne 0) {
    throw "NuGet restore failed with exit code $LASTEXITCODE"
}

Write-Host "Building $Configuration|x64..."
& $msbuild.Source $solution /m "/p:Configuration=$Configuration" /p:Platform=x86 /verbosity:minimal
if ($LASTEXITCODE -ne 0) {
    throw "MSBuild failed with exit code $LASTEXITCODE"
}

$candidateOutputs = @(
    (Join-Path $PSScriptRoot "x64\$Configuration\strafe analyzer.dll"),
    (Join-Path $PSScriptRoot "$Configuration\strafe analyzer.dll")
)
$output = $candidateOutputs | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $output) {
    throw "Build reported success, but the x64 Analyzer DLL was not found in the expected output folders."
}

Write-Host "Build completed: $output"
