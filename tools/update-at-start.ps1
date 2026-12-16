# Lets a Linux that an earlier LinuxDeploy installed bring itself up to date
# at its next start, without anything to type there. Needs administrator
# rights. Only writes next to the boot menu on the Linux boot partition:
# the two scripts, and menu.conf with one more kernel parameter. The old
# menu.conf is kept, and Linux puts it back before it does anything else.
#
#   tools\update-at-start.ps1          prepares the update
#   tools\update-at-start.ps1 -Undo    takes it back
#
# -Folder names a copy of the folder to work on instead, for tests.
param([switch]$Undo, [string]$Folder = '', [string]$Version = 'develop', [string]$Report = '')
$ErrorActionPreference = 'Stop'
$utf8 = New-Object Text.UTF8Encoding($false)
$parameter = ' systemd.run="/bin/bash /boot/EFI/LinuxDeploy/update-at-start.sh" systemd.run_success_action=reboot systemd.run_failure_action=reboot'
$names = 'update-at-start.sh', 'update-linux.sh'

function Set-Update([string]$folder) {
    $menu = Join-Path $folder 'menu.conf'; $before = "$menu.before"; $mark = Join-Path $folder 'update-version'
    if ($Undo) {
        if (Test-Path -LiteralPath $before) { Copy-Item -LiteralPath $before $menu -Force; Remove-Item -LiteralPath $before -Force }
        foreach ($name in $names + 'update-version') { $file = Join-Path $folder $name; if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file -Force } }
        return 'The update is taken back. Linux starts as before.'
    }

    $text = [IO.File]::ReadAllText($menu)
    if ($text.Contains('systemd.run=')) { return 'The update is already prepared.' }
    if ([regex]::Matches($text, '(?m)^options=root=\S+').Count -ne 1 -or $text.Contains("`r")) { throw 'menu.conf does not look as expected. Nothing was changed.' }

    foreach ($name in $names) {
        $script = [IO.File]::ReadAllText((Join-Path $PSScriptRoot $name)).Replace("`r`n", "`n")
        [IO.File]::WriteAllText((Join-Path $folder $name), $script, $utf8)
        if ([IO.File]::ReadAllText((Join-Path $folder $name)) -cne $script) { throw "$name was not written correctly." }
    }
    [IO.File]::WriteAllText($mark, "$Version`n", $utf8)
    Copy-Item -LiteralPath $menu $before -Force

    # Last, because only this makes the next start a different one.
    $changed = [regex]::Replace($text, '(?m)^(options=[^\n]*?) *$', { param($m) $m.Groups[1].Value + $parameter })
    try {
        [IO.File]::WriteAllText($menu, $changed, $utf8)
        if ([IO.File]::ReadAllText($menu) -cne $changed) { throw 'menu.conf was not written correctly.' }
    }
    catch { Copy-Item -LiteralPath $before $menu -Force; throw }
    'Prepared. Choose Arch Linux at the next start; it updates and restarts by itself.'
}

try {
    if ($Folder) { $result = Set-Update $Folder }
    else {
        $type = '{c12a7328-f81f-11d2-ba4b-00a0c93ec93b}'
        $system = (Get-Partition -DriveLetter $env:SystemDrive[0]).DiskNumber
        $result = $null
        # The other partition of this type starts Windows; it has no such file and is only looked at.
        foreach ($partition in @(Get-Partition -DiskNumber $system | Where-Object { $_.GptType -eq $type })) {
            $mount = Join-Path $env:TEMP ('ld-' + [Guid]::NewGuid().ToString('N')); New-Item -ItemType Directory $mount | Out-Null
            $volume = $partition.AccessPaths | Where-Object { $_ -like '\\?\Volume*' } | Select-Object -First 1
            if (-not $volume) { Remove-Item $mount; continue }
            mountvol.exe $mount $volume | Out-Null
            if ($LASTEXITCODE -ne 0) { Remove-Item $mount; continue }
            try { if (Test-Path "$mount\EFI\LinuxDeploy\menu.conf") { $result = Set-Update "$mount\EFI\LinuxDeploy"; $number = $partition.PartitionNumber } }
            finally { mountvol.exe $mount /D | Out-Null; if (-not (Get-ChildItem $mount -Force -ErrorAction SilentlyContinue)) { Remove-Item $mount } }
            if ($result) { $result += " (partition $number)"; break }
        }
        if (-not $result) { throw 'The boot partition of Linux was not found. Nothing was changed.' }
    }
}
catch { $result = "FAILED: $($_.Exception.Message)" }
if ($Report) { [IO.File]::WriteAllText($Report, $result, $utf8) }
$result
if ($result -like 'FAILED*') { exit 1 }
