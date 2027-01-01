from stack import *
import stack
stack.dbproof()
ids,uuids=stack.ids,stack.uuids
mysql=root/'database/mysql'
def file(name):return read(mysql/name)
def exists(server,schema,table):
    return sql(server,f"SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='{schema}' AND table_name='{table}'")=='1'
def db(server,name):
    sql(server,f'CREATE DATABASE IF NOT EXISTS {name} CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_bin;')
def account(server,user,password):
    assert re.fullmatch('[a-z0-9_]+',user) and re.fullmatch('[a-fA-F0-9]+',password)
    sql(server,f"CREATE USER IF NOT EXISTS '{user}'@'%' IDENTIFIED BY '{password}';")
def grant(server,schema,user,rights):
    scope=schema.replace('_',r'\_')
    sql(server,f"GRANT {rights} ON "+chr(96)+scope+chr(96)+f".* TO '{user}'@'%';")
def feature(server,schema,name,table):
    if not exists(server,schema,table):
        print('Applying',name)
        sql(server,'USE '+schema+';\n'+file(name))
def script(server,schema,stmt):
    return sql(server,'USE '+schema+';\n'+stmt)
def execedge(args,body=''):
    return run('docker','exec','-i',ids['edge'],*args,stdin=body)
# Separate schemas, accounts, keys and isolated runtime profiles. No development DB grants.
profiles={
'A03':('work','ct_main','ct_log','ct','database/i01-a03.json','ctalpha',73031401,73031001,73031011,42010,'0'),
'A04':('work','hwjy_a04_main','hwjy_a04_log','hwjy_a04','database/i01-a04.json','maker',726122904000011,189097691009093,726122904000021,42020,'p.Id BETWEEN 740403000000100 AND 740403000000110'),
'A05':('work','admincore_host','admincore_host_log','a05','database/i01-channel.json','owner',850803000000000001,850802000000000001,850804000000000001,42030,'p.Id BETWEEN 850800000000000001 AND 850800000000000008'),
'A06':('work','hwjy_m02_main','hwjy_m02_log','m02','database/i01-a06.json','editor',730602000000021,730602000000001,730602000000011,42040,'0'),
'PUB':('db','admincore_host','admincore_host_log','hwjy','database/mysql/pub01-main.json','catalogdemo',726122930990011,189097691009093,726122930990021,42050,'p.Id BETWEEN 726122930100010 AND 726122930100027'),
'G1':('g1main','hwjy_g1_main','hwjy_g1_log','g1','database/mysql/experiments/collection/access/main.v7.json','operator',726122800002001,726122800001001,726122800001003,18492,'0')}
def pwd(name):return key('g1/'+name+'.key') if name.startswith('g1_') else key('private/'+name)
def seed(kind):
    server,main,log,prefix,manifest,actor,uid,org,role,port,grants=profiles[kind]
    print('Installing',kind,flush=True)
    m,a,l=[prefix+'_'+x for x in ['migrate','app','log']]
    for s in main,log:db(server,s)
    for user in m,a,l:account(server,user,pwd(user))
    for s in main,log:grant(server,s,m,'SELECT,INSERT,UPDATE,DELETE,CREATE,ALTER,DROP,INDEX,REFERENCES,CREATE TEMPORARY TABLES,CREATE VIEW,SHOW VIEW')
    grant(server,log,l,'SELECT,INSERT')
    grant(server,main,a,'SELECT')
    insert=''
    if kind not in ('A03','G1'):
        if kind in ('A05','A06'):
            insert+="INSERT INTO base_org(Id,TenantId,ParentId,Name,Code,MemberCount,Enabled,Sort,IsDeleted) VALUES(@org,0,0,'模拟运营一部','LOCAL-A',1,1,1,0);"
        insert+="INSERT INTO base_role(Id,TenantId,ParentId,Name,Code,Type,DataScope,Hidden,Sort,IsDeleted) VALUES(@role,0,0,'模拟办理岗','LOCAL-OP',2,3,0,1,0);"
    if kind=='A04':
        insert+="INSERT INTO std_ur_scope(org_id,subject_id,role_id,source_instance,enabled) VALUES(@org,401,@role,'SYN-A',1),(@org,401,@role,'SYN-B',1);"
    conf=dict(kind=kind,log=log,main=main,migrator=m,password=pwd(m),port=str(35493 if kind=='G1' else dbs[server]),manifest=manifest,uuid=uuids[server],admin=key('private/'+kind+'admin'),actor=actor,actorKey=key('keys/'+actor),uid=str(uid),org=str(org),role=str(role),grants=grants,seed=insert)
    print(execedge(['dotnet','/seed/Seed.dll','install'],json.dumps(conf)))
    sql(server,f"GRANT UPDATE ON {main}.base_user TO '{a}'@'%';")
    if kind=='A05':
        for path,table in [('experiments/integration/mandates.sql','mkt_link_mandate'),('experiments/channel/orders/up.sql','mkt_m03_order')]:feature(server,main,path,table)
        for path,num in [('experiments/integration/platform.sql',850816000000000001),('experiments/platform/menu.sql',850820000000000001)]:
            if script(server,main,f'SELECT COUNT(*) FROM base_permission WHERE Id={num}')=='0':script(server,main,file(path))
        if script(server,main,'SELECT COUNT(*) FROM mkt_link_mandate')=='0':
            script(server,main,f"""START TRANSACTION;
            INSERT INTO mkt_link_mandate VALUES({uid},{org},51001,{uid},{role},'owner',UTC_TIMESTAMP()-INTERVAL 1 DAY,UTC_TIMESTAMP()+INTERVAL 365 DAY,1);
            INSERT INTO base_role_permission(Id,RoleId,PermissionId) SELECT 890601000000000000+ROW_NUMBER() OVER(ORDER BY p.Id),{role},p.Id FROM base_permission p
            WHERE (p.Id BETWEEN 850810000000000001 AND 850810000000000008 OR p.Id=850816000000000001 OR p.Id BETWEEN 850820000000000001 AND 850820000000000100) AND NOT EXISTS(SELECT 1 FROM base_role_permission r WHERE r.RoleId={role} AND r.PermissionId=p.Id);COMMIT;""")
    for table in sql(server,f"SELECT table_name FROM information_schema.tables WHERE table_schema='{main}' AND table_type='BASE TABLE' AND table_name REGEXP '^(mkt_|std_ur_|pub_catalog_|pub_outbox|pub_inbox)'").splitlines():
        rights='INSERT' if table.endswith(('audit','event','history','receipt','access','_fact','_item_log','_revision','_command','_inbox')) else 'INSERT,UPDATE'
        sql(server,f"GRANT {rights} ON {main}.{table} TO '{a}'@'%';")
if __name__=='__main__':
    for k in sys.argv[1:]:seed(k)
