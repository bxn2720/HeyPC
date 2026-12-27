@echo off
rem Builds HeyPC.exe with the C# compiler that ships with Windows. Nothing to install.
setlocal
cd /d "%~dp0"
set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\csc.exe" set "FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
"%FW%\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 /out:HeyPC.exe /win32manifest:src\app.manifest ^
  /r:"%FW%\WPF\System.Speech.dll" /r:"%FW%\WPF\UIAutomationClient.dll" /r:"%FW%\WPF\UIAutomationTypes.dll" /r:"%FW%\WPF\WindowsBase.dll" /r:System.Web.Extensions.dll /r:System.Security.dll /r:Microsoft.CSharp.dll ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll src\*.cs
if errorlevel 1 exit /b 1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File extension\pack.ps1
if errorlevel 1 exit /b 1
echo HeyPC.exe and HeyPC.mcpb are ready.
