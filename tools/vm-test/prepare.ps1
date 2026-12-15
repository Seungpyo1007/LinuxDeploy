# Builds what the VM test needs in the work folder: the live image's kernel,
# the files LinuxDeploy would put on the staging partition, a script that
# lays out a disk like a Windows computer's, and an empty disk image.
# The image is the one a practice run of LinuxDeploy downloaded.
param([string]$Desktop = 'none', [string]$Locale = 'ko_KR', [string]$Keyboard = 'kr', [string]$Profile = 'asus-rog-flow-z13-2025', [string]$Configuration = 'Debug', [string]$Password = 'vm-test-only', [string[]]$Programs = @('firefox'), [string]$ProgramsFile = '', [string[]]$Hardware = @(),
    [string]$WorkDir = (Join-Path $env:TEMP 'LinuxDeploy.vm'),
    [string]$Iso = (Get-ChildItem "$env:ProgramData\LinuxDeploy\cache\*.iso" | Sort-Object Name | Select-Object -Last 1).FullName)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $WorkDir | Out-Null
$vm = (Resolve-Path $WorkDir).Path
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$iso = $Iso
$qemu = "$env:ProgramFiles\qemu"
$tftp = Join-Path $vm 'tftp'
if (Test-Path $tftp) { Remove-Item $tftp -Recurse -Force -Confirm:$false }
New-Item -ItemType Directory -Force (Join-Path $tftp 'staged') | Out-Null
Copy-Item (Join-Path $PSScriptRoot 'inspect.sh') $tftp

$copy = Join-Path $vm 'app'
New-Item -ItemType Directory -Force $copy | Out-Null
Copy-Item "$repo\bin\$Configuration\LinuxDeploy.Engine.exe", "$repo\bin\$Configuration\LinuxDeploy.Core.dll" $copy -Force
$asm = [Reflection.Assembly]::LoadFile((Join-Path $copy 'LinuxDeploy.Engine.exe'))
function T($name) { $asm.GetType($name, $true) }

$MiB = 1MB; $GiB = 1GB
function New-Part($number, $offsetMiB, $sizeMiB, $type) {
    $p = [Activator]::CreateInstance((T 'LinuxDeploy.Engine.Platform.PartitionInfo'))
    $p.Number = $number; $p.Offset = [long]$offsetMiB * $MiB; $p.Size = [long]$sizeMiB * $MiB
    $p.Type = [Guid]$type; $p.Id = [Guid]::NewGuid()
    $p
}
$esp     = New-Part 1 1     100   'c12a7328-f81f-11d2-ba4b-00a0c93ec93b'
$boot    = New-Part 4 10357 1024  'c12a7328-f81f-11d2-ba4b-00a0c93ec93b'
$root    = New-Part 5 11381 22528 '0fc63daf-8483-4772-8e79-3d69d8477de4'
$staging = New-Part 6 33909 2048  'ebd0a0a2-b9e5-4433-87c0-68b6b72699c7'

$plan = [Activator]::CreateInstance((T 'LinuxDeploy.Engine.Install.InstallPlan'))
$plan.UserName = 'hsp'
$plan.PasswordHash = (T 'LinuxDeploy.Engine.Security.Sha512Crypt').GetMethod('Hash', [type[]]@([string])).Invoke($null, @($Password))
$plan.ComputerName = 'vmtest'; $plan.Locale = $Locale; $plan.TimeZone = 'Asia/Seoul'; $plan.Keyboard = $Keyboard
$plan.Desktop = $Desktop; $plan.FileSystem = 'ext4'; $plan.DeviceProfile = $Profile; $plan.LinuxBytes = 24 * $GiB
$plan.HardwarePackages = $Hardware
$catalog = (T 'LinuxDeploy.Engine.Programs.ProgramCatalog').GetMethod('BuiltIn').Invoke($null, @())
if ($ProgramsFile) { $catalog.AddFile((Resolve-Path $ProgramsFile).Path) }
$picked = @(); $browser = $null
foreach ($group in $catalog.Groups) {
    foreach ($program in $group.Programs) {
        if ($program.Id -notin $Programs -or ($Desktop -eq 'none' -and $program.NeedsDesktop)) { continue }
        $picked += $program
        if ($group.Id -eq 'browser' -and -not $browser) { $browser = $program }
    }
}
$chosen = [Array]::CreateInstance((T 'LinuxDeploy.Engine.Programs.ProgramEntry'), $picked.Count)
for ($i = 0; $i -lt $picked.Count; $i++) { $chosen.SetValue($picked[$i], $i) }
(T 'LinuxDeploy.Engine.Install.PlanBuilder').GetMethod('AddPrograms').Invoke($null, @($plan, $chosen, $browser))

$reader = [Activator]::CreateInstance((T 'LinuxDeploy.Engine.Payload.IsoReader'), @($iso))
try {
    $files = $reader.Files
    $uuid = ($files | Where-Object { $_.Path -match '^boot/[^/]+\.uuid$' } | Select-Object -First 1).Path -replace '^boot/|\.uuid$', ''
    foreach ($name in 'vmlinuz-linux', 'initramfs-linux.img') {
        $file = $reader.Find("arch/boot/x86_64/$name")
        [IO.File]::WriteAllBytes((Join-Path $vm $name), $reader.ReadAll($file))
    }

    $request = [Activator]::CreateInstance((T 'LinuxDeploy.Engine.Providers.StagingRequest'))
    $request.Plan = $plan
    $paths = New-Object 'System.Collections.Generic.List[string]'
    foreach ($f in $files) { $paths.Add($f.Path) }
    $request.ImagePaths = $paths
    $request.ReadImageFile = [Func[string, byte[]]] { param($path) $reader.ReadAll($reader.Find($path)) }
    $request.LinuxBoot = $boot; $request.LinuxRoot = $root; $request.Staging = $staging; $request.WindowsEfi = $esp
    $provider = [Activator]::CreateInstance((T 'LinuxDeploy.Engine.Providers.Arch.ArchProvider'))
    $content = $provider.BuildStaging($request)
    $label = $reader.VolumeLabel
}
finally { $reader.Dispose() }

$list = New-Object Text.StringBuilder
foreach ($pair in $content.Files.GetEnumerator()) {
    $target = Join-Path (Join-Path $tftp 'staged') ($pair.Key -replace '/', '\')
    New-Item -ItemType Directory -Force (Split-Path -Parent $target) | Out-Null
    [IO.File]::WriteAllBytes($target, $pair.Value)
    [void]$list.Append($pair.Key + "`n")
}
[IO.File]::WriteAllText((Join-Path $tftp 'files.txt'), $list.ToString(), (New-Object Text.UTF8Encoding($false)))

function D($p) { $p.Id.ToString('D').ToLowerInvariant() }
$prep = @"
#!/usr/bin/env bash
exec > /dev/ttyS0 2>&1
set -x
D=/dev/nvme0n1
sgdisk -Z `$D
sgdisk -a 2048 \
  -n 1:1M:+100M -t 1:ef00 -u 1:$(D $esp) \
  -n 2:101M:+16M -t 2:0c01 \
  -n 3:117M:+10240M -t 3:0700 \
  -n 4:10357M:+1024M -t 4:ef00 -u 4:$(D $boot) \
  -n 5:11381M:+22528M -t 5:8300 -u 5:$(D $root) \
  -n 6:33909M:+2048M -t 6:0700 -u 6:$(D $staging) \
  -n 7:35957M:+900M -t 7:2700 `$D || echo PREP-FAILED sgdisk
partprobe `$D; udevadm settle
mkfs.fat -F 32 -n WINESP `${D}p1
mount -t vfat `${D}p1 /mnt && mkdir -p /mnt/EFI/Microsoft/Boot && echo placeholder > /mnt/EFI/Microsoft/Boot/bootmgfw.efi && umount /mnt
mkfs.fat -F 32 -n '$label' `${D}p6 || echo PREP-FAILED mkfs
mount -t vfat `${D}p6 /mnt || { echo PREP-FAILED mount; systemctl poweroff; exit 1; }
set +x
cp -r /run/archiso/bootmnt/. /mnt/ || echo PREP-FAILED copy
curl -sf tftp://10.0.2.2/files.txt -o /tmp/files.txt || echo PREP-FAILED list
while read -r path; do
  mkdir -p "/mnt/`$(dirname "`$path")"
  curl -sf "tftp://10.0.2.2/staged/`$path" -o "/mnt/`$path" || echo "PREP-FAILED fetch `$path"
  echo "staged `$path"
done < /tmp/files.txt
set -x
before="`$(efibootmgr | sed -n 's/^BootOrder: //p')"
efibootmgr --create --disk `$D --part 6 --label 'LinuxDeploy installer' --loader '$($content.BootLoaderPath)' > /dev/null || echo PREP-FAILED entry
number="`$(efibootmgr | sed -n 's/^Boot\([0-9A-F]\{4\}\)\*\{0,1\} LinuxDeploy installer.*/\1/p' | head -n 1)"
if [ -n "`$before" ]; then efibootmgr --bootorder "`$before" > /dev/null; else efibootmgr --delete-bootorder > /dev/null; fi
efibootmgr --bootnext "`$number" > /dev/null || echo PREP-FAILED bootnext
efibootmgr
sgdisk -p `$D
ls /mnt /mnt/linuxdeploy /mnt/loader/entries
sync; umount /mnt
echo PREP-DONE
systemctl poweroff
"@
[IO.File]::WriteAllText((Join-Path $tftp 'prep.sh'), $prep.Replace("`r`n", "`n"), (New-Object Text.UTF8Encoding($false)))

$disk = Join-Path $vm 'disk.raw'
if (Test-Path $disk) { Remove-Item $disk -Force -Confirm:$false }
& "$qemu\qemu-img.exe" create -f raw $disk 36G | Out-Null
Copy-Item "$qemu\share\edk2-i386-vars.fd" (Join-Path $vm 'vars.fd') -Force
[IO.File]::WriteAllText((Join-Path $vm 'uuid.txt'), $uuid)
"uuid $uuid, label $label, loader $($content.BootLoaderPath), staged files $($content.Files.Count)"
