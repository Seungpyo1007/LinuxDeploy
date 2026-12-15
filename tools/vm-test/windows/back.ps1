# Takes the Windows test VM from the installed Linux back to Windows: logs
# in with the test account, restarts, and picks the last entry of the boot
# menu, which is Windows. Run it while windows.ps1 is waiting and the VM
# shows the Linux login prompt; guest.ps1 then removes Linux again.
param([int]$Qmp = 4451, [string]$User = 'hsp', [string]$Password = 'vm-test-only')
$ErrorActionPreference = 'Stop'
$keys = Join-Path $PSScriptRoot '..\keys.ps1'

& $keys -Port $Qmp -Text $User
Start-Sleep 2
& $keys -Port $Qmp -Text $Password
Start-Sleep 4
& $keys -Port $Qmp -Text 'systemctl reboot'

# The VM ends and windows.ps1 starts it again. Any key stops the menu's
# countdown; End moves to its last entry.
foreach ($try in 1..30) {
    Start-Sleep 1
    try { & $keys -Port $Qmp -Combo end } catch { }
}

& $keys -Port $Qmp -Combo ret
