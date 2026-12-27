@echo off
rem Builds HeyPC.exe with the C# compiler that ships with Windows. Nothing to install.
setlocal
cd /d "%~dp0"
set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\csc.exe" set "FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
rem Descriptions of the Windows interfaces for voices and for what is playing. Part of Windows 10 and 11.
set "WM=%WINDIR%\System32\WinMetadata"
rem The parser of PowerShell, to tell whether a script changes anything. Part of Windows, too.
set "PS=%WINDIR%\Microsoft.NET\assembly\GAC_MSIL\System.Management.Automation\v4.0_3.0.0.0__31bf3856ad364e35\System.Management.Automation.dll"
"%FW%\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 /out:HeyPC.exe /win32manifest:src\app.manifest ^
  /r:"%FW%\WPF\System.Speech.dll" /r:"%FW%\WPF\UIAutomationClient.dll" /r:"%FW%\WPF\UIAutomationTypes.dll" /r:"%FW%\WPF\WindowsBase.dll" /r:System.Web.Extensions.dll /r:System.Security.dll /r:Microsoft.CSharp.dll ^
  /r:"%FW%\System.Runtime.dll" /r:"%FW%\System.Runtime.WindowsRuntime.dll" /r:"%FW%\System.Runtime.InteropServices.WindowsRuntime.dll" ^
  /r:"%WM%\Windows.Foundation.winmd" /r:"%WM%\Windows.Media.winmd" /r:"%WM%\Windows.Storage.winmd" ^
  /r:"%PS%" /r:System.Windows.Forms.dll /r:System.Drawing.dll src\*.cs
if errorlevel 1 exit /b 1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File extension\pack.ps1
if errorlevel 1 exit /b 1
echo HeyPC.exe and HeyPC.mcpb are ready.
