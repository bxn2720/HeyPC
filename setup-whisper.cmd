@echo off
rem Optional: better recognition of free speech. Downloads about 200 MB.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0setup-whisper.ps1"
pause
