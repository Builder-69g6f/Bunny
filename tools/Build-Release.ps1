param([string]$Version = '1.0.10', [string]$IsccPath = '', [switch]$SkipTests)
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Use a three-part stable version.' }
$workspace = [IO.Path]::GetFullPath((Split-Path $PSScriptRoot -Parent))
$publish = Join-Path $workspace ('artifacts\publish\' + $Version + '\win-x64')
$installer = Join-Path $workspace ('artifacts\installer\Bunny-Setup-' + $Version + '-win-x64.exe')
if (Test-Path -LiteralPath $installer) { throw 'Installer already exists. Use a new version or archive the earlier artifact before rebuilding.' }
if (-not $SkipTests) {
    & dotnet run --project (Join-Path $workspace 'tests\Bunny.Tests') -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Regression checks failed.' }
    & dotnet run --project (Join-Path $workspace 'tests\Bunny.WindowsChecks') -c Release -- --settings-smoke
    if ($LASTEXITCODE -ne 0) { throw 'Native checks failed.' }
    foreach ($checkName in @('--settings-shortcut-smoke','--clipboard-smoke')) {
        & dotnet run --project (Join-Path $workspace 'tests\Bunny.WindowsChecks') -c Release -- $checkName
        if ($LASTEXITCODE -ne 0) { throw ('Native check failed: ' + $checkName) }
    }
}
& dotnet publish (Join-Path $workspace 'src\Bunny.App\Bunny.App.csproj') -c Release -r win-x64 --self-contained true -o $publish -p:Version=$Version -p:DebugType=None -p:DebugSymbols=false -p:PublishSingleFile=false -p:PublishTrimmed=false
if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
# Keep the DLL resource identity; rename just the native app host to the product's launcher name.
Move-Item -LiteralPath (Join-Path $publish 'Bunny.App.exe') -Destination (Join-Path $publish 'Bunny.exe') -Force
Copy-Item -LiteralPath (Join-Path $workspace 'LICENSE') -Destination $publish
Copy-Item -LiteralPath (Join-Path $workspace 'docs\THIRD-PARTY-NOTICES.txt') -Destination (Join-Path $publish 'THIRD-PARTY-NOTICES.txt')
$assets = Get-Content -LiteralPath (Join-Path $workspace 'src\Bunny.App\obj\project.assets.json') -Raw | ConvertFrom-Json
$runtime = Get-Content -LiteralPath (Join-Path $publish 'Bunny.App.runtimeconfig.json') -Raw | ConvertFrom-Json
foreach ($framework in $runtime.runtimeOptions.includedFrameworks) {
    $packageName = ($framework.name + '.Runtime.win-x64').ToLowerInvariant()
    $package = $null
    foreach ($cacheRoot in $assets.packageFolders.PSObject.Properties.Name) {
        $candidate = Join-Path (Join-Path $cacheRoot $packageName) $framework.version
        if (Test-Path -LiteralPath $candidate) { $package = $candidate; break }
    }
    if (-not $package) { throw ('Missing runtime notices for ' + $packageName) }
    $license = if ($framework.name -eq 'Microsoft.NETCore.App') { 'LICENSE.TXT' } else { 'LICENSE' }
    Copy-Item -LiteralPath (Join-Path $package $license) -Destination (Join-Path $publish ($framework.name + '-LICENSE.txt'))
    $notice = Join-Path $package 'THIRD-PARTY-NOTICES.TXT'
    if (Test-Path -LiteralPath $notice) { Copy-Item -LiteralPath $notice -Destination (Join-Path $publish ($framework.name + '-NOTICES.txt')) }
}
$forbidden = Get-ChildItem -LiteralPath $publish -Recurse -File | Where-Object { $_.Name -match '(credentials|settings\.json|backend-health|provider-scoreboard|Bunny\.Tests|Bunny\.WindowsChecks)' -or $_.Extension -in @('.env','.dpapi','.wav','.m4a','.pdb') }
if ($forbidden) { throw 'Package contains unexpected private/test/debug data.' }
$packageCheck = Start-Process -FilePath (Join-Path $publish 'Bunny.exe') -ArgumentList '--package-check' -WindowStyle Hidden -Wait -PassThru
if ($packageCheck.ExitCode -ne 0) { throw 'Packaged resources/prompts failed verification.' }
if (-not $IsccPath) {
    $candidates = @((Join-Path $workspace 'artifacts\toolchain\InnoSetup\ISCC.exe'), 'C:\Program Files (x86)\Inno Setup 7\ISCC.exe', 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe', 'C:\Program Files\Inno Setup 7\ISCC.exe')
    $IsccPath = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
}
if (-not $IsccPath) { throw 'Install Inno Setup or pass -IsccPath.' }
& $IsccPath ('/DAppVersion=' + $Version) ('/DPublishDir=' + $publish) (Join-Path $workspace 'installer\Bunny.iss')
if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }
$manifest = Get-ChildItem -LiteralPath $publish -Recurse -File | Sort-Object FullName | ForEach-Object { [ordered]@{ Path=$_.FullName.Substring($publish.Length+1); Bytes=$_.Length; SHA256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash } }
ConvertTo-Json -InputObject @($manifest) -Depth 4 | Set-Content -LiteralPath (Join-Path (Split-Path $installer) ('Bunny-' + $Version + '-manifest.json')) -Encoding utf8
$hash = (Get-FileHash -LiteralPath $installer -Algorithm SHA256).Hash
Set-Content -LiteralPath ($installer + '.sha256') -Value ($hash + '  ' + [IO.Path]::GetFileName($installer)) -Encoding ascii
& (Join-Path $PSScriptRoot 'Export-Source.ps1') -Version $Version
& (Join-Path $PSScriptRoot 'Clear-OldReleaseArtifacts.ps1') -Version $Version
Write-Output ('Installer: ' + $installer)
Write-Output ('SHA256: ' + $hash)
Write-Output 'Local unsigned build. No GitHub commit, push or release was performed.'
