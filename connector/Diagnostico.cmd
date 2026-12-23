@echo off
setlocal
cd /d "%~dp0"
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Falta el compilador de .NET Framework de 64 bits.
  pause
  exit /b 1
)
"%CSC%" /nologo /platform:x64 /out:HeypointConnector.exe HeypointConnector.cs
if errorlevel 1 (
  pause
  exit /b 1
)
HeypointConnector.exe
