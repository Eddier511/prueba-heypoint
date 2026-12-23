import './server.mjs'
import { readFileSync } from 'node:fs'
import { Script } from 'node:vm'

// Validación sin abrir puertos en el entorno de compilación.
const html = readFileSync(new URL('./index.html', import.meta.url), 'utf8')
const scripts = [...html.matchAll(/<script>([\s\S]*?)<\/script>/gi)]
if (!scripts.length) throw new Error('Falta el script del panel en index.html')
for (const [, source] of scripts) new Script(source, { filename: 'index.html' })
console.log('OK: servidor e interfaz validados sin conexiones de red')
