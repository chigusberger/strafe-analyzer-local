param(
    [string]$Scripting = $env:SM_SCRIPTING,
    [string[]]$ExtraInputs = @()
)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='true'
if (!$Scripting) { $Scripting='C:\CSS_BHOP\cstrike\addons\sourcemod\scripting' }
$compiler=Join-Path $Scripting 'spcomp64.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'Set -Scripting to SourceMod 1.12 scripting directory.' }
if ((Get-FileHash -LiteralPath $compiler).Hash -ne '2354B0375DF7BB13F43F7774ACF613FF80305AC403466A2D392DD707C7D9BB72') {
    throw 'Expected SourceMod 1.12.0.7265 spcomp64.exe'
}
function Assert-Amd64([string]$Path) {
    $b=[IO.File]::ReadAllBytes((Resolve-Path $Path))
    if ($b.Length -lt 256 -or [BitConverter]::ToUInt16($b,0) -ne 0x5a4d) { throw "Invalid DOS header $Path" }
    $p=[BitConverter]::ToInt32($b,60)
    if ($p -lt 64 -or $p+26 -gt $b.Length -or [BitConverter]::ToUInt32($b,$p) -ne 0x4550 -or
        [BitConverter]::ToUInt16($b,$p+4) -ne 0x8664 -or [BitConverter]::ToUInt16($b,$p+24) -ne 0x20b) {
        throw "Expected AMD64 PE32+ $Path"
    }
    Write-Output "AMD64 PE32+ $Path"
}
dotnet build Tests/Tests.csproj -c Release -m:1 -p:UseSharedCompilation=false
if ($LASTEXITCODE) {throw 'Build failed'}
& ./Tests/bin/Release/net472/Tests.exe @ExtraInputs
if ($LASTEXITCODE) {throw 'Tests failed'}
$stage="artifacts/package-$([guid]::NewGuid().ToString('N'))"
$plugin="$stage/Server/cstrike/addons/sourcemod/plugins"
New-Item -ItemType Directory -Force $plugin | Out-Null
& $compiler "-i$Scripting/include" "-o$plugin/strafe_local.smx" 'Server/strafe_local.sp'
if ($LASTEXITCODE) {throw 'spcomp failed'}
if ([BitConverter]::ToUInt32([IO.File]::ReadAllBytes((Resolve-Path "$plugin/strafe_local.smx")),0) -ne 0x53504646) {throw 'Invalid SMX'}
$base='Launcher/bin/Release/net472'
foreach($file in @('StrafeAnalyzerLocal.exe','StrafeAnalyzer.Core.dll','StrafeAnalyzerLocal.exe.config')) {
    if($file -notlike '*.config'){Assert-Amd64 "$base/$file"}
    Copy-Item -LiteralPath "$base/$file" $stage
}
Copy-Item -LiteralPath 'LICENSE','docs/START-RU.txt','docs/features.md' -Destination $stage
# Explicit allow-list only. The standalone SourcePawn plugin ships with its source.
Copy-Item -LiteralPath 'Server/strafe_local.sp' -Destination "$stage/Server"
if ((Get-ChildItem -LiteralPath $stage -Recurse -File).Count -ne 8) {throw 'Unexpected file set'}
$zip='artifacts/StrafeAnalyzerLocal-Windows-x64.zip'
Compress-Archive -Path "$stage/*" -DestinationPath $zip -Force
Get-FileHash $zip | Format-List
