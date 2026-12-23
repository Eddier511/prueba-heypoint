import assert from 'node:assert/strict'
import {createBridge} from './bridge.mjs'
import {createApp} from './app.mjs'
import {once} from 'node:events'
let time=1000000
const bridge=createBridge(()=>time)
const secret='a'.repeat(32), web='b'.repeat(32)
function run(action,status=200,id='',browser=['status','request'].includes(action),key=browser?web:secret){
  let body
  const headers={host:'example.test','x-heypoint':'3','x-hp-key':key,'x-hp-id':id,
    'x-hp-web':web,'x-hp-door':'3','x-hp-name':'operador'}
  if(browser)headers.origin='https://example.test'
  bridge({url:'/api/v3/'+action,method:'POST',headers},{
    setHeader(){},writeHead(code){assert.equal(code,status,action)},end(value){body=value}
  })
  return body
}
run('register')
run('register',409)
run('status',401,'',true,secret)
run('poll',401,'',false,web)
run('request',403,'',false)
run('request')
run('request',409)
const [id,door,name]=run('poll').split('|')
assert.equal(door,'3')
assert.equal(name,'operador')
assert.equal(JSON.parse(run('status')).ref,id.slice(0,6))
run('poll',409)
run('claim',409,'bad')
run('claim',401,id,false,web)
assert.equal(run('claim',200,id),'GO|'+id+'|3')
run('claim',409,id)
run('accepted',200,id)
run('request',409)
assert.equal(JSON.parse(run('status')).phase,'accepted')
for (const phase of ['expired','cancel','unknown']) {
  time+=301000
  run('status',401)
  run('register')
  time+=10000
  run('request',409)
  run('poll')
  run('request')
  const ref=run('poll').split('|')[0]
  if(phase==='cancel') run('cancel',200,ref)
  if(phase==='unknown') run('claim',200,ref)
  time+=31000
  run('claim',409,ref)
  assert.equal(JSON.parse(run('status')).phase,phase)
}
const server=createApp(true).listen(0,'127.0.0.1')
await once(server,'listening')
try{
 const url='http://127.0.0.1:'+server.address().port
 const headers={'X-Heypoint':'3','X-HP-Key':secret,'X-HP-Web':web,'X-HP-Door':'1'}
 assert.match(await (await fetch(url+'/prueba')).text(),/Vincular una puerta/)
 const post=action=>fetch(url+'/api/v3/'+action,{method:'POST',headers})
 assert.equal((await post('register')).status,200)
 assert.equal(await (await post('poll')).text(),'WAIT')
 headers.Origin=url.replace('http:','https:')
 headers['X-HP-Key']=web
 headers['X-HP-Name']='user'
 assert.equal((await post('request')).status,200)
 assert.equal((await (await post('status')).json()).phase,'pending')
 assert.deepEqual((await (await fetch(url+'/api/doors')).json()).events,[])
}finally{server.close()}
console.log('OK: autorización, vencimiento, duplicados, pérdida de respuesta y aislamiento HTTP')
