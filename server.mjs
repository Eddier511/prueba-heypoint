import { createApp } from './app.mjs'
import { pathToFileURL } from 'node:url'

// El alojamiento puede importar el punto de entrada desde su propio lanzador.
const direct = process.argv[1] && pathToFileURL(process.argv[1]).href === import.meta.url
const hosted = !direct || Boolean(process.env.PORT) || process.env.NODE_ENV === 'production'
const address = hosted ? '0.0.0.0' : '127.0.0.1'
const port = Number(process.env.PORT || 3210)
createApp(hosted).listen(port, address, () => console.log('Heypoint iniciado en modo simulación'))
