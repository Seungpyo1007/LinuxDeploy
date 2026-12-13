@echo off
rem Runs in Windows PE in the test VM, started by autounattend.xml. Windows
rem Setup refuses the VM ("doesn't meet system requirements"), so the image
rem is put on the disk directly. The disk gets the layout of a typical
rem computer: EFI system partition, reserved partition, Windows, and a
rem recovery partition directly behind Windows. %1 is the drive with \ld.
set SRC=
for %%d in (C D E F G H I J) do if exist %%d:\sources\install.wim set SRC=%%d:
if "%SRC%"=="" exit /b 1

(
echo select disk 0
echo clean
echo convert gpt
echo create partition efi size=100
echo format quick fs=fat32 label=System
echo assign letter=S
echo create partition msr size=16
echo create partition primary size=101300
echo format quick fs=ntfs label=Windows
echo assign letter=W
echo create partition primary
echo format quick fs=ntfs label=Recovery
echo set id=de94bba4-06d1-4d40-a16a-bfd50179d6ac
echo gpt attributes=0x8000000000000001
) > X:\ld-disk.txt
diskpart /s X:\ld-disk.txt
if not exist W:\ exit /b 1

dism /Apply-Image /ImageFile:%SRC%\sources\install.wim /Index:1 /ApplyDir:W:\
if errorlevel 1 exit /b 1
bcdboot W:\Windows /s S: /f UEFI
mkdir W:\Windows\Panther 2>nul
copy /y %1\autounattend.xml W:\Windows\Panther\unattend.xml >nul
mkdir W:\ld
xcopy /y /e /q %1\ld\* W:\ld\ >nul
wpeutil reboot
