#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$directory = Join-Path $root 'locales\app'
$english = (Get-Content -LiteralPath (Join-Path $directory 'en.json') -Raw | ConvertFrom-Json -AsHashtable).strings
$files = @(Get-ChildItem -LiteralPath $directory -Filter '*.json' -File | Sort-Object Name)
foreach ($required in 'en', 'ja', 'zh-CN') {
    if ($required -cnotin $files.BaseName) { throw "Required locale is missing: $required" }
}
foreach ($file in $files) {
    $code = $file.BaseName
    [void][Globalization.CultureInfo]::GetCultureInfo($code)
    $locale = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json -AsHashtable
    if (!$locale.nativeName -or (Compare-Object @($english.Keys | Sort-Object) @($locale.strings.Keys | Sort-Object))) {
        throw "Locale keys do not match: $code"
    }
    foreach ($key in $english.Keys) {
        if ($locale.strings[$key] -isnot [string] -or !$locale.strings[$key]) { throw "Empty translation: $code / $key" }
        $expected = @([regex]::Matches($english[$key], '\{\w+\}').Value | Sort-Object -Unique)
        $actual = @([regex]::Matches($locale.strings[$key], '\{\w+\}').Value | Sort-Object -Unique)
        if ([string]::Join(',', $expected) -cne [string]::Join(',', $actual)) { throw "Translation arguments do not match: $code / $key" }
    }
}
$sourceRoots = @((Join-Path $root 'src\GakumasState'), (Join-Path $root 'src\GakumasStateSetup'),
    (Join-Path $root 'src\GakumasInstallation'), (Join-Path $root 'src\GakumasStateLocalization'))
foreach ($file in Get-ChildItem -LiteralPath $sourceRoots -Filter '*.cs' -Recurse -File | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' }) {
    foreach ($match in [regex]::Matches([IO.File]::ReadAllText($file.FullName), '"((?:ui|setup|package|file|cli|tui)\.[a-zA-Z]+)"')) {
        if (!$english.ContainsKey($match.Groups[1].Value)) { throw "Unknown translation key: $($match.Groups[1].Value)" }
    }
}
Write-Host "Locales validated: $($files.BaseName -join ', ') ($($english.Count) keys)."
