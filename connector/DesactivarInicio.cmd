@echo off
setlocal
powershell.exe -NoProfile -Command "$p=Join-Path ([Environment]::GetFolderPath('Startup')) 'Heypoint Retiros V5.lnk'; if(Test-Path -LiteralPath $p){Remove-Item -LiteralPath $p -ErrorAction Stop}"
if errorlevel 1 (
 echo No se pudo desactivar el inicio.
) else (
 echo Inicio desactivado. Pulse Esc en la consola del conector para detenerlo.
)
pause
