from collection import *
def launch():
    apps={}
    for kind,row in profiles.items():
        server,main,log,prefix,manifest,actor,uid,org,role,port,grants=row
        where=state/('api-'+kind)
        where.mkdir(exist_ok=True)
        url=f'http://127.0.0.1:{port}'
        grpc=f'http://127.0.0.1:{port+1}'
        module='HWJY.Data' if kind in ('A04','G1') else 'Hwjy.Public' if kind=='PUB' else 'HWJY.Marketing'
        env=dict(dev,ADMINCORE_CONFIGCENTER_PATH='/tmp/config',ReliableMessaging__Enabled='false')
        uuid=uuids[server]
        flags={'A03':{'HWJY_CT_LAB':'isolated','CT_LAB_UUID':uuid,'CT_API_PORT':str(port)},
           'A04':{'HWJY_A04_LOCAL':'lab','HWJY_A04_UUID':uuid},
           'A05':{'HWJY_A05_LAB':'stocktake-v1','HWJY_A05_UUID':uuid,'HWJY_CHANNEL_LAB':'synthetic-v1','HWJY_INTEGRATION':'split-review-v1','HWJY_LINK_UUID':uuids['link'],'HWJY_LINK_PORT':'46001','HWJY_I02':'split-v1','HWJY_I02_UUID':uuids['feed'],'HWJY_I02_PORT':'46002','HWJY_MKT03':'trial-v1'},
           'A06':{'HWJY_M02_LAB':'b72f91','HWJY_M02_UUID':uuid},
           'PUB':{'HWJY_PUB01':'1','HWJY_PUB01_SERVER':uuid,'DB_HOST':'db','DB_PORT':'33307'},'G1':envg}
        env.update(flags[kind])
        if kind.startswith('A'):env.update(HWJY_I01=kind,HWJY_I01_SAMPLE='split-v1')
        def cs(dbname,user):
            host='db' if kind=='PUB' else '127.0.0.1'
            n=35493 if kind=='G1' else dbs[server]
            return f'Server={host};Port={n};Database={dbname};User ID={user};Password={pwd(user)};SslMode=Required;MaximumPoolSize=10'
        opts={'AppConfig':dict(urls=[url],assemblyNames=['ZhonTai.Admin','Hwjy.G0',module],varifyCode={'enable':False},miniProfiler=False,defaultPassword=key('private/default'+kind),swagger={'url':url,'enableAutoSync':False}),
            'Kestrel':{'Endpoints':{'Default':{'Url':url},'Grpc':{'Url':grpc,'Protocols':'Http2'}}},
            'JwtConfig':{'securityKey':key('private/jwt'+kind)},
            'RpcConfig':{'Endpoints':[dict(Name='admin',HttpUrl=url,GrpcUrl=grpc)]},
            'TaskScheduler':{'Modules':[dict(Name='admin',HttpUrl=url,GrpcUrl=grpc)]},
            'DbConfig':{'connectionString':cs(main,prefix+'_app'),'dbs':[{'connectionString':cs(log,prefix+'_log')}]},
            'P0SchemaGuard':dict(Enabled=True,ServerUuid=uuid,ManifestPath='/app/'+manifest,LogManifestPath='/app/database/mysql/dev-log.json',Database=main,LogDatabase=log,Account=prefix+'_app@%',LogAccount=prefix+'_log@%')}
        save(where/'zzDemo.Development.json',opts)
        mount=[vol('database','/app/database'),vol(where,'/demo'),vol('src/modules/admin/ZhonTai.Admin.Host/ConfigCenter','/config'),vol('src/modules/admin/ZhonTai.Admin.Host/appsettings.json','/app/appsettings.json'),vol('src/modules/admin/ZhonTai.Admin.Host/appsettings.Development.json','/app/appsettings.Development.json')]
        cmd='set -eu; umask 077; mkdir -p /tmp/config; cp /config/*.json /demo/*.json /tmp/config/; '
        if kind=='A03':
            key('api-A03/probe')
            cmd+='export CT_INDEX_KEY=$$(cat /demo/probe); '
        if kind=='A05':
            for var,user in [('HWJY_LINK_DB','link_app'),('HWJY_I02_DB','i02_feed')]:
                (where/user).write_text(pwd(user))
                cmd+=f'export {var}=$$(cat /demo/{user}); '
        if kind=='G1':
            for name in ['instances.json','sandbox.ready','g1_app.key','g1_log.key','g1_query.key','g1_govern.key','g1_ods_query.key','g1_center.key','g1_work.key']:
                mount.append(vol(state/'g1'/name,g1+'/lab/'+name))
        cmd+='exec dotnet ZhonTai.Admin.Host.dll'
        health={'test':['CMD','bash','-c',f"exec 3<>/dev/tcp/127.0.0.1/{port}; printf 'GET /health/ready HTTP/1.1\\r\\nHost: localhost\\r\\nConnection: close\\r\\n\\r\\n' >&3; read -r line <&3; [[ $$line == *' 200 '* ]]"],'interval':'15s','start_period':'35s','timeout':'6s','retries':5}
        apps[kind.lower()]=dict(base,**ns,image='hwjy-host:local-base-a3bd0f2',environment=env,volumes=mount,tmpfs=['/tmp'],entrypoint=['bash','-c',cmd],healthcheck=health)
    data=state/'governance'
    data.mkdir(exist_ok=True)
    for name in ['maker','limited','outside','checker','other','second']:
        (data/('D01_'+name)).write_text(key('keys/data01') if name=='maker' else key('private/d01'+name))
    (data/'D01_DB').write_text(pwd('data01'))
    apps['governance']=dict(base,**ns,image=image,environment=dict(dev,D01_UUID=uuids['work'],D01_FAULT='disabled'),user='app',working_dir='/srv',
      entrypoint=['bash','-ec','for file in /settings/D01_*; do export "$$(basename "$$file")=$$(cat "$$file")"; done; exec dotnet Data01.dll'],
      volumes=[vol(data,'/settings'),vol(art/'data01','/srv')])
    workerKeys=[vol(f,g1+'/lab/'+f.name) for f in (state/'g1').iterdir()
        if f.name not in {'g1_migrate.key','g1_app.key','g1_log.key'}]
    apps['collector']=dict(base,**ns,image=image,environment=dict(dev,**envg,OPENSSL_CONF='/mysql57.cnf'),user='app',working_dir='/srv',
        entrypoint=['dotnet','Hwjy.G1.dll','--worker'],volumes=[*workerKeys,vol(art/'Seed/Hwjy.G1','/srv'),vol('deploy/demo/mysql57.cnf','/mysql57.cnf')],
        healthcheck={'test':['CMD','dotnet','Hwjy.G1.dll','health'],'interval':'30s','start_period':'30s','timeout':'10s','retries':3})
    save(state/'services.json',apps)
    compose()
    selected=sys.argv[1:] or list(apps)
    try:run(*dc,'up','-d','--no-deps',*selected)
    finally:inventory()
    print('Started',selected)
if __name__=='__main__':launch()
