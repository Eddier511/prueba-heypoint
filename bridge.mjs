import { randomBytes } from 'node:crypto'
import { readFileSync } from 'node:fs'
const page = readFileSync(new URL('./prueba.html',import.meta.url))
const code = () => randomBytes(16).toString('hex')
const ttl = 5*60_000

// One short-lived, single-use capability per supervised test.
// No durable queue: loss of the server process cancels pending requests.
export function createBridge(clock=Date.now) {
  const sessions=new Map()
  return function bridge(req,res) {
    const now=clock()
    res.setHeader('Referrer-Policy','no-referrer')
    res.setHeader('X-Content-Type-Options','nosniff')
    res.setHeader('X-Frame-Options','DENY')
    if(req.url==='/prueba' && req.method==='GET'){
      res.writeHead(200,{'Content-Type':'text/html; charset=utf-8'})
      return res.end(page)
    }
    function reply(status,body){
      res.writeHead(status,{'Content-Type':'text/plain; charset=utf-8'})
      res.end(body)
    }
    if(req.method!=='POST' || req.headers['x-heypoint']!=='3' ||
       req.headers['transfer-encoding'] || Number(req.headers['content-length']||0)!==0)
      return reply(400,'Solicitud inválida')
    const action=req.url.slice('/api/v3/'.length)
    const browser=action==='status'||action==='request'
    if(browser && req.headers.origin!=='https://'+req.headers.host) return reply(403,'Origen inválido')
    if(!browser && req.headers.origin) return reply(403,'Solo conector')
    for(const [key,s] of sessions) if(now>=s.end) sessions.delete(key)
    const token=req.headers['x-hp-key']
    if(!/^[0-9a-f]{32}$/.test(token||'')) return reply(401,'Código inválido')
    if(action==='register'){
      const door=req.headers['x-hp-door'], web=req.headers['x-hp-web']
      if(!/^[1-4]$/.test(door||'') || !/^[a-f0-9]{32}$/.test(web||'') || web===token)
        return reply(400,'Registro inválido')
      if(sessions.size>=256) return reply(429,'Capacidad agotada')
      if(sessions.has(token)||sessions.has(web)) return reply(409,'En uso')
      const s={door,token,web,end:now+ttl,last:now,phase:'ready',name:'-',at:now}
      sessions.set(token,s)
      sessions.set(web,s)
      return reply(200,'OK')
    }
    const s=sessions.get(token)
    if(!s || token!==(browser?s.web:s.token)) return reply(401,'Código incorrecto o vencido')
    function change(phase){
      s.phase=phase
      s.at=now
      console.info(JSON.stringify({time:new Date(now).toISOString(),door:s.door,operator:s.name,phase,request:s.id}))
    }
    if(['pending','review'].includes(s.phase) && now>=s.deadline) change('expired')
    if(s.phase==='claimed' && now>=s.deadline) change('unknown')
    const online=now-s.last<9000
    if(action==='status'){
      return reply(200,JSON.stringify({door:s.door,phase:s.phase,online,name:s.name,at:s.at,
        remaining:Math.max(0,Math.ceil((s.at+10000-now)/1000)),ref:s.id?.slice(0,6)}))
    }
    if(action==='request'){
      const name=req.headers['x-hp-name']
      if(!/^[A-Za-z0-9_.-]{2,24}$/.test(name||'')) return reply(400,'Usá un alias válido')
      if(!online || s.phase!=='ready' || s.end-now<45000) return reply(409,'Prueba no disponible. Iniciá otra sesión local.')
      s.id=code()
      s.name=name
      s.deadline=now+30000
      change('pending')
      return reply(200,'OK')
    }
    if(action==='poll'){
      s.last=now
      if(s.phase==='ready') return reply(200,'WAIT')
      if(s.phase!=='pending') return reply(409,'Sesión terminada')
      change('review')
      return reply(200,[s.id,s.door,s.name].join('|'))
    }
    if(!s.id || req.headers['x-hp-id']!==s.id) return reply(409,'Solicitud inválida')
    if(s.phase==='review' && action==='claim'){
      s.deadline=now+12000
      change('claimed')
      return reply(200,'GO|'+s.id+'|'+s.door)
    }
    if((action==='cancel' && s.phase==='review') ||
       (['accepted','unknown'].includes(action) && s.phase==='claimed')){
      change(action)
      return reply(200,'OK')
    }
    return reply(409,'Solicitud consumida o vencida')
  }
}
