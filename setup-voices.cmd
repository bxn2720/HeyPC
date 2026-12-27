@echo off
rem Optional: hears the wake word much better, and voices that sound natural. Downloads about 180 MB.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0setup-voices.ps1"
pause
