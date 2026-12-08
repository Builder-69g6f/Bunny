param([string]$Version='1.0.7')
$ErrorActionPreference='Stop'
$workspace=[IO.Path]::GetFullPath((Split-Path $PSScriptRoot -Parent))
$installer=Join-Path $workspace ('artifacts\installer\Bunny-Setup-'+$Version+'-win-x64.exe')
$root=Join-Path $workspace ('artifacts\installer-smoke\'+[Guid]::NewGuid().ToString('N'))
$app=Join-Path $root 'App'
$group='Bunny Installer Check '+[Guid]::NewGuid().ToString('N')
New-Item -ItemType Directory -Path $root -Force | Out-Null
$productionAppPath='HKCU:\Software\Microsoft\Windows\CurrentVersion\App Paths\Bunny.Production.exe'
$run='HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if(Test-Path $productionAppPath){throw 'Production is already installed. Run this smoke check in a disposable Windows account.'}
$existingStartup=(Get-ItemProperty -Path $run -Name 'Bunny.Production' -ErrorAction SilentlyContinue).'Bunny.Production'
if($existingStartup){throw 'Production startup already configured. Run this in a disposable account.'}
$personalAppPath='HKCU:\Software\Microsoft\Windows\CurrentVersion\App Paths\Bunny.exe'
$personalBefore=if(Test-Path $personalAppPath){(Get-ItemProperty -Path $personalAppPath).'(default)'}else{$null}
$personalRunBefore=(Get-ItemProperty -Path $run -Name 'Bunny' -ErrorAction SilentlyContinue).Bunny
$args=@('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/CURRENTUSER',('/DIR="'+$app+'"'),('/GROUP="'+$group+'"'),('/LOG="'+(Join-Path $root 'install.log')+'"'))
$setup=Start-Process -FilePath $installer -ArgumentList $args -WindowStyle Hidden -Wait -PassThru
if($setup.ExitCode-ne 0){throw 'Silent current-user installation failed.'}
$uninstaller=Join-Path $app 'unins000.exe'
try{
    if((Get-Content -LiteralPath (Join-Path $app 'install-scope.txt') -Raw).Trim()-ne 'user'){throw 'Wrong install scope.'}
    if((Get-ItemProperty -Path $productionAppPath).'(default)'-ne(Join-Path $app 'Bunny.exe')){throw 'App Paths missing.'}
    $startup=(Get-ItemProperty -Path $run -Name 'Bunny.Production').'Bunny.Production'
    if($startup-notlike('*'+$app+'*--background')){throw 'Sign-in registration missing.'}
    $shortcut=Join-Path ([Environment]::GetFolderPath('Programs')) 'Bunny\Bunny.lnk'
    if(-not(Test-Path -LiteralPath $shortcut)){throw 'Start menu launcher missing.'}
    $link=(New-Object -ComObject WScript.Shell).CreateShortcut($shortcut)
    if($link.TargetPath-ne(Join-Path $app 'Bunny.exe')-or$link.Arguments){throw 'Launcher does not perform a normal Settings launch.'}
    $check=Start-Process -FilePath (Join-Path $app 'Bunny.exe') -ArgumentList '--package-check' -WindowStyle Hidden -Wait -PassThru
    if($check.ExitCode-ne 0){throw 'Installed app resource check failed.'}
    $sentinel=Join-Path $app 'upgrade-preservation-check.txt'
    Set-Content -LiteralPath $sentinel -Value 'Disposable installer check. No API keys.' -Encoding ascii
    $upgrade=Start-Process -FilePath $installer -ArgumentList $args -WindowStyle Hidden -Wait -PassThru
    if($upgrade.ExitCode-ne 0-or-not(Test-Path -LiteralPath $sentinel)){throw 'Upgrade failed or removed unrelated data.'}
    $entries=Get-ChildItem 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall' | Where-Object {$_.PSChildName-eq'{876092DA-E79E-4DE8-A8F2-44237C0A73BC}_is1'}
    if(@($entries).Count-ne 1){throw 'Upgrade created duplicate uninstall registrations.'}
    Remove-Item -LiteralPath $sentinel
    Write-Output 'PASS current-user install, installed resource hashes, startup, App Paths, Start menu and in-place upgrade.'
}
finally{
    if(Test-Path -LiteralPath $uninstaller){
        $uninstallArgs=@('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',('/LOG="'+(Join-Path $root 'uninstall.log')+'"'))
        $removed=Start-Process -FilePath $uninstaller -ArgumentList $uninstallArgs -WindowStyle Hidden -Wait -PassThru
        if($removed.ExitCode-ne 0){throw 'Smoke uninstall failed.'}
    }
}
if(Test-Path -LiteralPath $app){throw 'Empty application folder was not removed after uninstall.'}
Write-Output 'PASS uninstall removes the generated scope marker and empty application directory.'
if(Test-Path $productionAppPath){throw 'Production App Paths was not removed.'}
if((Get-ItemProperty -Path $run -Name 'Bunny.Production' -ErrorAction SilentlyContinue).'Bunny.Production'){throw 'Production startup was not removed.'}
$personalAfter=if(Test-Path $personalAppPath){(Get-ItemProperty -Path $personalAppPath).'(default)'}else{$null}
$personalRunAfter=(Get-ItemProperty -Path $run -Name 'Bunny' -ErrorAction SilentlyContinue).Bunny
if($personalAfter-ne$personalBefore-or$personalRunAfter-ne$personalRunBefore){throw 'Personal registration changed.'}
Write-Output 'PASS uninstall removed production registrations and preserved personal registration.'
# A second uninstall must preserve an unrelated file without retaining Bunny's scope marker.
$second=Start-Process -FilePath $installer -ArgumentList $args -WindowStyle Hidden -Wait -PassThru
if($second.ExitCode-ne 0){throw 'Second test installation failed.'}
$keep=Join-Path $app 'user-added-file.txt'
Set-Content -LiteralPath $keep -Value 'Must be preserved.' -Encoding ascii
$secondUninstall=Start-Process -FilePath (Join-Path $app 'unins000.exe') -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -WindowStyle Hidden -Wait -PassThru
if($secondUninstall.ExitCode-ne 0-or-not(Test-Path -LiteralPath $keep)-or(Test-Path -LiteralPath (Join-Path $app 'install-scope.txt'))){throw 'Unrelated-file preservation failed.'}
Write-Output 'PASS unrelated file is preserved; generated scope marker is removed.'
Write-Output ('Smoke logs: '+$root)
