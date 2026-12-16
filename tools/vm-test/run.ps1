# Starts one VM run without a window and waits for it to end. Needs QEMU
# with the Windows Hypervisor Platform. -Mode helper boots the live image's
# kernel with a script fetched from the tftp folder; -Mode disk boots the
# disk through the firmware, as the real computer would. -Window opens a
# window to use the VM by hand; closing it switches the VM off.
param([ValidateSet('helper', 'disk')][string]$Mode = 'disk', [string]$Script = 'prep.sh', [string]$Log = 'serial.log',
    [switch]$NoReboot, [int]$Qmp = 0, [string]$Disk = 'disk.raw', [string]$Format = 'raw', [string]$Vars = 'vars.fd', [switch]$NoNet, [switch]$Audio,
    [switch]$Window, [int]$Width = 1600, [int]$Height = 1000, [int]$Memory = 4096, [string]$Rtc = 'localtime',
    [string]$WorkDir = (Join-Path $env:TEMP 'LinuxDeploy.vm'),
    [string]$Iso = (Get-ChildItem "$env:ProgramData\LinuxDeploy\cache\*.iso" | Sort-Object Name | Select-Object -Last 1).FullName)
$ErrorActionPreference = 'Stop'
$vm = (Resolve-Path $WorkDir).Path
$qemu = "$env:ProgramFiles\qemu"
$iso = $Iso
$uuid = [IO.File]::ReadAllText((Join-Path $vm 'uuid.txt')).Trim()
$fw = ($vm -replace '\\', '/')

$a = @(
    '-accel', 'whpx,kernel-irqchip=off', '-machine', 'q35', '-cpu', 'max', '-m', "$Memory", '-smp', '4',
    '-drive', "if=pflash,format=raw,readonly=on,file=$qemu\share\edk2-x86_64-code.fd",
    '-drive', "if=pflash,format=raw,file=$vm\$Vars",
    '-drive', "file=$vm\$Disk,format=$Format,if=none,id=d0", '-device', 'nvme,drive=d0,serial=ld0',
    '-rtc', "base=$Rtc", '-serial', "file:$vm\$Log", '-monitor', 'none'
)
if ($Window) {
    # A tablet instead of a mouse: the pointer leaves the window freely.
    $a += @('-display', 'gtk,zoom-to-fit=on', '-vga', 'none', '-device', "VGA,xres=$Width,yres=$Height,vgamem_mb=64",
        '-device', 'qemu-xhci', '-device', 'usb-tablet')
}
else { $a += @('-display', 'none', '-vga', 'std', '-device', 'qemu-xhci', '-device', 'usb-tablet') }
if ($NoNet) { $a += @('-nic', 'none') } else { $a += @('-netdev', "user,id=n0,tftp=$fw/tftp", '-device', 'virtio-net-pci,netdev=n0') }
if ($Mode -eq 'helper') {
    $a += @('-cdrom', $iso, '-kernel', "$vm\vmlinuz-linux", '-initrd', "$vm\initramfs-linux.img", '-append',
        "archisobasedir=arch archisosearchuuid=$uuid script=tftp://10.0.2.2/$Script console=tty0 console=ttyS0", '-no-reboot')
}
if ($NoReboot) { $a += '-no-reboot' }
# A sound card that plays into nothing, so the volume keys have something to turn.
if ($Audio) { $a += @('-audiodev', 'none,id=a0', '-device', 'intel-hda', '-device', 'hda-output,audiodev=a0') }
if ($Qmp -gt 0) { $a += @('-qmp', "tcp:127.0.0.1:$Qmp,server=on,wait=off") }
$quoted = $a | ForEach-Object { if ($_ -match '[\s"]') { '"' + ($_ -replace '"', '\"') + '"' } else { $_ } }
$p = Start-Process "$qemu\qemu-system-x86_64.exe" -ArgumentList ($quoted -join ' ') -PassThru -WindowStyle $(if ($Window) { 'Normal' } else { 'Hidden' }) `
    -RedirectStandardError (Join-Path $vm 'qemu.err')
"pid $($p.Id)"
