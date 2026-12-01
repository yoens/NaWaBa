@echo off
setlocal
if not exist "%~dp0..\Builds" mkdir "%~dp0..\Builds"
"%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 /reference:System.IO.Compression.FileSystem.dll /out:"%~dp0..\Builds\NaWaBa-Setup.exe" "%~dp0Launcher.cs"
exit /b %errorlevel%
