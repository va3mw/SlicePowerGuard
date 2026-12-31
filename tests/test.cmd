@echo off
rem Builds and runs the report tests. Does not touch the radio, your settings or a running copy.
cd /d "%~dp0.."
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /main:SlicePowerGuard.ReportTests /out:tests\ReportTests.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /resource:icon.ico,SlicePowerGuard.icon Core.cs App.cs Setup.cs Report.cs tests\ReportTests.cs || exit /b 1
tests\ReportTests.exe %*
