#requires -Version 7.6
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Version,
    [string]$DependencyDirectory,
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '..\dist'),
    [string]$OfflinePackages,
    [ValidatePattern('^[0-9a-f]{40}$')][string]$StateCommit,
    [switch]$IncludeUiDiagnostics
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ReleaseTools.ps1')
$Version = $Version -creplace '^v', ''
if ($Version -cnotmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$' -or ![version]::TryParse($Version, [ref]$null)) {
    throw 'Specify a version such as v0.1.0.'
}
$root = Split-Path -Parent $PSScriptRoot
& (Join-Path $PSScriptRoot 'Test-Locales.ps1')
$tempRoot = (Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).Path
$stage = Join-Path $tempRoot ('gakumas-state-build-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($stage)
try {
    $package = Join-Path $stage "Gakumas-State-v$Version"
    $payload = Join-Path $package 'payload'
    $artifacts = Join-Path $stage 'artifacts'
    $restore = @()
    if ($OfflinePackages) {
        $cache = (Resolve-Path -LiteralPath $OfflinePackages).Path
        $config = Join-Path $stage 'NuGet.Config'
        '<configuration><packageSources><clear /></packageSources></configuration>' | Set-Content -LiteralPath $config -Encoding utf8NoBOM
        $restore = @('--configfile', $config, '--source', $cache, '--packages', $cache, '-p:NuGetAudit=false')
    }
    foreach ($name in 'GakumasIl2CppProbe', 'GakumasState', 'GakumasStateSetup') {
        $project = Join-Path $root "src\$name\$name.csproj"
        Invoke-Dotnet (@('restore', $project, '--artifacts-path', $artifacts) + $restore)
        if ($name -eq 'GakumasIl2CppProbe') {
            Invoke-Dotnet @('build', $project, '-c', 'Release', '--no-restore', '--artifacts-path', $artifacts,
                '-p:DebugType=None', '-o', (Join-Path $stage 'probe'))
            [void][IO.Directory]::CreateDirectory((Join-Path $payload 'probe'))
            Copy-Item -LiteralPath (Join-Path $stage 'probe\GakumasIl2CppProbe.dll') -Destination (Join-Path $payload 'probe')
        }
        else {
            $destination = if ($name -eq 'GakumasState') { Join-Path $payload 'cli' } else { $package }
            Invoke-Dotnet @('publish', $project, '-c', 'Release', '--no-restore', '--artifacts-path', $artifacts,
                "-p:Version=$Version", '-p:IncludeSourceRevisionInInformationalVersion=false', '-p:DebugType=None', '-o', $destination)
        }
    }
    Copy-ReaderRuntime $payload $stage $DependencyDirectory ([bool]$IncludeUiDiagnostics)
    & (Join-Path $PSScriptRoot 'Test-CoreClr.ps1') -RuntimeDirectory (Join-Path $payload 'loader\dotnet') | Out-Host
    Add-PackageLicenses $package $root 'state'
    Write-ReleaseManifest $package 'state' $Version $StateCommit
    Test-PackageLicenses $package
    & (Join-Path $package 'GakumasStateSetup.exe') --verify-package
    if ($LASTEXITCODE -ne 0) { throw 'Package verification failed.' }
    New-ReleaseZip $package $OutputDirectory
}
finally {
    $resolved = (Resolve-Path -LiteralPath $stage).Path
    if ((Split-Path -Parent $resolved).TrimEnd('\') -eq $tempRoot.TrimEnd('\') -and (Split-Path -Leaf $resolved) -match '^gakumas-state-build-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
