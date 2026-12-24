import {randomBytes} from 'node:crypto'
import {readFileSync} from 'node:fs'
const page=readFileSync(new URL('./directo.html',import.meta.url))
const random=()=>randomBytes(16).toString('hex')
const valid=k=>typeof k==='string'&&/^[a-f0-9]{32}$/.test(k)
export function createDirect(clock=Date.now){
  const sessions=new Map()
  function remove(s){
    sessions.delete(s.key)
    sessions.delete(s.web)
  }
  return (req,res)=>{
    const now=clock(),h=req.headers
    res.setHeader('Referrer-Policy','no-referrer')
    res.setHeader('X-Content-Type-Options','nosniff')
    res.setHeader('X-Frame-Options','DENY')
    if(req.url==='/directo'&&req.method==='GET'){
      res.writeHead(200,{'Content-Type':'text/html; charset=utf-8'})
      return res.end(page)
    }
    function send(status,body=''){
      res.writeHead(status,{'Content-Type':'text/plain; charset=utf-8'})
      res.end(body)
    }
    const action=req.url.slice('/api/v4/'.length)
    if(req.method!=='POST'||h['x-heypoint']!=='4'||h['transfer-encoding']||Number(h['content-length']||0)!==0)
      return send(400)
    const browser=['pair','status','open','end'].includes(action)
    if(browser?h.origin!=='https://'+h.host:!!h.origin)return send(403)
    for(const s of sessions.values())if(s.end<=now)remove(s)
    const key=h['x-hp-key']
    if(!valid(key))return send(401)
    if(action==='register'){
      const web=h['x-hp-web']
      if(!valid(web)||web===key)return send(400)
      if(sessions.size>=256)return send(429)
      if(sessions.has(key)||sessions.has(web))return send(409)
      const s={key,web,end:now+300000,last:now,phase:'waiting',events:[],timers:{},until:0}
      sessions.set(key,s)
      sessions.set(web,s)
      return send(200,'OK')
    }
    const s=sessions.get(key)
    if(!s||key!==(browser?s.web:s.key))return send(401)
    if(action==='end'||action==='stop'){
      remove(s)
      return send(200,'OK')
    }
    const online=now-s.last<6500
    if(action==='pair'){
      const alias=h['x-hp-name']
      if(!/^[a-zA-Z0-9_.-]{2,24}$/.test(alias||''))return send(400)
      if(s.phase!=='waiting'||!online)return send(409)
      sessions.delete(s.web)
      s.web=random()
      sessions.set(s.web,s)
      Object.assign(s,{alias,phase:'ready',end:now+1800000,nonce:random()})
      return send(200,s.web)
    }
    function record(phase,at=now){
      if(phase!=='elapsed')s.phase=phase
      const event={phase,at,alias:s.alias,door:s.door,ref:s.id.slice(0,8)}
      s.events.unshift(event)
      s.events.length=Math.min(24,s.events.length)
      console.info(JSON.stringify(event))
    }
    if(s.phase==='pending'&&now>=s.deadline)record('expired')
    if(s.phase==='claimed'&&now>=s.deadline)record('unknown')
    if(s.phase==='accepted'&&now>=s.until){
      record('elapsed',s.until)
      s.phase='ready'
    }
    if(action==='status'&&s.phase!=='waiting'){
      return send(200,JSON.stringify({online,phase:s.phase,alias:s.alias,events:s.events,door:s.door,
        now,timers:s.timers,seconds:Math.ceil((s.end-now)/1000),cooldown:Math.max(0,Math.ceil((s.until-now)/1000)),
        nonce:s.phase==='ready'?s.nonce:null}))
    }
    if(action==='open'){
      const door=h['x-hp-door']
      if(!/^[1-4]$/.test(door||''))return send(400)
      if(!online||s.phase!=='ready'||s.end-now<20000||s.nonce!==h['x-hp-id'])return send(409)
      Object.assign(s,{door,id:random(),nonce:random(),deadline:now+5500})
      delete s.timers[door]
      record('pending')
      return send(200,'OK')
    }
    if(action==='poll'){
      s.last=now
      if(s.phase==='waiting')return send(200,'WAIT')
      if(s.phase==='ready'||s.phase==='accepted')return send(200,'READY')
      if(s.phase!=='pending')return send(409)
      s.deadline=now+10000
      record('claimed')
      return send(200,s.id+'|'+s.door+'|'+s.alias)
    }
    if(s.phase==='claimed'&&s.id===h['x-hp-id']&&['accepted','unknown'].includes(action)){
      if(action==='accepted'){
        s.until=now+10000
        s.timers[s.door]={start:now,end:s.until}
      }
      record(action)
      return send(200,'OK')
    }
    return send(409)
  }
}
