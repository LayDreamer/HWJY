from install import *
from zipfile import ZipFile
from io import BytesIO
kit=Path(r'E:\HWJY\Archive\HWJY-CLEAN-01-20261230-1920\G1-02_Mock_Kit_V1.0.zip')
g1='/app/Runtime/G1-02'
envg={'HWJY_G1_LOCAL':'lab','HWJY_G1_LAB_SLOT':'isolated','HWJY_G1_ROOT':g1,'HWJY_G103':'isolated-v3'}
def setup():
    raw=kit.read_bytes()
    if hashlib.sha256(raw).hexdigest()!='a931d1a9f65f3d119bfc496107d6f71fb359d730ee93f56d11f85d9b4206624a':raise Exception('Mock archive mismatch')
    with ZipFile(BytesIO(raw)) as z:
        for schema,name,fn in [('hwjy_ndb_product_mock_v1','Product','01_local_init.sql'),('hw_ndb_mock_a15_v1','Activity15','01_local_mysql_init.sql')]:
            if not exists('source',schema,'Product'):
                with ZipFile(BytesIO(z.read('ndb_'+name+'_Mock_V1.0.zip'))) as sub:
                    sql('source',sub.read(fn).decode('utf-8-sig'))
    for schema,suffix in [('hwjy_nd_sandbox','sandbox'),('hwjy_nd_mirror','mirror'),('hwjy_g1_synthetic','lab-synthetic')]:
        if sql('source',"SELECT COUNT(*) FROM information_schema.schemata WHERE schema_name='"+schema+"'")=='0':
            sql('source',file('experiments/collection/access/'+suffix+'.sql'))
    sql('source','CREATE TABLE IF NOT EXISTS hwjy_nd_volume.Catgory LIKE hwjy_nd_mirror.Catgory; CREATE TABLE IF NOT EXISTS hwjy_nd_volume.Product LIKE hwjy_nd_mirror.Product;')
    if sql('ods',"SELECT COUNT(*) FROM information_schema.schemata WHERE schema_name='hwjy_g1_capture'")=='0':
        sql('ods',"CREATE DATABASE hwjy_g1_capture COLLATE utf8mb4_bin;CREATE USER 'g1_def'@'%' ACCOUNT LOCK; GRANT SELECT,INSERT,UPDATE,EXECUTE ON hwjy_g1_capture.* TO 'g1_def'@'%';")
    for who in ['migrate','center','ods_query','work']:account('ods','g1_'+who,pwd('g1_'+who))
    grant('ods','hwjy_g1_capture','g1_migrate','SELECT,INSERT,UPDATE,DELETE,CREATE,ALTER,DROP,INDEX,CREATE VIEW,SHOW VIEW,CREATE ROUTINE,ALTER ROUTINE,EXECUTE')
    profiles=json.loads(read('src/collectors/HWJY.Collector.Local/sandbox.json'))
    sources={'product':'hwjy_ndb_product_mock_v1','activity':'hw_ndb_mock_a15_v1','synthetic':'hwjy_g1_synthetic','volume':'hwjy_nd_volume','bulk':'hwjy_nd_volume'}
    objects={'product':['Product'],'activity':'Company Product PTask Sheet SheetDetail CodeRelation Sails SailsDetail SailsScanLog Winner'.split(),'synthetic':['Product'],'volume':['Line'],'bulk':['Catgory','Product']}
    for p in profiles:
        for prefix,schema in [('',p['database']),('b_','hwjy_nd_mirror')]:
            sources[prefix+p['alias']]=schema
            objects[prefix+p['alias']]=[o['name'] for o in p['objects']]
    create=['','']
    for alias,schema in sources.items():
        for i,suffix in enumerate(['read','agent']):
            user=f'g1_{alias}_{suffix}'
            create[i]+=f"CREATE USER IF NOT EXISTS '{user}'@'%' IDENTIFIED BY '{pwd(user)}';"
        create[0]+=''.join(f"GRANT SELECT ON {schema}.{t} TO 'g1_{alias}_read'@'%';" for t in objects[alias])
        if alias.endswith('redeem'):create[0]+=f"GRANT SELECT(id,company_id,code,prize_id) ON {schema}.Winner TO 'g1_{alias}_read'@'%';"
    sql('source',create[0]);sql('ods',create[1])
    for user in ['g1_query','g1_govern']:
        account('g1main',user,pwd(user))
        tables=script('g1main','hwjy_g1_main','SHOW TABLES').splitlines()
        statements=[]
        for t in tables:
            if t=='base_user':rights='SELECT(Id,UserName,OrgId,TenantId,Enabled,IsDeleted)'
            elif t.startswith('base_') and t not in ('base_dict','base_org','base_user_org','base_user_role','base_role','base_role_permission','base_permission','base_permission_api','base_api'):continue
            else:
                rights='SELECT'
                if user=='g1_govern' and t.startswith(('int_nd_','std_','mdm_','dq_','pub_worker_')):rights+=',INSERT,UPDATE'
            statements.append(f"GRANT {rights} ON hwjy_g1_main.{t} TO '{user}'@'%';")
        sql('g1main',''.join(statements))
    proof={'stack':'lab','ready':True}
    for i,name in enumerate(['source','ods','g1main']):
        proof['main' if name=='g1main' else name]={'id':ids[name],'port':35491+i,'uuid':uuids[name],'volume':'hwjydemo_'+('sourceexact' if name=='source' else name)+'data'}
    save(state/'g1/instances.json',proof)
    (state/'g1/sandbox.ready').write_text(uuids['source'])
    # Bootstrap material is available only to the provisioning process.
    def tool(cmd,extended=True):
        options=['-e','HWJY_LOCAL_DEMO=synthetic-v1','-e','OPENSSL_CONF=/seed/mysql57.cnf']
        for k,v in envg.items():
            if extended or k!='HWJY_G103':options+=['-e',k+'='+v]
        print(run('docker','exec','-i',*options,ids['edge'],'dotnet','/seed/Hwjy.G1/Hwjy.G1.dll',*cmd))
    # Populate a private working directory only for the duration of the commands.
    import tarfile
    data=BytesIO()
    with tarfile.open(fileobj=data,mode='w') as tf:
        for entry in (state/'g1').iterdir():tf.add(entry,arcname=entry.name)
    dest=g1+'/lab'
    proc=sp.run(['docker','exec','-u','0','-i',ids['edge'],'bash','-ec',f'mkdir -p {dest}; tar xf - -C {dest}; chown -R app:app {dest}; chmod 700 {dest}'],input=data.getvalue(),capture_output=True)
    if proc.returncode:raise Exception('Provisioning folder')
    try:
        sql('ods',"GRANT SET_ANY_DEFINER ON *.* TO 'g1_migrate'@'%';")
        try:
            if not exists('ods','hwjy_g1_capture','int_source_object') or sql('ods','SELECT COUNT(*) FROM hwjy_g1_capture.int_source_object WHERE id=101')=='0':
                tool(['register-local-demo'],False)
            tool(['upgrade'])
        finally:sql('ods',"REVOKE SET_ANY_DEFINER ON *.* FROM 'g1_migrate'@'%';")
        sql('ods',''.join(f"GRANT EXECUTE ON PROCEDURE hwjy_g1_capture.sp_nd_{proc} TO 'g1_{alias}_agent'@'%';" for alias in sources for proc in ['claim','stage','renew','publish','fail']))
        sql('ods',"""GRANT EXECUTE ON PROCEDURE hwjy_g1_capture.sp_nd_schedule TO 'g1_center'@'%';
         GRANT SELECT,INSERT,UPDATE ON hwjy_g1_capture.int_nd_guard TO 'g1_center'@'%';
         GRANT SELECT,INSERT,UPDATE(revision) ON hwjy_g1_capture.int_nd_floor TO 'g1_center'@'%';
         GRANT SELECT,INSERT ON hwjy_g1_capture.int_nd_permit TO 'g1_center'@'%';
         GRANT SELECT,UPDATE(profile,profile_ref,profile_ver) ON hwjy_g1_capture.int_source_object TO 'g1_center'@'%';
         GRANT SELECT ON hwjy_g1_capture.int_run TO 'g1_center'@'%';
         GRANT INSERT,UPDATE ON hwjy_g1_capture.int_projection_work TO 'g1_work'@'%';"""+
         ''.join(f"GRANT SELECT ON hwjy_g1_capture.{t} TO 'g1_work'@'%','g1_ods_query'@'%';" for t in ['v_nd_history','int_run','int_source_object','ods_batch','int_checkpoint','int_projection_work']))
        print('Source catalog registered. Start the worker before checking its lease.')
    finally:
        run('docker','exec','-u','0',ids['edge'],'find',dest,'-maxdepth','1','-type','f','-delete')
if __name__=='__main__':setup()
