param([Parameter(Mandatory=$true)][string]$Version)
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Use a three-part stable version.' }
$workspace = [IO.Path]::GetFullPath((Split-Path $PSScriptRoot -Parent))
$artifactRoot = [IO.Path]::GetFullPath((Join-Path $workspace 'artifacts'))
$installer = Join-Path $artifactRoot ('installer\Bunny-Setup-' + $Version + '-win-x64.exe')
$checksum = $installer + '.sha256'
$manifestPath = Join-Path $artifactRoot ('installer\Bunny-' + $Version + '-manifest.json')
$publish = Join-Path $artifactRoot ('publish\' + $Version + '\win-x64')
$source = Join-Path $artifactRoot ('source\Bunny-Source-' + $Version + '.zip')
foreach ($required in @($installer,$checksum,$manifestPath,$source,($source+'.sha256'))) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) { throw ('Latest artifact missing; old releases kept: ' + $required) }
}
if ((Get-FileHash -LiteralPath $installer -Algorithm SHA256).Hash -ne (Get-Content -LiteralPath $checksum -Raw).Split(' ')[0]) { throw 'Latest installer hash mismatch; old releases kept.' }
if ((Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash -ne (Get-Content -LiteralPath ($source+'.sha256') -Raw).Split(' ')[0]) { throw 'Latest source hash mismatch; old releases kept.' }
foreach ($entry in (Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json)) {
    $file = [IO.Path]::GetFullPath((Join-Path $publish $entry.Path))
    if (-not $file.StartsWith($publish + [IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) { throw 'Unsafe manifest path.' }
    if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $entry.SHA256) { throw 'Latest runtime hash mismatch; old releases kept.' }
}
$targets = @()
foreach ($entry in Get-ChildItem -LiteralPath $artifactRoot -Force) {
    if ($entry.Name -in @('installer','publish','source','toolchain')) { continue }
    if ($entry.Name -like ('production-' + $Version + '-*')) { continue }
    $targets += $entry
}
foreach ($folder in @('installer','publish','source')) {
    foreach ($entry in Get-ChildItem -LiteralPath (Join-Path $artifactRoot $folder) -Force) {
        $keep = if ($folder -eq 'publish') { $entry.Name -eq $Version }
            elseif ($folder -eq 'installer') { $entry.Name -in @(('Bunny-Setup-'+$Version+'-win-x64.exe'),('Bunny-Setup-'+$Version+'-win-x64.exe.sha256'),('Bunny-'+$Version+'-manifest.json')) }
            else { $entry.Name -in @(('Bunny-Source-'+$Version),('Bunny-Source-'+$Version+'.zip'),('Bunny-Source-'+$Version+'.zip.sha256'),('Bunny-Source-'+$Version+'-manifest.json')) }
        if (-not $keep) { $targets += $entry }
    }
}
# Verify every absolute deletion target before any deletion. Only generated production
# artifacts are eligible. Source, installed programs, personal releases and compiler stay outside scope.
$verified = @()
foreach ($target in $targets) {
    $resolved = (Resolve-Path -LiteralPath $target.FullName).ProviderPath
    if (-not $resolved.StartsWith($artifactRoot + [IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) { throw 'Cleanup target escaped production artifacts.' }
    if ($resolved -eq (Join-Path $artifactRoot 'toolchain') -or $target.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) { throw 'Unsafe cleanup target.' }
    if ($target.PSIsContainer -and @(Get-ChildItem -LiteralPath $resolved -Recurse -Force -Attributes ReparsePoint).Count) { throw 'Cleanup target contains a reparse point.' }
    $verified += $resolved
}
foreach ($resolved in $verified) { Remove-Item -LiteralPath $resolved -Recurse -Force }
Write-Output ('Kept production ' + $Version + '; removed ' + $verified.Count + ' older artifact files/folders. Compiler retained.')
