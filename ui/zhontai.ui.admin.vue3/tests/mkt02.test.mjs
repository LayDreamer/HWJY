import test from 'node:test'
import assert from 'node:assert/strict'
import {Session} from '../src/views/marketing/engagement/session.ts'

test('切换身份后忽略迟到响应',async t=>{
  const session=new Session()
  let resolve
  t.mock.method(globalThis,'fetch',()=>new Promise(r=>resolve=r))
  const reply=session.send('read',{member:'',page:1})
  session.reset()
  resolve(Response.json({actor:'old'}))
  assert.equal(await reply,undefined)
})
test('网络中断后相同请求沿用原键，成功后创建新键',async t=>{
  const session=new Session()
  const keys=[]
  t.mock.method(globalThis,'fetch',async(_,options)=>{
    keys.push(options.headers['Idempotency-Key'])
    if(keys.length===1) throw Error('network')
    return Response.json({code:'Done'})
  })
  const send=()=>session.send('execute',{op:'claim',id:'r'})
  await assert.rejects(send())
  await send()
  await send()
  assert.equal(keys[0],keys[1])
  assert.notEqual(keys[1],keys[2])
})
