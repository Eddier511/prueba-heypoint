import { createApp } from './app.mjs'
import assert from 'node:assert/strict'
import { once } from 'node:events'
import { setTimeout as wait } from 'node:timers/promises'
const app = createApp().listen(0,'127.0.0.1')
await once(app,'listening')
const url = 'http://127.0.0.1:' + app.address().port
const state = async () => (await fetch(url+'/api/doors')).json()
const open = (id,headers={'X-Simulation':'1'}) => fetch(url+'/api/doors/'+id+'/open',{method:'POST',headers})
try {
  assert.deepEqual(await (await fetch(url+'/api/health')).json(),{simulated:true,status:'ok'})
  const html = await (await fetch(url)).text()
  new Function(html.split('<script>')[1].split('</script>')[0])
  assert.equal((await open(5)).status,404)
  assert.equal((await open(1,{})).status,400)
  assert.equal((await open(1,{'X-Simulation':'1',Origin:'http://example.org'})).status,403)
  for(let id=1;id<=4;id++){
    assert.equal((await open(id)).status,200)
    assert.equal((await open(id)).status,409)
    assert.deepEqual((await state()).doors.filter(d=>d.open).map(d=>d.id),[1,2,3,4].slice(0,id))
  }
  await wait(3100)
  const result=await state()
  assert.equal(result.events.length,4)
  assert.equal(result.doors.some(d=>d.open),false)
  console.log('OK: interfaz, validaciones, cuatro puertas, historial y cierre')
} finally { app.close() }
