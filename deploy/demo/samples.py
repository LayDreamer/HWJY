from install import *
def link():
    db('link','hwjy_i01')
    account('link','link_app',pwd('link_app'))
    grant('link','hwjy_i01','link_app','SELECT')
    def do(stmt):return script('link','hwjy_i01',stmt)
    if not exists('link','hwjy_i01','mkt_cd_head'):do(file('experiments/marketing/design/main.sql').split('START TRANSACTION;')[0])
    for name,table in [('experiments/messaging/messages','pub_outbox'),('experiments/membership/up','mkt02_member'),('experiments/integration/engagement','mkt_link_scope'),('experiments/integration/adoption','mkt_link_feed')]:
        feature('link','hwjy_i01',name+'.sql',table)
    if do('SELECT COUNT(*) FROM mkt_link_scope')=='0':
        do("""START TRANSACTION;
        INSERT INTO mkt_link_scope VALUES(1,850802000000000001,51001,'DL01','SHOP01','河西','00018','OLD-01','A04-MAP-1','A03-REL-1','A04-OLD-6','P-850802000000000001-51001-00018','MAPV1',1);
        INSERT INTO mkt_link_feed VALUES('MAPV1','T1','71','S1','1','717','SKU1',1);
        INSERT INTO mkt_link_grant VALUES """+','.join("(850803000000000001,'"+r+"',UTC_TIMESTAMP()+INTERVAL 365 DAY,1)" for r in ['manager','dealer','member','editor','store','reviewer'])+';COMMIT;')
    tables=do('SHOW TABLES').splitlines()
    do(''.join(f"GRANT INSERT{'' if t.endswith(('audit','history','access','receipt','revision','inbox')) else ',UPDATE'} ON hwjy_i01.{t} TO 'link_app'@'%';" for t in tables if t not in ['mkt_link_scope','mkt_link_feed','mkt_link_grant']))
def feed():
    db('feed','collect02_main')
    def do(stmt):return script('feed','collect02_main',stmt)
    if not exists('feed','collect02_main','dq_issue'):
        ddl=file('experiments/collection/access/001.main.sql')
        do(ddl[ddl.index('CREATE TABLE dq_issue'):].split('START TRANSACTION')[0])
    feature('feed','collect02_main','experiments/governance/mapping/candidate.sql','mdm_d01_scope')
    feature('feed','collect02_main','experiments/collection/connectors/main.up.sql','int_c02_access')
    for user in ['i02_feed','i02_worker']:account('feed',user,pwd(user))
    grant('feed','collect02_main','i02_worker','SELECT')
    for user,tables in [('i02_worker','mdm_d01_scope mdm_d01_rule std_d01_audit std_projection_applied std_d01_fact dq_d01_case dq_issue std_c02_batch std_c02_line'),('i02_feed','std_c02_cursor std_c02_receipt')]:
        do(''.join(f"GRANT INSERT,UPDATE ON collect02_main.{t} TO '{user}'@'%';" for t in tables.split()))
    grant('feed','collect02_main','i02_feed','SELECT')
    if do('SELECT COUNT(*) FROM mdm_d01_scope')=='0':
        for i in [1,2]:
            rows=[]
            for actor,rights in [('worker','read products run'),('MAPV'+str(i)+'/'+str(850803000000000001+100*(i-1)),'read products audit adopt')]:
                for r in rights.split():rows.append(f"('T1','7{i}',1,'Nanda','S{i}','Marketing','{actor}','{r}')")
            do(f"INSERT INTO mdm_d01_scope(tenant,org) VALUES('T1','7{i}');INSERT INTO int_c02_access VALUES "+','.join(rows)+';')
    if do('SELECT COUNT(*) FROM std_c02_batch')=='0':
        print(run('docker','exec','-i','-e','HWJY_I02=split-v1',ids['edge'],'dotnet','/seed/I02.Worker/I02.Worker.dll','publish',stdin=json.dumps(dict(port=46002,uuid=uuids['feed'],password=pwd('i02_worker')))))
        do("ALTER USER 'i02_worker'@'%' ACCOUNT LOCK;")
def governance():
    server='work'
    for schema in ('data01_main','data01_ods'):db(server,schema)
    if not exists(server,'data01_main','dq_issue'):
        ddl=file('experiments/collection/access/001.main.sql')
        script(server,'data01_main','\n'.join(re.search('CREATE TABLE '+t+' [^;]+;',ddl).group(0) for t in ['pub_worker_lease','dq_issue','std_projection_applied'])+"INSERT INTO pub_worker_lease(resource_key) VALUES ('goods');")
    feature(server,'data01_main','experiments/governance/mapping/candidate.sql','mdm_d01_scope')
    if not exists(server,'data01_ods','lab_publication'):script(server,'data01_ods',read('tools/data01/fixture.sql'))
    sql(server,"CREATE USER IF NOT EXISTS 'g1_def'@'%' ACCOUNT LOCK; GRANT SELECT,INSERT,UPDATE,EXECUTE ON data01_ods.* TO 'g1_def'@'%';")
    if not exists(server,'data01_ods','int_projection_work'):
        for version in ('001','002','004','005','006','007'):
            ddl=file('experiments/collection/access/'+version+'.ods.sql')
            script(server,'data01_ods','\n'+re.sub(r'CREATE DEFINER=[^\n]+ PROCEDURE [\s\S]*?\nEND;',lambda m:'\nDELIMITER $$\n'+m[0][:-1]+'$$\nDELIMITER ;\n',ddl))
    account(server,'data01',pwd('data01'))
    grant(server,'data01_main','data01','SELECT,INSERT,UPDATE')
    sql(server,"GRANT SELECT ON data01_ods.int_run TO 'data01'@'%';GRANT SELECT ON data01_ods.int_source_object TO 'data01'@'%';GRANT SELECT ON data01_ods.v_nd_history TO 'data01'@'%';")
    sql(server,"GRANT SELECT ON data01_ods.lab_publication TO 'data01'@'%';GRANT SELECT,INSERT,UPDATE ON data01_ods.int_projection_work TO 'data01'@'%';")
    if sql(server,'SELECT COUNT(*) FROM data01_main.mdm_d01_scope')=='0':
        sql(server,"INSERT INTO data01_main.mdm_d01_scope VALUES ('T1','E1',0),('T1','E2',0),('T2','E1',0)")
    if sql(server,'SELECT COUNT(*) FROM data01_ods.lab_publication')=='0':
        names=json.loads(read('tools/data01/tables.json'))
        rows=[]
        for i,(source,kind) in enumerate([(src,'Product') for src in ['Nanda','ETS','EAS','NC','OA']]+[('Nanda',t) for t in names],1):
            line=dict(key='P01',code='A01',row='L'+str(i),doc='SO-'+str(i),unit='箱',spec='500ml',quantity=i+1,org='E1',at='2026-01-01T00:00:00Z',fields=dict(state='S',amount='3.40'))
            body=json.dumps([line],ensure_ascii=False,separators=(',',':')).encode()
            rows.append(f"({i},'T1','E1','{source}','S1','{kind}','v{i}',DATE_ADD('2026-06-01',INTERVAL {i} SECOND),1,'{hashlib.sha256(body).hexdigest().upper()}',CONVERT(0x{body.hex()} USING utf8mb4),'Published')")
        sql(server,'INSERT INTO data01_ods.lab_publication VALUES '+','.join(rows))
if __name__=='__main__':
    for name in sys.argv[1:]:
        {'link':link,'feed':feed,'governance':governance}[name]()
        print(name,'initialized')
