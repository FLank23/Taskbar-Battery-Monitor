@echo off
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 /out:TaskbarBatteryMonitor.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll TaskbarBatteryMonitor.cs
if errorlevel 1 (echo BLAD KOMPILACJI & pause & exit /b 1)
echo OK - zbudowano TaskbarBatteryMonitor.exe
