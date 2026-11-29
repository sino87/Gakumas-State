#requires -Version 7.6

function Add-PackageLicenses([string]$Package, [string]$ProjectRoot, [string]$Product) {
    $stateRoot = Split-Path -Parent $PSScriptRoot
    $catalog = @{}
    foreach ($root in @($stateRoot, $ProjectRoot) | Select-Object -Unique) {
        $directory = Join-Path $root 'licenses'
        foreach ($entry in (Get-Content -LiteralPath (Join-Path $directory 'packages.json') -Raw | ConvertFrom-Json -AsHashtable)) {
            $entry.directory = $directory
            $catalog["$($entry.id)/$($entry.version)"] = $entry
        }
    }
    $used = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $ledgers = @(Get-ChildItem -LiteralPath $Package -Filter '*.packages.txt' -Recurse -File)
    if (!$ledgers.Count) { throw 'Published dependency inventories are missing.' }
    foreach ($ledger in $ledgers) {
        foreach ($line in [IO.File]::ReadAllLines($ledger.FullName)) {
            if ($line.Trim() -and $line -ne '/') { [void]$used.Add($line.Trim()) }
        }
    }
    foreach ($file in Get-ChildItem -LiteralPath $Package -Filter '*.deps.json' -Recurse -File | Where-Object FullName -notmatch '[\\/]loader[\\/]') {
        $deps = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json -AsHashtable
        foreach ($key in $deps.libraries.Keys) {
            if ($deps.libraries[$key].type -eq 'package') { [void]$used.Add($key) }
        }
    }
    $licenses = Join-Path $Package 'licenses'
    [void][IO.Directory]::CreateDirectory($licenses)
    $notice = [Collections.Generic.List[string]]::new()
    $notice.Add('Third-party components distributed with this package, including dependencies embedded in executables.')
    foreach ($key in @($used) | Sort-Object) {
        if (!$catalog.ContainsKey($key)) { throw "Unregistered distributed dependency: $key" }
        $entry = $catalog[$key]
        $notice.Add("`n$key - $($entry.license)`n$($entry.source)")
        foreach ($name in $entry.files) {
            $source = Join-Path $entry.directory $name
            if ((Get-FileHash -LiteralPath $source).Hash -cne $entry.hashes[$name]) { throw "License SHA-256 does not match: $key / $name" }
            Copy-Item -LiteralPath $source -Destination (Join-Path $licenses $name) -Force
            $notice.Add("License: licenses/$name")
        }
    }
    if (!$used.Count) { throw 'Published dependency inventories are empty.' }
    $runtimeNotices = [IO.File]::ReadAllText((Join-Path $Package 'payload\loader\THIRD-PARTY-NOTICES.txt'))
    $notice.Add("`n$runtimeNotices")
    Get-ChildItem -LiteralPath (Join-Path $Package 'payload\loader\licenses') -File | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination $licenses -Force
    }
    Copy-Item -LiteralPath (Join-Path $ProjectRoot 'LICENSE') -Destination (Join-Path $Package 'LICENSE')
    [IO.File]::WriteAllText((Join-Path $Package 'THIRD-PARTY-NOTICES.txt'), ($notice -join "`n") + "`n", [Text.UTF8Encoding]::new($false))
    $prefix = if ($Product -eq 'rpc') { 'bridge' } else { 'cli' }
    $destination = Join-Path $Package "payload\$prefix"
    Copy-Item -LiteralPath $licenses -Destination (Join-Path $destination 'licenses') -Recurse
    foreach ($name in 'LICENSE', 'THIRD-PARTY-NOTICES.txt') { Copy-Item -LiteralPath (Join-Path $Package $name) -Destination $destination }
    foreach ($ledger in $ledgers) { Remove-Item -LiteralPath $ledger.FullName }
}

function Test-PackageLicenses([string]$Package) {
    $manifest = Get-Content -LiteralPath (Join-Path $Package 'manifest.json') -Raw | ConvertFrom-Json
    $prefix = if ($manifest.product -eq 'rpc') { 'bridge' } else { 'cli' }
    foreach ($file in $manifest.files | Where-Object { $_.path -like "$prefix/licenses/*" -or $_.path -in "$prefix/LICENSE", "$prefix/THIRD-PARTY-NOTICES.txt" }) {
        $relative = $file.path.Substring($prefix.Length + 1)
        if ((Get-FileHash -LiteralPath (Join-Path $Package $relative)).Hash -cne $file.sha256) { throw "Distribution license mismatch: $relative" }
    }
}
