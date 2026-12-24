import assert from 'node:assert/strict'
import {createDirect} from './direct.mjs'
let now=100000, web='b'.repeat(32)
const direct=createDirect(()=>now), local='a'.repeat(32)
function run(action,key,expected=200,extra={}){
 let body
 const headers={host:'example.test','x-heypoint':'4','x-hp-key':key,'x-hp-name':'demo',...extra}
 if(['pair','open','status','end'].includes(action)) headers.origin='https://example.test'
 direct({method:'POST',url:'/api/v4/'+action,headers},{setHeader(){},writeHead(c){assert.equal(c,expected,action)},end(v){body=v}})
 return body
}
const state=()=>JSON.parse(run('status',web))
function link(){
 run('register',local,200,{'x-hp-web':web})
 assert.equal(run('poll',local),'WAIT')
 run('status',web,409)
 const token=run('pair',web)
 run('pair',web,401)
 web=token
 run('poll',web,401)
 run('status',local,401)
}
link()
let previous
for(let n=1;n<=4;n++){
 assert.equal(run('poll',local),'READY')
 const headers={'x-hp-door':String(n),'x-hp-id':state().nonce}
 if(previous)run('open',web,409,previous)
 run('open',web,400,{...headers,'x-hp-door':'5'})
 run('open',web,200,headers)
 assert.equal(state().timers[n],undefined)
 run('open',web,409,headers)
 const [id,door,name]=run('poll',local).split('|')
 assert.equal(door,String(n))
 assert.equal(name,'demo')
 run('poll',local,409)
 run('accepted',local,409,{'x-hp-id':'bad'})
 run('accepted',local,200,{'x-hp-id':id})
 assert.equal(state().phase,'accepted')
 assert.deepEqual(state().timers[n],{start:now,end:now+10000})
 run('open',web,409,headers)
 now+=9999
 assert.equal(state().cooldown,1)
 assert.equal(state().phase,'accepted')
 now+=1
 assert.equal(state().phase,'ready')
 assert.equal(state().events[0].phase,'elapsed')
 assert.equal(state().events[0].at,now)
 assert.equal(state().events.filter(e=>e.phase==='elapsed'&&e.door===door).length,1)
 assert.equal(Object.keys(state().timers).length,n)
 previous=headers
}
run('poll',local)
run('open',web,200,{'x-hp-door':'1','x-hp-id':state().nonce})
now+=6000
run('poll',local,409)
assert.equal(state().phase,'expired')
run('end',web)
run('poll',local,401)
link()
run('open',web,200,{'x-hp-door':'4','x-hp-id':state().nonce})
run('poll',local)
now+=11000
assert.equal(state().phase,'unknown')
assert.deepEqual(state().timers,{})
assert.ok(!state().events.some(e=>e.phase==='elapsed'))
now+=1800000
run('status',web,401)
console.log('OK: V4, un solo vínculo, cuatro puertas, vencimiento y bloqueo de repetición')
