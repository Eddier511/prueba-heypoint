# Diagnóstico local de Heypoint para Windows x64

En la PC de SmartPSS Lite, extraé la carpeta y abrí Diagnostico.cmd con una cuenta normal. Compila el ejecutable con .NET Framework de Windows y lo ejecuta. Si ya recibiste HeypointConnector.exe, podés abrirlo directamente.

El diagnóstico carga la biblioteca de SmartPSS Lite desde Archivos de programa y busca siete funciones sin invocarlas. No pide credenciales, no envía órdenes ni cambia la aplicación web. El resultado indica qué funciones están presentes. La compatibilidad con el firmware y el estado de las puertas siguen pendientes de verificación.

Si falla, anotá el código de error. No copies DLL de otros equipos ni reemplaces archivos de SmartPSS. Para probar el diagnóstico sin SmartPSS usá HeypointConnector.exe --test con la biblioteca del sistema.
