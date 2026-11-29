#requires -Version 7.6
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$RuntimeDirectory,
    [string]$ProbeAssembly,
    [string]$FixtureLibrary
)

$ErrorActionPreference = 'Stop'
$runtime = (Resolve-Path -LiteralPath $RuntimeDirectory).Path
$tool = Join-Path $PSScriptRoot '..\tools\ValidateCoreClr'
$tempRoot = (Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).Path
$stage = Join-Path $tempRoot ('gakumas-coreclr-check-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($stage)
try {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    $vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (!$vs) { throw 'Visual Studio C++ Build Tools are required.' }
    $vcvars = Join-Path $vs 'VC\Auxiliary\Build\vcvars64.bat'
    $compilerStart = [Diagnostics.ProcessStartInfo]::new($env:ComSpec)
    $compilerStart.Arguments = '/d /s /c ""' + $vcvars + '" >nul && set"'
    $compilerStart.UseShellExecute = $false
    $compilerStart.CreateNoWindow = $true
    $compilerStart.RedirectStandardOutput = $true
    $compiler = [Diagnostics.Process]::Start($compilerStart)
    try {
        $environment = $compiler.StandardOutput.ReadToEnd()
        $compiler.WaitForExit()
        if ($compiler.ExitCode -ne 0) { throw 'Could not initialize the C++ compiler.' }
    }
    finally { $compiler.Dispose() }
    foreach ($line in $environment -split '\r?\n') {
        if ($line -match '^([^=]+)=(.*)$') { [Environment]::SetEnvironmentVariable($Matches[1], $Matches[2], 'Process') }
    }
    $hostPath = Join-Path $stage 'CoreClrHost.exe'
    & cl.exe /nologo /W4 /WX /O2 (Join-Path $tool 'Host.c') "/Fe:$hostPath" "/Fo:$(Join-Path $stage 'host.obj')" | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'Could not compile the native CoreCLR host.' }
    Push-Location (Split-Path -Parent $PSScriptRoot)
    try {
        & dotnet build (Join-Path $tool 'Smoke\Smoke.csproj') -c Release --artifacts-path (Join-Path $stage 'artifacts') -o (Join-Path $stage 'smoke') -p:NuGetAudit=false --nologo -v:q | Out-Host
        if ($LASTEXITCODE -ne 0) { throw 'Could not compile the managed CoreCLR fixture.' }
    }
    finally { Pop-Location }
    $resultPath = Join-Path $stage 'result.json'
    $start = [Diagnostics.ProcessStartInfo]::new($hostPath)
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.ArgumentList.Add($runtime)
    $start.ArgumentList.Add((Join-Path $stage 'smoke\GakumasCoreClrSmoke.dll'))
    $start.Environment['GAKUMAS_CORECLR_RESULT'] = $resultPath
    $process = [Diagnostics.Process]::Start($start)
    try {
        if (!$process.WaitForExit(15000)) { $process.Kill(); throw 'CoreCLR initialization timed out.' }
        if ($process.ExitCode -ne 0) { throw "CoreCLR host failed: $($process.ExitCode)" }
    }
    finally { $process.Dispose() }
    $result = Get-Content -LiteralPath $resultPath -Raw | ConvertFrom-Json
    if ([version]::Parse($result.Version).Major -ne 10 -or
        (Get-FileHash -LiteralPath $result.CoreLib).Hash -ne (Get-FileHash -LiteralPath (Join-Path $runtime 'System.Private.CoreLib.dll')).Hash) {
        throw 'The native host did not use the bundled .NET 10 runtime.'
    }
    "OK CoreCLR native hosting: $($result.Framework), JSON and file I/O"
    if ($ProbeAssembly -or $FixtureLibrary) {
        $probe = Join-Path $stage 'probe\GakumasIl2CppProbe.dll'
        [void][IO.Directory]::CreateDirectory((Split-Path -Parent $probe))
        Copy-Item -LiteralPath (Resolve-Path -LiteralPath $ProbeAssembly).Path -Destination $probe
        $start.ArgumentList.Clear()
        $start.ArgumentList.Add($runtime)
        $start.ArgumentList.Add($probe)
        $start.ArgumentList.Add((Resolve-Path -LiteralPath $FixtureLibrary).Path)
        $process = [Diagnostics.Process]::Start($start)
        try {
            if (!$process.WaitForExit(15000)) { $process.Kill(); throw 'Probe initialization timed out.' }
            if ($process.ExitCode -ne 0) { throw "Probe host failed: $($process.ExitCode)" }
        }
        finally { $process.Dispose() }
        $snapshot = Get-Content -LiteralPath (Join-Path (Split-Path -Parent $probe) 'probe-result.json') -Raw | ConvertFrom-Json
        if ($snapshot.sceneProbe -ne 'ready') { throw 'The Probe did not start sampling through the native host.' }
        'OK Probe entrypoint and periodic IL2CPP sampling through the bundled CoreCLR'
    }
}
finally {
    $resolved = (Resolve-Path -LiteralPath $stage).Path
    if ((Split-Path -Parent $resolved).TrimEnd('\') -eq $tempRoot.TrimEnd('\') -and (Split-Path -Leaf $resolved) -match '^gakumas-coreclr-check-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
