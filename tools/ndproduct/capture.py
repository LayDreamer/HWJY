"""Offline Product contract and synthetic fixtures. No source connection or credential lookup."""
from pathlib import Path
import datetime as dt
import hashlib
import json

root=Path(__file__).resolve().parents[2]
state=root.parent/'Runtime'/'Product'

def check(ok,reason):
    if not ok: raise ValueError(reason)

def read(path):
    return json.loads(path.read_text('utf-8-sig'))

fields='id company_id catgory_id name pcode time spec pack_level pack_rate pure delete is_checked'.split()
def contract():
    obj,=[o for o in read(root/'src/collectors/HWJY.Collector.Core/catalog.json')['master'] if o['name']=='Product']
    check(obj['fields']==fields and obj['scope']=='company_id' and obj['pk']=='id','CATALOG')
    return obj
def sha(s):return hashlib.sha256(s.encode()).hexdigest()
def stamp():return dt.datetime.now(dt.timezone.utc).isoformat()
def pack(x):return json.dumps(x,ensure_ascii=False,separators=(',',':'),sort_keys=True,default=str)
