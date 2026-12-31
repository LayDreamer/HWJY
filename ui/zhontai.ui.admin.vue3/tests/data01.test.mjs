import test from 'node:test'
import assert from 'node:assert/strict'
import { menu, buttons, sources, types } from '../src/views/data01/menu.ts'
test('DATA01 explicit candidate pages and enumerations',()=>{
 assert.equal(new Set(menu.map(x=>x[0])).size,14)
 assert.equal(sources.length,5)
 assert.equal(types.length,10)
})
test('DATA01 review and read actions are distinct',()=>{
 assert.deepEqual(buttons('Pending',['read']),[])
 assert.deepEqual(buttons('Handled',['run']),['Retest'])
 assert.deepEqual(buttons('Retested',['edit']),[])
 assert.deepEqual(buttons('Retested',['approve']),['Close'])
})
