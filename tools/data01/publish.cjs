// Dedicated synthetic source. Exercise the repository procedures with an execute-only agent.
const assert=require('node:assert/strict')
module.exports=({sql,agent,uid,env,read,digest})=>{
 const hash=s=>digest(s).toLowerCase()
 const fields=['id','company','at','pcode','spec','unit','qty','document']
 const meta={Alias:'product-proof',Instance:'S2',Company:71,Database:'mock',Objects:[
   {Id:717,Name:'Product',Pk:'id',Scope:'company',Time:'at',Fields:fields}],ProfileVersion:1,Page:100,Timeout:10,Retries:1,Strategy:'GovernanceOnly'}
 const types=Object.fromEntries(fields.map(k=>[k,'string']))
 const required={type:'object',required:fields,additionalProperties:false,properties:Object.fromEntries(fields.map(k=>[k,{type:'string'}]))}
 const config={page:100,ref:hash(JSON.stringify(meta)),keyType:'int',pk:'id',time:'at',scope:'company',types,
  validation:{type:'object',required:['v','t'],properties:{v:required,t:required},additionalProperties:false}}
 const schema=hash(JSON.stringify(types))
 env.D01_AGENT=uid()
 const rights=['sp_nd_claim','sp_nd_stage','sp_nd_publish'].map(p=>"GRANT EXECUTE ON PROCEDURE data01_ods."+p+" TO 'link_agent'@'%';").join('')
 sql("CREATE USER 'link_agent'@'%' IDENTIFIED BY '"+env.D01_AGENT+"';"+rights+
   "GRANT SELECT ON data01_ods.int_source_object TO 'data01'@'%';GRANT SELECT ON data01_ods.int_run TO 'data01'@'%';GRANT SELECT ON data01_ods.v_nd_history TO 'data01'@'%';"+
   "USE data01_ods; ALTER TABLE int_run AUTO_INCREMENT=9001;INSERT INTO int_checkpoint(source_object_id,scope_key) VALUES(717,'71');"+
   "INSERT INTO int_source_object VALUES(717,'S2','mock','-','Product','TABLE','71','link_agent','product-proof','isolation','test',1,'"+schema+"','"+JSON.stringify(config)+"',1);")
 return ()=>{
   sql("USE data01_ods; CALL sp_nd_schedule('S2','isolated-01',0)")
   agent("CALL sp_nd_claim('isolated-01','link-owner','snapshot-71')")
   const rows=['18','19'].map((id,i)=>JSON.stringify({t:types,v:{id,company:'71',at:'2025-01-01T00:00:00+00:00',pcode:'000'+id,spec:'500ml',unit:'箱',qty:'2',document:'SOURCE'+id}}))
   const batch=hash(rows.map(hash).join(''))
   const args="9001,'link-owner',1,1,'snapshot-71'"
   agent("CALL sp_nd_stage("+args+",9001,1,'"+JSON.stringify(rows).replaceAll('\\','\\\\')+"','"+batch+"')")
   assert.equal(sql('SELECT COUNT(*) FROM data01_ods.v_nd_history'),'0')
   const manifest=JSON.stringify([{id:9001,rows:rows.length,batches:1,digest:hash(batch),schema}])
   assert.throws(()=>agent("CALL sp_nd_publish("+args+",'[]')"))
   assert.equal(sql('SELECT COUNT(*) FROM data01_ods.v_nd_history'),'0')
   agent("CALL sp_nd_publish("+args+",'"+manifest+"')")
   assert.equal(sql('SELECT COUNT(*) FROM data01_ods.v_nd_history'),'2')
   assert.throws(()=>agent('SELECT * FROM ods_stage'))
   console.log('G1 schedule claim stage invisible, incomplete rejected, published 2, agent stage read denied')
 }
}
