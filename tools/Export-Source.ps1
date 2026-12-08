param([Parameter(Mandatory=$true)][string]$Version)
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Use a three-part stable version.' }
$workspace = [IO.Path]::GetFullPath((Split-Path $PSScriptRoot -Parent))
$sourceRoot = Join-Path $workspace 'artifacts\source'
$staging = Join-Path $sourceRoot ('Bunny-Source-' + $Version)
$archive = $staging + '.zip'
if ((Test-Path -LiteralPath $staging) -or (Test-Path -LiteralPath $archive)) { throw 'Source artifact already exists; refusing overwrite.' }
New-Item -ItemType Directory -Path $staging -Force | Out-Null
$rootFiles = @('README.md','LICENSE','.gitignore','.gitattributes','Bunny.slnx','Directory.Build.props','global.json')
$files = @(Get-ChildItem -LiteralPath $workspace -File -Force | Where-Object { $_.Name -in $rootFiles })
# local-context is intentionally absent: private planning notes are never exported.
foreach ($folder in @('src','tests','docs','tools','installer','.github')) {
    $files += @(Get-ChildItem -LiteralPath (Join-Path $workspace $folder) -File -Recurse -Force | Where-Object {
        $_.FullName -notmatch '[\\/](bin|obj|Sessions)[\\/]' -and $_.Name -notmatch '^(credentials|settings\.json|backend-health|provider-scoreboard|\.env)' -and $_.Extension -notin @('.wav','.m4a','.dpapi','.pdb')
    })
}
$manifest = @()
foreach ($file in $files) {
    $relative = $file.FullName.Substring($workspace.Length + 1)
    $destination = Join-Path $staging $relative
    New-Item -ItemType Directory -Path (Split-Path $destination -Parent) -Force | Out-Null
    Copy-Item -LiteralPath $file.FullName -Destination $destination
    $manifest += [ordered]@{ Path=$relative; SHA256=(Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash }
}
ConvertTo-Json -InputObject @($manifest) -Depth 4 | Set-Content -LiteralPath (Join-Path $staging 'source-manifest.json') -Encoding utf8
Compress-Archive -LiteralPath $staging -DestinationPath $archive -CompressionLevel Optimal
$hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash
Set-Content -LiteralPath ($archive + '.sha256') -Value ($hash + '  ' + [IO.Path]::GetFileName($archive)) -Encoding ascii
Write-Output ('Source: ' + $archive + ' (' + $files.Count + ' files)')
