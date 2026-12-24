import { createServer } from 'node:http'
import { createBridge } from './bridge.mjs'
import { createDirect } from './direct.mjs'
import { createPickup } from './pickup.mjs'
import { readFileSync, existsSync } from 'node:fs'


const config = new URL('./doors.local.json', import.meta.url)

const html = readFileSync(new URL('./index.html', import.meta.url))

export function createApp(hosted = false) {
  const bridge=createBridge()
  const direct=createDirect()
  const pickup=createPickup()
  const names = !hosted && existsSync(config) ? JSON.parse(readFileSync(config, 'utf8')) : {}
  const doors = [1,2,3,4].map(id => ({ id, name: names[id] || 'Puerta ' + id, until: 0 }))
  const events = []
  return createServer((req,res) => {
    const host = hosted ? req.headers.host : '127.0.0.1:' + req.socket.localPort
    res.setHeader('Cache-Control','no-store')
    res.setHeader('Content-Security-Policy',"default-src 'self'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; frame-ancestors 'none'")
    function send(status, data) {
      res.writeHead(status, {'Content-Type':'application/json; charset=utf-8'})
      res.end(JSON.stringify({ simulated:true, ...data }))
    }
    const origin = req.headers.origin
    if(req.url==='/retiro'||req.url.startsWith('/api/v5/'))return pickup(req,res)
    if (req.url==='/directo' || req.url.startsWith('/api/v4/')) return direct(req,res)
    if (req.url==='/prueba' || req.url.startsWith('/api/v3/')) return bridge(req,res)
    if (!host || req.headers.host !== host || (origin && origin !== 'http://' + host && !(hosted && origin === 'https://' + host)))
      return send(403,{error:'Origen no permitido'})
    if (req.method === 'GET' && req.url === '/') {
      res.writeHead(200, {'Content-Type':'text/html; charset=utf-8'})
      return res.end(html)
    }
    if (req.method === 'GET' && req.url === '/api/health') return send(200,{status:'ok'})
    const now = Date.now()
    if (req.method === 'GET' && req.url === '/api/doors')
      return send(200,{doors:doors.map(({id,name,until})=>({id,name,open:until>now})),events})
    const match = req.url.match(/^\/api\/doors\/([1-4])\/open$/)
    if (!match) return send(404,{error:'Ruta desconocida'})
    if (req.method !== 'POST') return send(405,{error:'Usá POST'})
    if (req.headers['x-simulation'] !== '1') return send(400,{error:'Falta X-Simulation: 1'})
    const door = doors[Number(match[1])-1]
    if (door.until > now) return send(409,{error:'La puerta ya está abierta en la simulación'})
    door.until = now + 3000
    const event = {id:door.id,name:door.name,time:now}
    events.unshift(event)
    events.length = Math.min(events.length, 30)
    send(200,{event, durationMs:3000})
  })
}
