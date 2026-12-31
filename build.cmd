@echo off
rem Builds with the C# compiler that ships with Windows. No Visual Studio needed.
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /out:SlicePowerGuard.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /win32icon:icon.ico /resource:icon.ico,SlicePowerGuard.icon Core.cs App.cs Setup.cs Report.cs
pause
