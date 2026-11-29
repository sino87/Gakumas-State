#requires -Version 7.6
. (Join-Path $PSScriptRoot 'RuntimePayload.ps1')
. (Join-Path $PSScriptRoot 'PackageLicenses.ps1')

function Invoke-Dotnet([string[]]$Arguments) {
    Push-Location (Split-Path -Parent $PSScriptRoot)
    try {
        & dotnet @Arguments | Out-Host
        if ($LASTEXITCODE -ne 0) { throw 'dotnet failed.' }
    }
    finally { Pop-Location }
}

function Write-ReleaseManifest([string]$Package, [string]$Product, [string]$Version, [string]$StateCommit) {
    $payload = Join-Path $Package 'payload'
    $files = @(Get-ChildItem -LiteralPath $payload -File -Force -Recurse | ForEach-Object {
        [ordered]@{ path = [IO.Path]::GetRelativePath($payload, $_.FullName).Replace('\', '/'); sha256 = (Get-FileHash -LiteralPath $_.FullName).Hash }
    })
    $byPath = @{}
    foreach ($file in $files) { $byPath[$file.path] = $file }
    [string[]]$paths = @($byPath.Keys)
    [Array]::Sort($paths, [StringComparer]::Ordinal)
    $files = @($paths | ForEach-Object { $byPath[$_] })
    $runtimeVersion = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $payload 'probe\GakumasIl2CppProbe.dll')).Version.ToString(3)
    $runtimeLines = @("version $runtimeVersion", 'contract 1') + @($files | Where-Object { $_.path -cmatch '^(probe|loader)/' } | ForEach-Object { "$($_.path) $($_.sha256)" })
    $runtimeId = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes(($runtimeLines -join "`n")))).Substring(0, 16).ToLowerInvariant()
    $setupHashes = @(Get-ChildItem -LiteralPath $Package -File | Sort-Object Name | ForEach-Object { "$($_.Name) $((Get-FileHash -LiteralPath $_.FullName).Hash)" })
    $lines = @("product $Product", "version $Version", "stateCommit $StateCommit") + $setupHashes + @($files | ForEach-Object { "$($_.path) $($_.sha256)" })
    $id = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes(($lines -join "`n")))).Substring(0, 16).ToLowerInvariant()
    [ordered]@{ product = $Product; id = $id; version = $Version; runtimeId = $runtimeId; runtimeVersion = $runtimeVersion;
        readerContract = 1; stateCommit = $StateCommit; files = $files } |
        ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Package 'manifest.json') -Encoding utf8NoBOM
}

function New-ReleaseZip([string]$Package, [string]$OutputDirectory) {
    $output = [IO.Directory]::CreateDirectory([IO.Path]::GetFullPath($OutputDirectory)).FullName
    $zipPath = Join-Path $output ((Split-Path -Leaf $Package) + '.zip')
    $temporary = Join-Path $output ([Guid]::NewGuid().ToString('N') + '.tmp')
    try {
        [IO.Compression.ZipFile]::CreateFromDirectory($Package, $temporary, [IO.Compression.CompressionLevel]::Optimal, $true)
        [IO.File]::Move($temporary, $zipPath)
    }
    finally { if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary } }
    Get-Item -LiteralPath $zipPath
}
