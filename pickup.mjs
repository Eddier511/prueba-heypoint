import { createHash, randomBytes, timingSafeEqual } from 'node:crypto'
import { readFileSync } from 'node:fs'
const page=readFileSync(new URL('./retiro.html',import.meta.url))
const digest=code=>createHash('sha256').update(code,'ascii').digest('hex')
const id=()=>randomBytes(16).toString('hex')
const hex=/^[a-f0-9]{64}$/
const alphabet=/^[A-HJ-NP-Z2-9]{12}$/

// Only the connector knows which product and SDK channel belong to a ticket.
// A pickup is never retried or buffered for an offline controller.
export function createPickup(clock=Date.now,secret=process.env.HEYPOINT_CONNECTOR_KEY){
  let last=-Infinity,inventory=new Set(),job=null,pause=0,agent=null
  const results=new Map()
  let budget=30,refill=clock()
  return (req,res)=>{
    const now=clock(),h=req.headers
    res.setHeader('Referrer-Policy','no-referrer')
    res.setHeader('X-Frame-Options','DENY')
    res.setHeader('X-Content-Type-Options','nosniff')
    if(req.url==='/retiro'&&req.method==='GET'){
      res.writeHead(200,{'Content-Type':'text/html; charset=utf-8'})
      return res.end(page)
    }
    const send=(status,body='')=>{
      res.writeHead(status,{'Content-Type':'text/plain; charset=utf-8'})
      res.end(body)
    }
    if(req.method!=='POST'||h['x-heypoint']!=='5'||h['transfer-encoding']||Number(h['content-length']||0)!==0)return send(400)
    const action=req.url.slice('/api/v5/'.length)
    const client=['redeem','result'].includes(action)
    if(client?h.origin!=='https://'+h.host:!!h.origin)return send(403)
    if(!hex.test(secret||''))return send(503,'offline')
    if(!client){
      const k=h['x-hp-key']||''
      if(!hex.test(k)||!timingSafeEqual(Buffer.from(k),Buffer.from(secret)))return send(401)
    }
    for(const [ref,item] of results)if(item.expires<=now)results.delete(ref)
    function finish(status){
      results.set(job.ref,{status,expires:now+120000})
      if(job.phase==='sent')pause=now+10000
      job=null
    }
    if(job&&now>=job.deadline)finish(job.phase==='sent'?'unknown':'expired')
    if(action==='result'){
      const ref=h['x-hp-ref']
      if(job&&job.ref===ref)return send(200,'pending')
      return send(200,results.get(ref)?.status||'unknown')
    }
    if(action==='redeem'){
      if(now-last>7500)return send(503,'offline')
      if(job||now<pause)return send(409,'busy')
      budget=Math.min(30,budget+Math.max(0,now-refill)/1000)
      refill=now
      if(budget<1)return send(429)
      budget--
      const code=h['x-hp-code']||''
      if(!alphabet.test(code)||!inventory.has(digest(code)))return send(404)
      job={ref:id(),phase:'pending',code,deadline:now+6000}
      return send(200,job.ref)
    }
    const run=h['x-hp-run']
    if(!/^[a-f0-9]{32}$/.test(run||''))return send(400)
    if(action==='poll'){
      if(agent!==run){
        if(now-last<=7500)return send(409)
        if(job)finish(job.phase==='sent'?'unknown':'expired')
        agent=run
      }
      const hashes=h['x-hp-stock']?.split(',')||[]
      if(hashes.length>32||hashes.some(x=>!hex.test(x)))return send(400)
      last=now
      inventory=new Set(hashes)
      if(!job||job.phase!=='pending')return send(200,'WAIT')
      if(!inventory.has(digest(job.code))){finish('expired');return send(200,'WAIT')}
      const reply=job.ref+'|'+job.code
      delete job.code
      job.phase='sent'
      job.deadline=now+12000
      return send(200,reply)
    }
    if(agent!==run)return send(409)
    if(action==='stop'){
      if(job)finish(job.phase==='sent'?'unknown':'expired')
      last=-Infinity
      inventory.clear()
      return send(200,'OK')
    }
    if(!job||job.phase!=='sent'||job.ref!==h['x-hp-ref'])return send(409)
    if(!['accepted','unknown','expired'].includes(action))return send(400)
    const door=h['x-hp-door']
    if(action==='accepted'&&!/^[1-4]$/.test(door||''))return send(400)
    finish(action==='accepted'?'accepted|'+door:action)
    return send(200,'OK')
  }
}
