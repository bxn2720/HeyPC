@echo off
rem Optional: better recognition of free speech. Downloads about 200 MB.
rem "setup-whisper.cmd gpu" gets the large model for NVIDIA graphics cards instead, about 1.3 GB.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0setup-whisper.ps1" %1
pause
