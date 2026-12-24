@echo off
setlocal
if not exist "%LOCALAPPDATA%\Heypoint\Retiros\local.bin" (
 echo Primero ejecute Configurar.cmd.
 pause
 exit /b 1
)
echo Heypoint V5 iniciara con esta cuenta de Windows al iniciar sesion.
echo Conserve esta carpeta en su ubicacion actual.
choice /C SN /M "Activar inicio de Heypoint"
if errorlevel 2 exit /b
set "HP_APP=%~dp0HeypointV5.exe"
powershell.exe -NoProfile -Command "$ErrorActionPreference='Stop'; $dest=Join-Path ([Environment]::GetFolderPath('Startup')) 'Heypoint Retiros V5.lnk'; $s=(New-Object -ComObject WScript.Shell).CreateShortcut($dest); $s.TargetPath=$env:HP_APP; $s.Arguments='--run'; $s.WindowStyle=7; $s.Save()"
if errorlevel 1 (
 echo No se pudo activar el inicio.
 pause
 exit /b 1
)
echo Inicio activado. Se abrira el conector ahora.
start "" "%HP_APP%" --run
pause
