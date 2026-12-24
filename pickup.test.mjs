import {strict as assert} from 'node:assert'
import {createHash} from 'node:crypto'
import {createPickup} from './pickup.mjs'
let now=0
const secret='a'.repeat(64),agent='c'.repeat(32),code='ABCD12345678'.replace('1','Z')
const hash=createHash('sha256').update(code).digest('hex')
const pickup=createPickup(()=>now,secret)
function request(action,status,headers={}){
 const client=['redeem','result'].includes(action)
 const h={host:'test.example','x-heypoint':'5',...(client?{origin:'https://test.example'}:{'x-hp-key':secret,'x-hp-run':agent} ),...headers}
 let reply
 pickup({method:'POST',url:'/api/v5/'+action,headers:h},{setHeader(){},writeHead(s){assert.equal(s,status,action)},end(s){reply=s}})
 return reply
}
const stock={'x-hp-stock':hash}, valid={'x-hp-code':code}
request('poll',401,{'x-hp-key':'0'.repeat(64)})
request('redeem',503,valid)
request('poll',200,stock)
request('redeem',403,{...valid,origin:'https://other.test'})
request('redeem',404,{'x-hp-code':'AAAAAAAAAAAA'})
const ref=request('redeem',200,{...valid,'x-hp-door':'2'})
request('redeem',409,valid)
assert.equal(request('poll',200,stock),ref+'|'+code)
assert.equal(request('poll',200,stock),'WAIT')
request('accepted',409,{'x-hp-ref':ref,'x-hp-door':'4','x-hp-run':'d'.repeat(32)})
request('accepted',200,{'x-hp-ref':ref,'x-hp-door':'3'})
const result={'x-hp-ref':ref}
assert.equal(request('result',200,result),'accepted|3')
request('accepted',409,result)
now+=11000
request('poll',200)
request('redeem',404,valid)
now+=3600000
request('poll',200,stock)
const ref2=request('redeem',200,valid)
now+=6001
assert.equal(request('poll',200,stock),'WAIT')
assert.equal(request('result',200,{'x-hp-ref':ref2}),'expired')
const ref3=request('redeem',200,valid)
request('poll',200,stock)
now+=12001
assert.equal(request('result',200,{'x-hp-ref':ref3}),'unknown')
request('stop',200)
request('redeem',503,valid)
console.log('OK: V5, puerta determinada por conector, aislamiento, sin repetición ni caducidad de 30 minutos')
