# Functional specification

Status: draft. Requirement IDs are stable; reference them in commits and
issues. "Must" is required for the first release (1.0), "should" is wanted
but may slip, "later" is out of scope for 1.0.

## 1. Purpose

LinuxDeploy installs a Linux distribution next to Windows from inside a
running Windows session. The user answers a short wizard; the program
prepares the disk, restarts into the distribution's installer, and the
installer runs unattended. No USB drive and no manual bootloader setup.

It is for people new to Linux, who stop at the boot loader, and for people
who know it well and are tired of doing the same setup again. Installing
Linux with a desktop that is ready to use is the program's task. Changing
the installed system afterwards is not part of it; programs for
that can be chosen (section 10, PRG).

## 2. Scope

### In scope for 1.0

- Dual boot on the disk that holds Windows.
- Arch Linux as the only distribution provider.
- 64-bit x86 computers with UEFI firmware and a GPT system disk.
- Windows 10 22H2 and Windows 11.
- Removing everything again from Windows (rollback).

### Out of scope for 1.0

- Replacing Windows, or installing to a second disk.
- Legacy BIOS boot and MBR disks.
- ARM64.
- Booting the installer with Secure Boot enabled.
- Resizing or moving existing Linux installations.

## 3. Terms

| Term | Meaning |
| --- | --- |
| Provider | Module that knows one distribution: image source, verification, boot parameters, unattended configuration |
| Device profile | Optional hardware-specific additions applied after the base install |
| Staging partition | Temporary FAT32 partition holding the installer files |
| Plan | The complete, ordered list of changes derived from the wizard answers |
| Dry run | Executing a plan with every write replaced by a log entry. The interface calls it a practice run |
| Journal | File that records every finished change with what is needed to undo it |

## 4. User flow

The wizard has six steps. Back is always available until step 6 starts
writing. Each step maps to one screen in the design draft.

| Step | Screen | Purpose | Leaves when |
| --- | --- | --- | --- |
| 1 | System check | Show preflight results | No check is blocked |
| 2 | Distribution | Pick distribution and download mirror | A provider is selected |
| 3 | Setup | Account, computer name, language, time zone, keyboard, desktop | All fields validate |
| 4 | Disk | Choose how much space Linux gets | Size is within limits |
| 5 | Review | Show the plan and ask for confirmation | Backup box ticked, Install pressed |
| 6 | Install | Download, verify, stage, restart | Restart, or failure |

A separate **Manage** view covers the wizard while the journal records
changes from an earlier run (section 12).

### Welcome and introduction

Shown before step 1 on every start.

| ID | Requirement |
| --- | --- |
| ONB-1 | Must ask for the display language first, pre-selected from the Windows display language |
| ONB-2 | Must offer English, Korean and Japanese, and switch immediately without a restart |
| ONB-3 | Must keep a language switcher reachable from every screen |
| ONB-4 | Must show a three-part introduction: what the program does, that Windows and personal files stay, and that a failed install returns to Windows |
| ONB-5 | Must let the user skip the introduction and open it again later with the "?" button; skipping still stops at the mode choice |
| ONB-6 | Must offer two modes on the last introduction page: Simple, which asks only for account details and the Linux size and uses recommended values, and Advanced, which shows every step and option |
| ONB-7 | Simple mode must still show the review step with every change before installing |

### Plain language

| ID | Requirement |
| --- | --- |
| TXT-1 | Screens must describe things by their effect; technical terms appear only under "Details" |
| TXT-2 | Every choice must have a short explanation of what it means and who it suits |
| TXT-3 | Every warning or blocked check must offer step-by-step help to resolve it |
| TXT-4 | The review step must show what starting the computer will look like after installation |
| TXT-5 | All user-visible text must come from the language files; none may be hard-coded |

## 5. System check (step 1)

All checks are read-only and run without elevation.

| ID | Requirement | Result when not met |
| --- | --- | --- |
| PRE-1 | Must detect UEFI boot | Blocked |
| PRE-2 | Must detect a GPT system disk | Blocked |
| PRE-3 | Must detect Secure Boot state | Blocked if enabled, warning if unknown |
| PRE-4 | Must detect BitLocker state of the Windows volume | Warning if on or suspended, blocked while converting |
| PRE-5 | Must detect Fast Startup | Warning; turned off during install |
| PRE-6 | Must require 51 GiB free on the Windows volume: the smallest Linux size, its boot partition and the space Windows keeps (DSK-2) | Blocked |
| PRE-7 | Must report the EFI system partition size | Warning under 300 MiB |
| PRE-8 | Must detect power source and battery level | Warning on battery; the hard limit is enforced by INS-11 |
| PRE-9 | Must offer "Check again" without restarting the program | n/a |
| PRE-10 | Must write the same results as text with `--preflight-report <file>` | n/a |
| PRE-11 | Should detect pending Windows updates that require a restart | Warning |
| PRE-12 | Should detect an existing Linux installation or foreign boot entries | Warning |
| PRE-13 | Should detect the computer model and match a device profile | Informational |

PRE-1 to PRE-10 are implemented.

## 6. Distribution (step 2)

| ID | Requirement |
| --- | --- |
| DST-1 | Must list providers with name, short description and availability |
| DST-2 | Must show providers that are planned but not available as disabled |
| DST-3 | Must let the user pick a download mirror, defaulting to automatic selection |
| DST-4 | Must show the image version and size before download |
| DST-5 | Should reuse an already downloaded and verified image from the cache |

### Provider contract

A provider supplies:

| ID | Requirement |
| --- | --- |
| PRV-1 | Image URL list (mirrors) and the expected file name |
| PRV-2 | Verification data: the checksum, fetched over HTTPS from the distribution's own site and not from the mirror. Later: the signing key fingerprint, pinned in the program |
| PRV-3 | Paths of kernel and initial ramdisk inside the image, and the kernel command line |
| PRV-4 | A generator that turns the wizard answers into unattended installer input |
| PRV-5 | The list of desktops and options it supports |
| PRV-6 | A post-install hook point for device profiles |

Preflight, staging, boot entries and rollback must not contain
provider-specific code.

## 7. Setup (step 3)

| ID | Requirement |
| --- | --- |
| SET-1 | Must collect user name, password (entered twice) and computer name |
| SET-2 | Must validate user name (lowercase, starts with a letter, at most 32 characters) and computer name (letters, digits, hyphen, at most 63 characters) |
| SET-3 | Must never write the plain-text password to disk; only a salted hash leaves memory |
| SET-4 | Must collect language, time zone and keyboard layout, pre-filled from Windows settings |
| SET-5 | Must offer the desktops the provider supports, plus "no desktop" |
| SET-6 | A desktop that is only a window manager (Hyprland) must be installed ready to use: a bar, a program launcher, a terminal, a lock screen, notifications, sound, Bluetooth, a login screen, and an input method when the language is Korean or Japanese. Its settings are plain files in the new user's home folder |
| SET-6 | Must offer the matching device profile, enabled by default, when one exists |
| SET-7 | Should offer to give the user administrator rights (sudo), enabled by default |
| SET-8 | Later: additional package selection |

## 8. Disk (step 4)

| ID | Requirement |
| --- | --- |
| DSK-1 | Must show the current layout of the system disk |
| DSK-2 | Must let the user choose the Linux size between 30 GiB and the largest size that leaves Windows 20 GiB free |
| DSK-3 | Must show the resulting layout before anything is changed |
| DSK-4 | Must only ever shrink the Windows volume; no existing partition is deleted, moved or formatted |
| DSK-5 | Must always create a dedicated Linux boot partition (1 GiB); the existing EFI system partition is never written to |
| DSK-6 | Must offer ext4 (default) and Btrfs for the root file system |
| DSK-7 | Later: encryption of the Linux root partition. The option is shown as unavailable, because the installer would need the passphrase in clear text |
| DSK-8 | Must explain when Windows cannot shrink as far as requested (unmovable files), name the file in the way and offer the achievable size. For a file that is deleted but still in use, must advise a restart; for a volume snapshot, must say how it goes away and must not delete it |

## 9. Review (step 5)

| ID | Requirement |
| --- | --- |
| REV-1 | Must list every choice from steps 2 to 4 |
| REV-2 | Must list every change that will be made to Windows (shrink, new partitions, boot entry, Fast Startup) |
| REV-3 | Must require the user to confirm that important files are backed up |
| REV-4 | Must show the BitLocker recovery-key reminder when BitLocker is on |
| REV-5 | Must offer "Save plan" to export the plan as a text file |
| REV-6 | Must request elevation only when Install is pressed |
| REV-7 | Must offer to hand the Wi-Fi network Windows is using to the installer, naming the network, unticked by default, and say what is copied where. Only the name is read before Install is pressed |

## 10. Install (step 6)

Stages run in this order. Each stage reports progress and can fail.

| ID | Stage | Requirement |
| --- | --- | --- |
| INS-1 | Download | Must resume interrupted downloads and fall back to another mirror |
| INS-2 | Verify | Must check the SHA-256 checksum; a mismatch stops the install and deletes the file. Later: the PGP signature |
| INS-3 | Prepare Windows | Must turn off Fast Startup. Must refuse a real install while BitLocker is on. Later: suspend BitLocker for one restart instead |
| INS-4 | Shrink | Must shrink the Windows volume by the chosen Linux size plus the Linux boot partition; the staging partition is taken from the Linux size |
| INS-5 | Stage | Must create the Linux boot partition (1 GiB), the Linux root partition and, at the end, the staging partition (2 GiB), and copy the installer files and unattended configuration to the staging partition |
| INS-6 | Boot entry | Must register a boot entry for the staging partition and select it for the next start only, without changing the boot order, so a failed start returns to Windows. The entry names the partition by its place in the partition table on the disk, which is not the number Windows reports for a partition it has just created |
| INS-7 | Restart | Must ask before restarting and allow "Restart later" |
| INS-8 | Cancel | Must allow cancelling at any stage; once the journal has an entry, cancelling runs rollback |
| INS-9 | Journal | Must record every change in a journal file so rollback works after a crash. Changes that cannot be read back afterwards are recorded before they are made |
| INS-10 | Dry run | Must support `--dry-run`, which performs INS-1 and INS-2, reads the real disk layout, builds every file it would copy under `%ProgramData%\LinuxDeploy\dry-run`, and logs the rest. Secrets are left out of those files |
| INS-11 | Power | Must re-check power before INS-3 and refuse to continue on battery under 30% |
| INS-12 | Lock | Until SAF-2 is met, every run must be a dry run unless the program is started with `--unlock-disk-writes` |
| INS-13 | One at a time | Must refuse a real installation while the journal still records an earlier one |

INS-1, INS-2 and INS-10 have been run on hardware. INS-3 to INS-9 have
made real changes in a virtual machine with Windows 11
(`tools/vm-test/windows`), both started from the stages directly and
from the window, which hands the plan to its elevated worker. The
installation has been run on one real computer, an ASUS ROG Flow Z13
(2025); undoing a finished installation there is still to come.

### Unattended installation (inside the installer)

| ID | Requirement |
| --- | --- |
| UNA-1 | Must install without any keyboard input |
| UNA-2 | Must only write to the partitions created in INS-5, found by the identifiers Windows gave them, and only after their size and type match the plan |
| UNA-3 | Must install a boot menu on the Linux boot partition that offers both Linux and Windows, and GRUB as what starts when the menu cannot |
| UNA-4 | Must apply the device profile when one was selected |
| UNA-5 | Must remove the staging partition and give its space to Linux, on the first start of the installed system |
| UNA-6 | Must write a result file and its log to the staging partition at every step and at the end, and show that it is alive while it waits |
| UNA-7 | On failure, must leave Windows as the default boot target: the Linux boot entry is registered as the very last step |
| UNA-8 | Must connect by cable when one is plugged in, otherwise with the Wi-Fi details handed over in REV-7 |
| UNA-9 | Must read the hardware clock as local time, as Windows does, and must leave it in local time, whether the installation succeeds or fails |

### Programs

| ID | Requirement |
| --- | --- |
| PRG-1 | Must offer browsers, AI coding tools and code editors, any number of each, with Firefox ticked |
| PRG-2 | Must take what it offers from a JSON file that users can extend with one of their own ([PROGRAMS.md](PROGRAMS.md)) |
| PRG-3 | Must hold every value of such a file to a strict pattern, and change nothing when the file has a mistake |
| PRG-4 | Must run install scripts only from addresses in the built-in list, as the new user and never as root |
| PRG-5 | Must finish the installation when a program cannot be installed, and name it in the log |
| PRG-6 | Must never ask for, store or pass on the account of an AI tool. Anthropic forbids it for Claude, and the others are treated the same |

The unattended installer has been run in a virtual machine, started by a
boot entry LinuxDeploy made from Windows. On the target device it has
been started the same way and stopped on purpose for want of a network;
a whole installation there is still to come.

## 11. Device profiles

| ID | Requirement |
| --- | --- |
| DEV-1 | Must be data files (JSON) selected by computer manufacturer and model |
| DEV-2 | Must be able to add package repositories, packages, services and kernel parameters |
| DEV-3 | Must ship a profile for the ASUS ROG Flow Z13 (2025): ASUS control tools, power profiles, suspend settings |
| DEV-4 | Must be optional; the base install works without any profile |

### Hardware detection

| ID | Requirement |
| --- | --- |
| HW-1 | Must read the ids of the computer's parts in Windows without administrator rights |
| HW-2 | Must decide with rules in a data file, and with a generated list of the ids Linux supports |
| HW-3 | Must say for each part whether it is confirmed on this model, should work, is unknown or will not work; a part nothing is known about is never presented as working |
| HW-4 | Must warn when no network device is expected to work, without blocking the installation |
| HW-5 | Must install only what was shown, from the distribution's own repositories |
| HW-6 | Must return to the open source driver when the NVIDIA driver does not load |
| HW-7 | Must tell in Linux which parts got a driver; a report must hold no names, serial numbers or addresses and is never sent by the program |

HW-1 to HW-7 are implemented. No real NVIDIA card has been tried yet.

### First steps

| ID | Requirement |
| --- | --- |
| FIR-1 | Must open a guide at the first login to an installed desktop, and only then unless the user asks for every login |
| FIR-2 | Must look like the window in Windows, in its three languages, and follow light and dark mode |
| FIR-3 | Must name only shortcuts and programs that exist on the installed desktop |
| FIR-4 | Must offer to open or run what it describes |
| FIR-5 | On Hyprland, must offer wallpapers, and setups made by others, and must bring the earlier settings back on request and when an installation fails ([LOOKS.md](LOOKS.md)) |
| FIR-6 | On Hyprland, must have a login screen with an on-screen keyboard, and must not switch to one that does not load |
| FIR-7 | Must be called LinuxDeploy as in Windows, must change its language without a restart, and must offer that language for the whole system |

FIR-1 to FIR-7 are implemented. They were tried on Hyprland, Plasma and GNOME in a virtual machine, FIR-7 on Hyprland only.

## 12. Manage and rollback

| ID | Requirement |
| --- | --- |
| RBK-1 | Must detect on start whether a LinuxDeploy journal exists |
| RBK-2 | Must offer "Remove Linux": delete the Linux and staging partitions, remove boot entries, extend the Windows volume back |
| RBK-3 | Must restore Windows as the default boot target before deleting anything |
| RBK-4 | Must only delete partitions recorded in the journal, and only while they are where they were created. Whatever the journal says, a partition is deleted only if it lies on the Windows disk behind the Windows partition, has no drive letter and has one of the three types the program creates |
| RBK-5 | Must restore the Fast Startup setting recorded in the journal |
| RBK-6 | Must copy the result and the end of the log of the unattended install (UNA-6) into the program's own log before the staging partition is deleted. Later: show them in the window |
| RBK-7 | Must also remove boot entries that start from a partition being deleted, including the one the installed system registered. Boot entries are found by partition, never by a remembered number |
| RBK-8 | Must report, and keep the journal, when Windows did not get all its space back or when a partition it did not create lies where one of its own was. Windows itself, grown back over the place by an earlier removal that did not finish, does not count as one |

## 13. Safety rules

| ID | Requirement |
| --- | --- |
| SAF-1 | No write to disk, registry or firmware before the user presses Install |
| SAF-2 | Every write path must be exercised in a virtual machine before release |
| SAF-3 | Every destructive operation must re-read the disk layout and stop if it differs from the plan |
| SAF-4 | The program must refuse to run two instances |
| SAF-5 | Downloads must use HTTPS or be verified by signature before use |

## 14. Non-functional requirements

| ID | Requirement |
| --- | --- |
| NFR-1 | Runs on a fresh Windows 10 (22H2) or Windows 11 without installing a runtime first |
| NFR-2 | Single folder distribution: the window, the engine, the native library and the parts of WinUI the window needs |
| NFR-3 | User interface in English, Korean and Japanese (ONB-2); code, comments and documentation stay in English |
| NFR-4 | Log files under `%ProgramData%\LinuxDeploy\logs`, without passwords, hashes or network keys |
| NFR-5 | Keyboard accessible; all controls reachable with Tab and labelled for screen readers |
| NFR-6 | The window stays responsive during long operations |
| NFR-7 | The window follows Windows' light or dark mode and accent colour, and can be used with a finger |
| NFR-8 | The window cannot change the computer by itself; the engine judges every request, and the lock (INS-12) is the engine's |

### Motion

Animation supports orientation and never delays input.

| ID | Requirement |
| --- | --- |
| MOT-1 | Movement is what WinUI's own controls and theme transitions do, so it feels like the rest of Windows |
| MOT-2 | A new page plays the entrance transition once; changes within a page play nothing |
| MOT-3 | Nothing loops except the indicators of work under way |
| MOT-4 | When animations are turned off in Windows, every element appears at once |

## 15. Command line

| Option | Behaviour |
| --- | --- |
| `LinuxDeploy.Engine.exe --preflight-report <file>` | Write preflight results and exit: 0 ready, 1 blocked |
| `--lang <en\|ko\|ja>` | Use this language instead of the Windows display language; reports default to English |
| `--dry-run` | Run the wizard, log planned changes instead of making them (INS-10). Wins over `--unlock-disk-writes` |
| `--unlock-disk-writes` | For testing in a virtual machine only: make real changes (INS-12) |
| `--serve` | Internal: how the window starts the engine |
| `--apply <pipe>` | Internal: the elevated worker the engine starts for a real run |
| `--rollback` | Later: run "Remove Linux" without the window |

## 16. Open questions

1. **Unattended trigger.** The installer is started with the image's
   `script=` boot parameter pointing at a file on the staging partition.
   Settled: in a virtual machine (`tools/vm-test`, QEMU with UEFI
   firmware) a one-time boot entry started the installer from the staging
   partition, the script installed Arch Linux with and without a desktop (KDE Plasma and Hyprland were started and used),
   the boot menu offered Linux and Windows, and the first start removed
   the staging partition and grew the root partition. Without a network
   the script stopped before formatting anything and left the boot order
   alone. In a second virtual machine with Windows 11 in it
   (`tools/vm-test/windows`) LinuxDeploy's own stages shrank Windows,
   made the partitions, copied the installer and set the one-time boot
   entry; the installer started from it, the boot menu's Windows entry
   started Windows, and "Remove Linux" gave Windows its exact size back.
   The same was done by hand in the window: Install on the review page,
   "Restart now", and the removal from the manage screen; also simple
   mode, Cancel while the volume was shrinking and while the installer
   was being copied, "Try again", "Restart later", No at the
   administrator prompt for both installing and removing, a power cut
   during the copy, and an installer that found no network.
   Both tests were repeated with the program's own boot menu: it started
   Linux and Windows, GRUB took over when the menu's files were damaged or
   missing, and the removal took both of its firmware entries away.
   Little covered: real hardware. [HARDWARE-TEST.md](HARDWARE-TEST.md) is
   the plan for it.
2. **Wi-Fi in the installer.** The network is handed over as a
   pre-written iwd file. The image enables iwd; the hand-over
   worked on an ASUS ROG Flow Z13 (2025); other chips and kinds of
   networks are untested.
3. **Secure Boot.** Whether a signed boot path is worth supporting after
   1.0.
4. **PGP.** .NET Framework has no OpenPGP implementation; verifying the
   image signature needs either a library, which adds to the
   distribution (NFR-2), or an implementation in the native library.
5. **BitLocker.** Suspending protection for one restart instead of
   refusing to install.
6. **Shrink limits.** The limit is reported with the achievable size
   (DSK-8). Files of NTFS itself are moved out of the way first with
   FSCTL_MOVE_FILE, which Microsoft documents for them. The map of the
   file table (`$Mft::$BITMAP`) stopped the first try on the target
   device at 17.6 GiB; with the same file pushed to the end of the volume
   in the virtual machine, moving it let Windows shrink as planned.
   Other files, such as the page file, are only named. On the target
   device three snapshots of point-in-time restore were in the way as
   well. With them deleted and the change journal and the file table
   moved, Windows gave up 61 GiB, the three partitions and the boot entry
   were made, and the removal brought back the same partitions, sizes and
   firmware entries with a clean file system.

7. **Settled in the virtual machine (SAF-2).** These depended on how
   Windows and the firmware behave and could not be read from the code:
   - Windows deletes the program's partition of the EFI system type
     (directly, or after the program retyped it; the run does not say
     which);
   - the partition number Windows reports is not the one the firmware
     expects: for a new partition Windows counts on from the last
     number, while the table on the disk is kept in the order the
     partitions lie in. The first run's boot entry pointed at nothing and
     Windows started again. The number is now read from the table on the
     disk (INS-6);
   - Windows rejects mounting to a folder when the drive letter
     parameter is passed along, even as "no"; unmounting works with the
     two spellings tried.

   The firmware of the target device, like the virtual machine's, starts
   a `BootNext` entry that is not in the boot order.
8. **Who may write the journal.** The journal lies in a folder an
   unelevated user can write, and the elevated rollback reads it. RBK-4
   limits what a forged journal could reach to partitions that look like
   the program's own; restricting the folder to administrators is open.

Decided since the first draft: the installed system uses the program's
own boot menu with GRUB behind it, both on the Linux boot partition, and
the existing EFI system partition is left alone
(DSK-5); the password leaves the program as a SHA-512 crypt hash computed
in the application (SET-3).
