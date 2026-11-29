#requires -Version 7.6

function Get-DependencyArchive($Definition, [string]$Name, [string]$Stage, [string]$DependencyDirectory) {
    $path = Join-Path $(if ($DependencyDirectory) { $DependencyDirectory } else { $Stage }) "$Name.zip"
    if (!$DependencyDirectory -and !(Test-Path -LiteralPath $path)) {
        Invoke-WebRequest -Uri $Definition.url -OutFile $path
    }
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -cne $Definition.sha256) {
        throw "Dependency SHA-256 does not match: $Name"
    }
    return $path
}

function Copy-ZipEntry([string]$Archive, [string]$Entry, [string]$Destination) {
    $zip = [IO.Compression.ZipFile]::OpenRead($Archive)
    try {
        $file = $zip.GetEntry($Entry)
        if (!$file) { throw "Missing archive entry: $Entry" }
        [void][IO.Directory]::CreateDirectory((Split-Path -Parent $Destination))
        [IO.Compression.ZipFileExtensions]::ExtractToFile($file, $Destination, $true)
    }
    finally { $zip.Dispose() }
}

function Copy-ReaderRuntime([string]$Payload, [string]$Stage, [string]$DependencyDirectory, [bool]$Diagnostics = $false) {
    $definition = Get-Content -LiteralPath (Join-Path $PSScriptRoot '..\build\runtime.json') -Raw | ConvertFrom-Json -AsHashtable
    $doorstop = Get-DependencyArchive $definition.doorstop 'doorstop' $Stage $DependencyDirectory
    $source = Get-DependencyArchive $definition.doorstopSource 'doorstop-source' $Stage $DependencyDirectory
    $dotnet = Get-DependencyArchive $definition.dotnet 'dotnet' $Stage $DependencyDirectory
    $sourceZip = [IO.Compression.ZipFile]::OpenRead($source)
    try {
        foreach ($file in 'LICENSE', 'xmake.lua', 'src/bootstrap.c') {
            if (!$sourceZip.GetEntry("UnityDoorstop-$($definition.doorstop.commit)/$file")) { throw "Doorstop source commit does not match: $file" }
        }
    }
    finally { $sourceZip.Dispose() }
    $loader = Join-Path $Payload 'loader'
    $licenses = Join-Path $loader 'licenses'
    [void][IO.Directory]::CreateDirectory($licenses)
    Copy-ZipEntry $doorstop 'x64/winhttp.dll' (Join-Path $loader 'winhttp.dll')
    Copy-ZipEntry $doorstop 'x64/.doorstop_version' (Join-Path $loader '.doorstop_version')
    if ([IO.File]::ReadAllText((Join-Path $loader '.doorstop_version')).Trim() -cne $definition.doorstop.version) { throw 'Doorstop version does not match.' }
    Copy-ZipEntry $doorstop 'LICENSE' (Join-Path $licenses 'UnityDoorstop.txt')
    Copy-Item -LiteralPath $source -Destination (Join-Path $licenses 'UnityDoorstop-source.zip')
    Copy-ZipEntry $dotnet 'LICENSE.txt' (Join-Path $licenses 'dotnet.txt')
    Copy-ZipEntry $dotnet 'ThirdPartyNotices.txt' (Join-Path $licenses 'dotnet-ThirdPartyNotices.txt')
    $runtime = Join-Path $Stage 'dotnet-runtime'
    [IO.Compression.ZipFile]::ExtractToDirectory($dotnet, $runtime)
    $framework = Join-Path $runtime "shared\Microsoft.NETCore.App\$($definition.dotnet.version)"
    Copy-Item -LiteralPath $framework -Destination (Join-Path $loader 'dotnet') -Recurse
    if ([Reflection.AssemblyName]::GetAssemblyName((Join-Path $loader 'dotnet\System.Private.CoreLib.dll')).Version.Major -ne 10) {
        throw 'The bundled runtime must be .NET 10.'
    }
    $notice = @(
        "Unity Doorstop $($definition.doorstop.version) - LGPL-2.1",
        $definition.doorstop.url,
        "Source commit: $($definition.doorstop.commit)",
        'License: licenses/UnityDoorstop.txt',
        'Complete corresponding source and build scripts: licenses/UnityDoorstop-source.zip',
        'The unmodified winhttp.dll is loaded as a separate shared library. You may replace it with an interface-compatible build.',
        'The installer verifies official package hashes; installing or repairing restores the packaged DLL.',
        '',
        ".NET Runtime $($definition.dotnet.version) (Windows x64) - MIT and third-party licenses",
        $definition.dotnet.url,
        'License: licenses/dotnet.txt',
        'Third-party notices: licenses/dotnet-ThirdPartyNotices.txt'
    )
    if ($Diagnostics) {
        $dobby = Get-DependencyArchive $definition.dobby 'dobby' $Stage $DependencyDirectory
        Copy-ZipEntry $dobby 'dobby_x64.dll' (Join-Path $Payload 'probe\dobby.dll')
        $license = Join-Path $PSScriptRoot '..\licenses\Dobby.txt'
        if ((Get-FileHash -LiteralPath $license).Hash -cne $definition.dobby.licenseSha256) { throw 'Dobby license SHA-256 does not match.' }
        Copy-Item -LiteralPath $license -Destination (Join-Path $licenses 'Dobby.txt')
        $notice += @('', "Dobby $($definition.dobby.version) - Apache-2.0", $definition.dobby.url, 'License: licenses/Dobby.txt')
    }
    [IO.File]::WriteAllText((Join-Path $loader 'THIRD-PARTY-NOTICES.txt'), ($notice -join "`n") + "`n", [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText((Join-Path $loader 'runtime.json'), ($definition | ConvertTo-Json -Depth 5) + "`n", [Text.UTF8Encoding]::new($false))
}
