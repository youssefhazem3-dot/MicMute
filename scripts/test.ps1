param(
    [ValidateSet('all','audio','mutesafety','hotkey','settings','lifecycle','refresh','updater','motion','look','theme','icon','traymenu','ui')][string]$Area = 'all',
    [string]$DotnetPath,
    [switch]$NoRestore
)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
if (!$DotnetPath) {
    $localDotnet = Join-Path $projectRoot '.tools/dotnet/dotnet.exe'
    $DotnetPath = if (Test-Path -LiteralPath $localDotnet) { $localDotnet } else { (Get-Command dotnet -ErrorAction Stop).Source }
}
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_HOME = Join-Path $projectRoot '.tools/cli-home'
$env:NUGET_PACKAGES = Join-Path $projectRoot '.tools/nuget-packages'
$runArgs = @('run','--project',(Join-Path $projectRoot 'tests/MicMute.Tests/MicMute.Tests.csproj'),'--configuration','Release')
if ($NoRestore) { $runArgs += '--no-restore' }
& $DotnetPath @runArgs -- $Area
exit $LASTEXITCODE
