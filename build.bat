@echo off
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist build mkdir build

echo Building tests...
"%CSC%" /nologo /optimize+ /out:build\EngineTests.exe /r:System.Core.dll src\SocdEngine.cs tests\EngineTests.cs || exit /b 1
build\EngineTests.exe || exit /b 1

echo Building Snaptap.exe...
"%CSC%" /nologo /optimize+ /target:winexe /platform:anycpu /out:Snaptap.exe ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll src\*.cs || exit /b 1

echo Done: %~dp0Snaptap.exe
