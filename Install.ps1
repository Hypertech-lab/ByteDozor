#Requires -RunAsAdministrator
[CmdletBinding()]
param([switch]$Service, [switch]$StartInTray, [switch]$RemoveService)
$ErrorActionPreference='Stop'
if (![Environment]::Is64BitProcess) {throw "Open 64-bit PowerShell."}
$name='ByteDozorMonitor'
$folder=Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'ByteDozor'
$exe=Join-Path $folder 'ByteDozor.exe'
$flag=Join-Path $folder 'service.enabled'
$source=Join-Path $PSScriptRoot 'win-x64'
$data=Join-Path $folder 'Data'
$existing=Get-Service -Name $name -ErrorAction SilentlyContinue
if (Test-Path -LiteralPath $folder) {
    if ((Get-Item -LiteralPath $folder).Attributes -band [IO.FileAttributes]::ReparsePoint) {throw 'Invalid target'}
    if (!(Test-Path -LiteralPath (Join-Path $folder 'installed.marker'))) { throw "Target folder is not a ByteDozor installation." }
}
if ($existing) {
    $info=Get-CimInstance Win32_Service -Filter "Name='ByteDozorMonitor'"
    if ($info.PathName -ne ('"'+$exe+'" --service')) {throw "Service name is already in use."}
    Stop-Service -Name $name -ErrorAction Stop
}
if ($RemoveService) {
    if ($existing) {
        & "$env:WINDIR\System32\sc.exe" delete $name
        if ($LASTEXITCODE -ne 0) {throw "Service removal failed"}
    }
    if (Test-Path -LiteralPath $flag) {Remove-Item -LiteralPath $flag}
    if (Get-ScheduledTask -TaskName 'ByteDozor-UI' -ErrorAction SilentlyContinue) {
        $task=Get-ScheduledTask -TaskName 'ByteDozor-UI'
        if ($task.Actions.Execute -eq $exe) {Unregister-ScheduledTask -TaskName 'ByteDozor-UI' -Confirm:$false}
    }
    Write-Host "Background service and startup disabled. History and firewall rules are unchanged."
    return
}
if (!(Test-Path -LiteralPath (Join-Path $source 'ByteDozor.exe'))) {throw 'Missing win-x64 folder'}
if (!(Test-Path -LiteralPath $folder)) {
    New-Item -ItemType Directory -Path $folder | Out-Null
    New-Item -ItemType File -Path (Join-Path $folder 'installed.marker') | Out-Null
}
if (Get-Process -Name ByteDozor -ErrorAction SilentlyContinue) {throw 'Exit ByteDozor from the tray before installing.'}
Get-ChildItem -LiteralPath $source | ForEach-Object {
    if ($_.Name -in @('Data','service.enabled','installed.marker') -or ($_.Attributes -band [IO.FileAttributes]::ReparsePoint)) {throw 'Invalid package'}
    Copy-Item -LiteralPath $_.FullName -Destination $folder -Recurse -Force
}
if (!(Test-Path -LiteralPath $data)) {
    New-Item -ItemType Directory -Path $data | Out-Null
    $acl=Get-Acl -LiteralPath $data
    $acl.SetAccessRuleProtection($true,$false)
    foreach ($sid in 'S-1-5-18','S-1-5-32-544') {
        $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new([Security.Principal.SecurityIdentifier]::new($sid),'FullControl','ContainerInherit,ObjectInherit','None','Allow'))
    }
    Set-Acl -LiteralPath $data -AclObject $acl
    foreach ($file in 'traffic.db','traffic.db-wal','traffic.json','settings.json','dbip-country.csv.gz') {
        $from=Join-Path "$env:LOCALAPPDATA\ByteDozor" $file
        if (Test-Path -LiteralPath $from -PathType Leaf) {Copy-Item -LiteralPath $from -Destination $data}
    }
}
if ($Service -or $existing) {
    if (!$existing) {
        New-Service -Name $name -DisplayName 'БайтДозор' -BinaryPathName ('"'+$exe+'" --service') -StartupType Automatic | Out-Null
    }
    Set-Content -LiteralPath $flag -Value '1'
    Start-Service -Name $name
}
$shortcut=(New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path ([Environment]::GetFolderPath('Programs')) 'БайтДозор.lnk'))
$shortcut.TargetPath=$exe
$shortcut.WorkingDirectory=$folder
$shortcut.Save()
if ($StartInTray) {
    $user=[Security.Principal.WindowsIdentity]::GetCurrent().Name
    $action=New-ScheduledTaskAction -Execute $exe -Argument '--tray' -WorkingDirectory $folder
    $trigger=New-ScheduledTaskTrigger -AtLogOn -User $user
    $principal=New-ScheduledTaskPrincipal -UserId $user -RunLevel Highest -LogonType Interactive
    $task=Get-ScheduledTask -TaskName 'ByteDozor-UI' -ErrorAction SilentlyContinue
    if ($task -and $task.Actions.Execute -ne $exe) {throw 'Task name is taken.'}
    $options=New-ScheduledTaskSettingsSet -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
    Register-ScheduledTask -TaskName 'ByteDozor-UI' -Action $action -Trigger $trigger -Principal $principal -Settings $options -Force | Out-Null
}
Write-Host "Installed: $exe"
