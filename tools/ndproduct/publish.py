"""Replays only the locally protected full Product snapshot into the isolated G1 ODS."""
import sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from capture import *
import secrets,ssl
import pymysql
instance='Nanda-Product-Dev'
org=726122930110001
def connect(role):
    proof=read(state/'ods.json')
    check(proof['project']=='hwjyndproduct01ods' and proof['port']==33327,'IDENTITY')
    ctx=ssl.SSLContext(ssl.PROTOCOL_TLS_CLIENT)
    ctx.load_verify_locations(cafile=str(state/'ods'/'ca.pem'))
    ctx.check_hostname=False
    db=pymysql.connect(host='127.0.0.1',port=33327,user=role,password=(state/'ods'/role).read_text(),
             database='nd_product_ods',ssl=ctx,charset='utf8mb4',autocommit=True,read_timeout=20,write_timeout=15)
    with db.cursor() as c:
        c.execute('select @@server_uuid,current_user(),database()')
        check(c.fetchone()==(proof['serverUuid'],role+'@%','nd_product_ods'),'UUID')
    return db
def profile(x):
    obj=contract()
    types={f:obj['columns'][f][0] for f in fields}
    schema=dict(type='object',required=['t','v'],additionalProperties=False,properties={
        't':{'type':'object'},'v':dict(type='object',required=fields,additionalProperties=False,
        properties={f:{'type':('integer' if types[f].startswith('int') else 'string') if obj['columns'][f][1]=='NO'
                        else ['integer' if types[f].startswith('int') else 'string','null']} for f in fields})})
    return dict(contract='ProductLocalOnly-v1',ref='HWJY-ND-PRODUCT-01',page=64,keyType='i',pk='id',
        scope='company_id',time='time',validation=schema,types=types,start=x['start'],end=x['end'],
        sourceDigest=x['digest'],count=x['count'],job=x['batch'])
def publish(x):
    config=profile(x);key=x['batch']
    with connect('nd_center') as owner,connect('nd_runner') as agent,owner.cursor() as c,agent.cursor() as a:
        c.execute('SELECT schema_digest,profile FROM int_source_object')
        record=c.fetchall()
        if not record:
            owner.begin()
            c.execute("""INSERT INTO int_source_object(id,source_instance_id,database_name,object_name,scope_key,agent,
            projector_id,profile_ref,approval_ref,profile_ver,schema_digest,profile,enabled)
            VALUES(1,%s,'ndb','Product',%s,'nd_runner','NdProduct',%s,%s,1,%s,%s,1)""",
                (instance,x['company'],config['ref'],config['ref'],x['schema'],pack(config)))
            c.execute('INSERT INTO int_checkpoint(source_object_id,scope_key) VALUES(1,%s)',(x['company'],))
            c.execute("INSERT INTO int_nd_floor VALUES(%s,%s,%s,'NdProduct',1)",(instance,org,x['company']))
            owner.commit()
        else:check(len(record)==1 and record[0][0]==x['schema'] and json.loads(record[0][1])==config,'PROFILE')
        c.execute('CALL sp_nd_schedule(%s,%s,1)',(instance,key))
        rid=c.fetchone()[0]
        c.execute("SELECT GET_LOCK(CONCAT('r1-',%s),0)",(rid,))
        check(c.fetchone()==(1,),'BUSY')
        worker=secrets.token_hex(16)
        a.execute('CALL sp_nd_claim(%s,%s,%s)',(key,worker,x['digest']))
        row,=a.fetchall()
        check(row[0]==row[1]==rid and row[5:11]==('Product',x['schema'],1,str(x['company']),instance,'ndb'),'CLAIM')
        if row[4]=='Published':
            check(row[11]==x['count'],'REPLAY')
            print('Published replay',rid,row[11]);return
        check(row[4]=='Running','STATE')
        args=(rid,worker,row[3],row[2],x['digest'])
        try:
            c.execute('INSERT INTO int_nd_guard VALUES(%s,CONNECTION_ID()) ON DUPLICATE KEY UPDATE connection_id=CONNECTION_ID()',(rid,))
            c.execute("""INSERT INTO int_nd_permit(round_id,attempt_no,connection_id,org_id,instance_name,company_id,
               revision,profile_ref,task_key,task_fence,worker_epoch,claim_token)
               VALUES(%s,%s,CONNECTION_ID(),%s,%s,%s,1,%s,%s,0,0,%s)""",
               (rid,row[2],org,instance,x['company'],config['ref'],key,row[3]))
            hashes=[]
            for start in range(0,x['count'],64):
                data=[pack(dict(t=config['types'],v=v)) for v in x['rows'][start:start+64]]
                h=sha(''.join(map(sha,data)));hashes.append(h)
                a.execute('CALL sp_nd_renew(%s,%s,%s,%s,%s)',args)
                a.execute('CALL sp_nd_stage(%s,%s,%s,%s,%s,%s,%s,%s,%s)',args+(rid,len(hashes),pack(data),h))
            manifest=dict(id=rid,rows=x['count'],batches=len(hashes),digest=sha(''.join(hashes)),schema=x['schema'])
            a.execute('CALL sp_nd_publish(%s,%s,%s,%s,%s,%s)',args+(pack([manifest]),))
            print('Published',key,rid,x['count'],len(hashes))
        except BaseException:
            a.execute("CALL sp_nd_fail(%s,%s,%s,%s,%s,'Batch')",args)
            raise
def verify(x):
    with connect('nd_project') as db,db.cursor() as c:
        c.execute('SELECT typed_payload,digest FROM nd_published WHERE schedule_key=%s',(x['batch'],))
        result=c.fetchall()
        check(len(result)==x['count'] and all(sha(line)==h for line,h in result) and
          sha(pack(sorted([json.loads(line)['v'] for line,_ in result],key=lambda v:v['id'])))==x['digest'],'VERIFY')
        print('All twelve fields match',len(result))
if __name__=='__main__':
    raise SystemExit("Use a separately authorized protected snapshot adapter.")
