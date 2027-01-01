from lab import *
assert sql("SELECT @@server_uuid")==(rt/'uuid').read_text()
basepath=root/'database/mysql'
def load(file): return json.loads((basepath/file).read_text('utf-8-sig'))
def execute(step,op='up'):
    k,h=dict(up=('path','checksum'),down=('rollbackPath','rollbackChecksum'),check=('check','checksumCheck'))[op]
    file=step[k]
    if file=='g2/messages.sql':file='experiments/messaging/messages.sql'
    if file.startswith('nd-product/'):file='experiments/product/adoption/'+file.split('/')[-1]
    data=(basepath/file).read_bytes()
    assert hashlib.sha256(data).hexdigest()==step[h].lower()
    stmt=data.decode('utf-8-sig')
    if 'CREATE PROCEDURE' in stmt:stmt='DELIMITER //\n'+stmt.replace('END;', 'END//\nDELIMITER ;')
    sql(stmt)
    print(step['version'],op,'ok',flush=True)
def exists(table):
    return sql(f"SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name='{table}'")=='1'
def install():
    assert sql('SELECT COUNT(*) FROM pub_catalog_item')=='0'
    if not exists('pub_outbox'):execute(load('g2-main.json')['migrations'][-1])
    assert exists('pub_inbox')
    for file in ['manifest.json','v210.json']:
        step=load('experiments/product/adoption/'+file)
        for op in ['up','down','up','check']:execute(step,op)
    sql("""INSERT INTO base_role_permission(Id,RoleId,PermissionId)
        SELECT p.Id+3000000+r.Id-705220000000010+(r.Id-705220000000010)*1000,r.Id,p.Id FROM base_role r JOIN base_permission p
        ON p.Id IN (726123195100010,726123195100011,726123195100012,726123195100020,726123195200011,726123195200012)
        WHERE r.Id IN (705220000000010,705220000000013)""")
    print('read permissions',sql('SELECT COUNT(*) FROM base_role_permission WHERE PermissionId=726123195100020'))
if __name__=='__main__':install()
