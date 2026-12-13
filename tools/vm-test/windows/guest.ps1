# Runs inside the test VM, elevated, at every logon. The first time it makes
# a real installation with LinuxDeploy's own stages (the lock is opened, which
# is what this throwaway VM is for) and restarts into the installer. The next
# time Windows starts, after Linux was installed, it removes Linux again. The
# step is the word in C:\ld\phase.txt. With the word "window" it changes
# nothing itself: the test drives LinuxDeploy's own window from the host, and
# this script reports what happens to the disk. Everything is written to the
# VM's serial port, which the host keeps as a log file, and to C:\ld\log.txt.
$ErrorActionPreference = 'Stop'
$phaseFile = 'C:\ld\phase.txt'
$phase = if (Test-Path $phaseFile) { (Get-Content $phaseFile -TotalCount 1).Trim() } else { 'install' }

$reporterSource = @'
using System;
using System.IO;
using System.IO.Ports;
using LinuxDeploy.App.Install;

public sealed class VmReporter : IInstallReporter
{
    private static readonly object Gate = new object();
    private static SerialPort port;

    public static void Out(string line)
    {
        lock (Gate)
        {
            string text = DateTime.Now.ToString("HH:mm:ss") + " " + line;
            File.AppendAllText(@"C:\ld\log.txt", text + "\r\n");
            try
            {
                if (port == null)
                {
                    port = new SerialPort("COM1", 115200);
                    port.Open();
                }

                port.WriteLine(text);
            }
            catch (Exception)
            {
                // The log file still has it.
            }
        }
    }

    public void StageChanged(string stageId, StageState state) { Out("stage " + stageId + " " + state); }

    public void Progress(string stageId, double fraction, string detail) { }

    public void Log(string line) { Out("log " + line); }
}
'@

function Say($text) { [VmReporter]::Out($text) }

function Show-State($title) {
    Say "=== $title"
    Get-Partition -DiskNumber 0 | Sort-Object Offset | ForEach-Object {
        Say ("partition {0} offset {1} size {2} type {3} id {4} letter [{5}] system {6} boot {7}" -f `
            $_.PartitionNumber, $_.Offset, $_.Size, $_.GptType, $_.Guid, $_.DriveLetter, $_.IsSystem, $_.IsBoot)
    }
    Say ("fast startup: " + (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Power').HiberbootEnabled)
    (bcdedit /enum firmware) | Where-Object { $_ -match '^(identifier|description|displayorder|bootsequence|\s+\{)' } | ForEach-Object { Say "firmware $_" }
    $journal = Join-Path $env:ProgramData 'LinuxDeploy\journal.json'
    if (Test-Path $journal) { Get-Content $journal | ForEach-Object { Say "journal $_" } } else { Say 'journal: none' }
}

try {
    # Add-Type only takes a path as a reference when it ends in .dll, and the
    # reporter only finds the program again when both are files side by side.
    Copy-Item 'C:\ld\LinuxDeploy.exe' 'C:\ld\LinuxDeploy.dll' -Force
    Add-Type -ReferencedAssemblies 'C:\ld\LinuxDeploy.dll' -TypeDefinition $reporterSource `
        -OutputAssembly 'C:\ld\VmReporter.dll' -OutputType Library
    $asm = [Reflection.Assembly]::LoadFrom('C:\ld\LinuxDeploy.dll')
    [void][Reflection.Assembly]::LoadFrom('C:\ld\VmReporter.dll')
    $env:PATH = "C:\ld;$env:PATH"

    Say "phase $phase"
    if ($phase -eq 'done') { return }

    if ($phase -eq 'window') {
        # The window starts an elevated copy of itself, and Windows asks
        # first on a screen the test cannot reach. In this VM administrators
        # are elevated without being asked.
        Set-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' ConsentPromptBehaviorAdmin 0
        Show-State 'READY FOR THE WINDOW'
        Say 'GUEST-READY'

        $logs = Join-Path $env:ProgramData 'LinuxDeploy\logs'
        $journal = Join-Path $env:ProgramData 'LinuxDeploy\journal.json'
        $told = @{}
        $seen = $null
        while ($true) {
            Start-Sleep 5
            if (Test-Path $logs) {
                foreach ($file in Get-ChildItem $logs -File | Sort-Object LastWriteTime) {
                    $lines = @(Get-Content $file.FullName)
                    $from = [int]$told[$file.Name]
                    if ($lines.Count -gt $from) {
                        $lines | Select-Object -Skip $from | ForEach-Object { Say "app $_" }
                        $told[$file.Name] = $lines.Count
                    }
                }
            }

            $now = ((Get-Partition -DiskNumber 0 | Sort-Object Offset | ForEach-Object { "$($_.Offset):$($_.Size)" }) -join ' ') +
                " journal $(if (Test-Path $journal) { (Get-Item $journal).Length } else { 'none' })"
            if ($null -ne $seen -and $now -ne $seen) { Show-State 'CHANGED' }
            $seen = $now
        }
    }

    $install = 'LinuxDeploy.App.Install'
    $options = [System.Collections.Generic.List[string]]::new()
    $options.Add('--unlock-disk-writes')
    $asm.GetType("$install.Safety", $true).GetMethod('Configure').Invoke($null, [object[]](, $options))
    $factory = $asm.GetType("$install.InstallFactory", $true)
    $reporter = [VmReporter]::new()

    if ($phase -eq 'install') {
        # The installer image is downloaded, so the network has to be up.
        foreach ($try in 1..60) {
            if (Test-Connection -ComputerName archlinux.org -Count 1 -Quiet) { break }
            Start-Sleep 5
        }

        Show-State 'BEFORE THE INSTALLATION'
        $plan = [Activator]::CreateInstance($asm.GetType("$install.InstallPlan", $true))
        $plan.UserName = 'hsp'
        $plan.PasswordHash = $asm.GetType('LinuxDeploy.App.Security.Sha512Crypt', $true).GetMethod('Hash', [type[]]@([string])).Invoke($null, @('vm-test-only'))
        $plan.ComputerName = 'vmtest'; $plan.Locale = 'ko_KR'; $plan.TimeZone = 'Asia/Seoul'; $plan.Keyboard = 'kr'
        $plan.Desktop = 'none'; $plan.FileSystem = 'ext4'; $plan.DeviceProfile = ''
        $plan.LinuxBytes = 30GB
        $plan.WindowsVolumeBytes = (Get-Volume -DriveLetter C).Size
        $plan.TurnOffFastStartup = $true

        $result = $factory.GetMethod('Run').Invoke($null, @($plan, $false, $reporter, [Threading.CancellationToken]::None))
        Say "RESULT install: $($result.Outcome) $($result.Message)"
        Show-State 'AFTER THE INSTALLATION'
        Set-Content $phaseFile 'remove'
        if ("$($result.Outcome)" -eq 'Completed') {
            Say 'restarting into the installer'
            shutdown /r /t 5
        }
        else {
            Say 'GUEST-STOPPED'
            shutdown /s /t 5
        }
    }
    elseif ($phase -eq 'remove' -or $phase -eq 'remove-anyway') {
        Show-State 'BEFORE THE REMOVAL'

        # Linux removes the installer's partition at its first start. While it
        # is still there, Windows started in place of the installer, and what
        # is on the disk is worth a look before it is removed.
        $journal = Join-Path $env:ProgramData 'LinuxDeploy\journal.json'
        $staging = if (Test-Path $journal) { Get-Content $journal | Where-Object { $_ -match '"kind":"staged","id":"([^"]+)"' } | ForEach-Object { $Matches[1] } }
        if ($phase -eq 'remove' -and $staging -and (Get-Partition -DiskNumber 0 | Where-Object { $_.Guid -eq "{$staging}" })) {
            Say 'GUEST-STOPPED the installer has not run: its partition is still there (phase remove-anyway removes it)'
            shutdown /s /t 5
            return
        }

        $result = $factory.GetMethod('Undo').Invoke($null, @($false, $reporter))
        Say "RESULT remove: $($result.Outcome) $($result.Message)"
        Show-State 'AFTER THE REMOVAL'
        Set-Content $phaseFile 'done'
        Say 'GUEST-DONE'
        shutdown /s /t 5
    }
}
catch {
    $text = "GUEST-ERROR $($_ | Out-String)"
    if ('VmReporter' -as [type]) { Say $text }
    else {
        Add-Content 'C:\ld\log.txt' $text
        try { $port = New-Object IO.Ports.SerialPort 'COM1', 115200; $port.Open(); $port.WriteLine($text); $port.Close() } catch { }
    }

    Set-Content $phaseFile 'done'
    shutdown /s /t 5
}
