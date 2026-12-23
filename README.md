# Heypoint · Simulador de accesos

La raíz sigue siendo una demo. La ruta HTTPS `/prueba` permite solicitar una apertura física al conector V3. Requiere una sesión de un solo uso y confirmación en la PC del controlador. Consultá la [guía de prueba supervisada](connector/V3.md).

Usá Node.js 22 o superior. En Windows abrí Iniciar.cmd o ejecutá `node server.mjs` y visitá http://127.0.0.1:3210. Para salir cerrá la consola. Ejecutá `node test.mjs` para probar la API.

Por defecto escucha en la máquina local. Para desplegar usá Node.js 22 o 24, `npm run build` y `npm start`. Con PORT definido o NODE_ENV=production escucha en todas las interfaces. La demo es pública y comparte las últimas 30 aperturas simuladas en memoria por proceso. No contacta al controlador. Usá solo etiquetas de prueba al desplegar.

Podés personalizar las etiquetas creando doors.local.json con un objeto como `{"1":"Entrada","2":"Salida"}`. Reiniciá el servidor después de editarlo. Mantené los datos de la instalación fuera del repositorio público.

## Prueba desde PowerShell

```powershell
Invoke-RestMethod http://127.0.0.1:3210/api/doors
Invoke-RestMethod -Method Post -Headers @{'X-Simulation'='1'} -Uri http://127.0.0.1:3210/api/doors/1/open
```

Cambiá el 1 de la ruta por el número de puerta del 1 al 4. Repetir la apertura durante los tres segundos devuelve HTTP 409. Los números son identificadores de prueba. Hay que verificar su correspondencia con los canales del controlador antes de integrar hardware.
