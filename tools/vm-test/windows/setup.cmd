@echo off
rem Runs once at the first logon of the test VM: starts guest.ps1 elevated
rem now and at every later logon.
schtasks /create /f /tn LinuxDeployVmTest /sc onlogon /rl highest /tr "powershell -NoProfile -ExecutionPolicy Bypass -File C:\ld\guest.ps1" >nul
schtasks /run /tn LinuxDeployVmTest >nul
