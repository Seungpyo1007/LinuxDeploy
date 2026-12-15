# Host side of the Windows test: a VM with Windows 11 in which LinuxDeploy
# makes a real installation and removes it again (see guest.ps1).
#
#   windows.ps1 -Step install   puts Windows on a new disk from an evaluation
#                               image; guest.ps1 then installs Linux
#   windows.ps1 -Step start     starts the VM again from its disk
#
# The steps of a whole run:
#   1. -Step install. Windows PE puts the image on the disk (apply.cmd),
#      Windows sets itself up and logs on, guest.ps1 runs LinuxDeploy's
#      stages for real and restarts, the installer installs Arch Linux and
#      the VM ends up at the Linux login prompt.
#   2. back.ps1 in a second console: back to Windows through the boot menu.
#      guest.ps1 removes Linux, reports GUEST-DONE and this script returns.
#
# With -Phase window guest.ps1 installs nothing and only reports: the test
# then uses LinuxDeploy's own window in the VM, started from the Run box as
#   C:\ld\LinuxDeploy.exe --unlock-disk-writes
# and driven with ..\keys.ps1 and ..\click.ps1.
#
# Under the Windows Hypervisor Platform a restart of the guest can hang, so
# the VM ends whenever the guest restarts and this script starts it again.
# The guest cannot tell that from a restart: the firmware settings are kept
# in a file. The script returns when guest.ps1 reports that it has finished
# or stopped, or after the first run with -Once.
#
# The program is taken from the Release build: the Debug build of the native
# library needs debug runtime files a fresh Windows does not have.
#
# The VM runs without a window. Watch it with
#   ..\screen.ps1 -Port 4451 -WorkDir <work folder> -Name win.png
# type into it with ..\keys.ps1 -Port 4451, and read what guest.ps1 reports
# in the serial logs (win-serial-<run>.log in the work folder).
param([ValidateSet('install', 'start')][string]$Step = 'start',
    [string]$WorkDir = (Join-Path $env:TEMP 'LinuxDeploy.vm'),
    [string]$WindowsIso = (Join-Path $WorkDir 'win\win11-eval.iso'),
    [string]$Configuration = 'Release', [ValidateSet('install', 'window')][string]$Phase = 'install', [string]$Log = 'win-serial', [int]$Qmp = 4451, [switch]$Once)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $WorkDir | Out-Null
$vm = (Resolve-Path $WorkDir).Path
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$qemu = "$env:ProgramFiles\qemu"
$screen = Join-Path $PSScriptRoot '..\screen.ps1'

$base = @(
    '-accel', 'whpx', '-machine', 'q35', '-cpu', 'Skylake-Client-v1,-x2apic', '-m', '8192', '-smp', '4',
    '-drive', "if=pflash,format=raw,readonly=on,file=$qemu\share\edk2-x86_64-code.fd",
    '-drive', "if=pflash,format=raw,file=$vm\vars-win.fd",
    '-drive', "file=$vm\win.qcow2,format=qcow2,if=none,id=d0", '-device', 'nvme,drive=d0,serial=ld0',
    '-nic', 'user,model=e1000e', '-device', 'qemu-xhci', '-device', 'usb-tablet',
    '-rtc', 'base=localtime', '-display', 'none', '-vga', 'std', '-monitor', 'none', '-no-reboot',
    '-qmp', "tcp:127.0.0.1:$Qmp,server=on,wait=off"
)
$media = @()

if ($Step -eq 'install') {
    $folder = Join-Path $vm 'win-media'
    if (Test-Path $folder) { Remove-Item $folder -Recurse -Force -Confirm:$false }
    New-Item -ItemType Directory -Force (Join-Path $folder 'ld') | Out-Null
    Copy-Item (Join-Path $PSScriptRoot 'autounattend.xml') $folder
    Copy-Item (Join-Path $PSScriptRoot 'guest.ps1'), (Join-Path $PSScriptRoot 'setup.cmd'), (Join-Path $PSScriptRoot 'apply.cmd') (Join-Path $folder 'ld')
    & (Join-Path $repo 'tools\build.ps1') -Configuration $Configuration -Package (Join-Path $folder 'ld')

    [IO.File]::WriteAllText((Join-Path $folder 'ld\phase.txt'), $Phase)

    if (Test-Path "$vm\win.qcow2") { Remove-Item "$vm\win.qcow2" -Force -Confirm:$false }
    & "$qemu\qemu-img.exe" create -f qcow2 "$vm\win.qcow2" 100G | Out-Null
    Copy-Item "$qemu\share\edk2-i386-vars.fd" "$vm\vars-win.fd" -Force
    Get-ChildItem $vm -Filter "$Log-*.log" | Remove-Item -Force -Confirm:$false

    $media = @('-drive', "file=$WindowsIso,media=cdrom,readonly=on",
        '-drive', "driver=vvfat,dir=$folder,rw=off,if=none,id=u0", '-device', 'usb-storage,drive=u0,removable=on')
}

$run = @(Get-ChildItem $vm -Filter "$Log-*.log").Count
while ($true) {
    $run++
    $serial = "$vm\$Log-$run.log"
    $a = $base + @('-serial', "file:$serial") + $media
    $quoted = $a | ForEach-Object { if ($_ -match '[\s"]') { '"' + ($_ -replace '"', '\"') + '"' } else { $_ } }
    $p = Start-Process "$qemu\qemu-system-x86_64.exe" -ArgumentList ($quoted -join ' ') -PassThru -WindowStyle Hidden
    "run $run, pid $($p.Id), $(Get-Date -Format HH:mm:ss)"

    if ($media.Count -gt 0) {
        # The image asks for a key press before it starts from the DVD.
        Start-Sleep 3
        foreach ($try in 1..25) {
            try { & $screen -Port $Qmp -WorkDir $vm -Command '{"execute":"send-key","arguments":{"keys":[{"type":"qcode","data":"ret"}]}}' | Out-Null } catch { }
            Start-Sleep 1
        }
    }

    $p.WaitForExit()
    $media = @()
    if ($Once) { break }
    if (Select-String -Path $serial -Pattern 'GUEST-(DONE|STOPPED|ERROR)' -Quiet) { break }
    Start-Sleep 2
}
