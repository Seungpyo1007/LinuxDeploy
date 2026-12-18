# Testing on a real computer

Everything below has passed in a virtual machine (`tools/vm-test`). This
plan covers what a virtual machine cannot show: the firmware, Wi-Fi, the
graphics and the buttons of a real device. It is written for the first
target, the ASUS ROG Flow Z13 (2025), and fits other computers as well.
On that device, rounds 1 to 4 have passed: in round 4 Arch Linux with
Hyprland was installed over Wi-Fi, the boot menu appeared, and Windows
still starts. Rounds 5 and 6 are open; Bluetooth, the Vulkan driver and
the screen rotation were missing after that installation and have been
added since. In round 3 the one-time entry started the installer, which waited for a
network, recorded `status=failed` at `Connect to the network` and went
back to Windows, 4 minutes 12 seconds after Windows had stopped. Its
kernel found the Wi-Fi chip and the graphics and loaded their firmware.

The rounds go from no risk to more. Each one answers one question, and a
round is only started when the one before it passed. Rounds 0 to 2 leave
Linux uninstalled and can be done on different days.

| Round | Question | Changes the disk | Time |
| --- | --- | --- | --- |
| 0 | Can everything be brought back if it goes wrong? | No | Depends on the backup |
| 1 | Does the practice run pass on this computer? | No | 10 min |
| 2 | Can the real disk be changed and put back? | Yes, undone at once | 10 min |
| 3 | Does the firmware start the installer? | Yes, undone afterwards | 15 min |
| 4 | Does the installation finish over Wi-Fi? | Yes | 30 min |
| 5 | Does the device work in Linux? | - | 30 min |
| 6 | Does removal give Windows everything back? | Yes, undone | 10 min |

## Round 0: a way back

- [ ] Back up the files that matter to **another** device. This is the
      only step that protects against everything else.
- [ ] Make a Windows recovery drive (search Windows for "Recovery Drive";
      a USB stick of 32 GB or more) and start the computer from it once,
      to know that it works and which key opens the boot menu.
- [ ] Device encryption and BitLocker are off, or the recovery key is at
      hand somewhere other than this computer.
- [ ] Secure Boot is off.
- [ ] The charger is connected, and the keyboard is attached.
- [ ] A phone with USB tethering is ready in case Wi-Fi fails.
- [ ] Write down the state before the test, in an elevated PowerShell,
      and keep the file on another device as well:

```powershell
& { Get-Partition -DiskNumber 0 | Format-List PartitionNumber, Type, Offset, Size, Guid; Get-PartitionSupportedSize -DriveLetter C; bcdedit /enum firmware; powercfg /a } | Out-File "$env:USERPROFILE\Documents\before-linuxdeploy.txt"
```

`SizeMin` in that file is how small Windows can become. When `Size` minus
`SizeMin` is less than the space meant for Linux plus 1 GiB, choose less.

## Round 1: practice run

Start `LinuxDeploy.exe` without options and go through the whole wizard
with the answers meant for the real run.

Passed when every stage ends in "Done" or "Not needed", the device
profile is named on the review page, and the Wi-Fi network is offered
there. Nothing has changed on the disk.

## Round 2: change the disk and put it back

From here on the program is started with the lock removed:

```powershell
bin\Release\LinuxDeploy.exe --unlock-disk-writes
```

1. Choose 60 GiB for Linux, press Install, and then **Restart later**.
   Do not restart.
2. Close the program and start it again the same way. It opens on "Linux
   on this computer".
3. Remove Linux.

When the program says Windows cannot be made that small, it has put
everything back already, and it names the file in the way:

| File | What helps |
| --- | --- |
| `\$Extend\$Deleted\...` | Restart Windows; the file was deleted but is still in use |
| `\System Volume Information\{...}` | A snapshot, usually of point-in-time restore. Turn that off in Settings > System > Recovery and wait three days, or delete the snapshots, which cannot be undone |
| Other files that begin with `\$` | Nothing to do by hand; the program moves them itself |

Passed when the program says that everything was undone and
`Get-Partition -DiskNumber 0` shows the same partitions, offsets and
sizes as the file from round 0. Restart Windows once to see that it
still starts.

## Round 3: does the firmware start the installer

The installation is made to stop by itself before it formats anything, so
this round only tests the start.

1. Install as in round 2, but leave the Wi-Fi box on the review page
   **unticked** and plug in no network cable.
2. Press **Restart now** and watch the screen.

| What happens | Meaning |
| --- | --- |
| Text on a black screen, "Connect to the network", and after about three minutes Windows again | **Passed.** The one-time boot entry works |
| Windows starts straight away | The firmware ignored the entry. Nothing is broken; remove Linux and keep the log |
| A Secure Boot message | Secure Boot is on. Turn it off in the firmware settings |
| The time left counts down | It is working; leave it alone |
| Nothing changes for more than five minutes | Take a photo, then hold the power button for ten seconds. The entry was for one start only, so the next start is Windows |

Then start the program and remove Linux. The details of the removal and
the log in `%ProgramData%\LinuxDeploy\logs` now contain lines that begin
with `installer:`; they should say `status=failed` and `step=Connect to
the network`. `status=running` means the computer was switched off during
that step, and "it left no result" that the installer never ran. In both
cases keep `linuxdeploy\kernel.log` from the installer's partition, if it
is there, **before** removing Linux.

## Round 4: install

1. Install as in round 3, this time **with** the Wi-Fi box ticked.
2. Press **Restart now** and leave the computer alone.

Passed when the boot menu appears with Arch Linux and Windows, and the
login screen accepts the password. When the installer stops instead, it
goes back to Windows by itself; remove Linux and read the `installer:`
lines. If the step is "Connect to the network", repeat with the phone's
USB tethering: that tells a Wi-Fi problem from any other.

Before anything else, choose Windows in the boot menu once and check that
it starts.

The menu itself has only met the firmware of a virtual machine, which has
no driver for a mouse or touch. Look at these as well:

| Check | When it fails |
| --- | --- |
| The manufacturer's logo dims and the two disks rise, without a flicker | Note what is seen; a film with a phone helps |
| The movement is smooth and takes about a second | Note how long it takes |
| A finger on a disk starts that system | The firmware may have no touch driver; use the keyboard |
| The arrow keys and Enter work with the keyboard attached | Wait five seconds: Linux starts by itself |
| The menu does not appear, or stops | Hold the power button for ten seconds, open the firmware's own boot menu and choose "Arch Linux" (GRUB) or "Windows Boot Manager" |

## Round 5: the device in Linux

A Linux from an earlier version is brought up to date first, with the
command in the README.

| Check | How |
| --- | --- |
| Drivers | `linuxdeploy-hardware` shows `[OK]` for each part |
| Start | The messages scroll by after choosing Linux in the boot menu |
| Guide | Opens at the first login; its buttons open what they name |
| Looks | One setup installed, the keyboard layout and Korean or Japanese input still work, and going back |
| Rotation | The picture, touch and the pen turn with the device |
| Nothing failed while starting | `systemctl --failed` is empty |
| Installation log | `sudo grep -i warning /var/log/linuxdeploy-install.log` |
| Space | `lsblk`: the root partition has the size chosen, no 2 GiB partition is left |
| Wi-Fi | Connected without being asked for the password |
| Graphics | `glxinfo -B` (package `mesa-utils`) names the AMD GPU, not `llvmpipe` |
| Screen | Right resolution and refresh rate, readable scale |
| Keys | Brightness, volume, mute, keyboard light |
| Touch | Touchscreen, touchpad, three-finger gesture |
| Sound | Speakers, microphone, Bluetooth headphones |
| Power | Battery level shown; `asusctl profile` lists the profiles |
| Sleep | Close for five minutes, open again: Wi-Fi, sound and touch still work |
| Keyboard taken off | Detach and attach it again |
| Clock | Right in Linux, and still right in Windows afterwards |

A check that fails here is a matter for the device profile, not a reason
to stop.

## Round 6: remove

Start Windows from the boot menu, start the program as in round 2 and
remove Linux. Passed when the partitions match the file from round 0, the
computer starts Windows without showing a boot menu, and Fast Startup has
its earlier setting.

## When to stop

Stop and do not repeat the round when

- the removal reports that something could not be undone,
- Windows does not start, or asks for a recovery key,
- a partition that is not one of the three new ones has changed.

Do not delete partitions by hand in that state: the journal in
`%ProgramData%\LinuxDeploy` records what was made, and the removal can be
tried again. If Windows does not start at all, use the recovery drive from
round 0.

## What to keep

`%ProgramData%\LinuxDeploy\logs`, the file from round 0, and a photo of
the screen wherever something unexpected appears. Read the logs before
attaching them to an issue: they can contain the computer's name and the
names of its networks.
