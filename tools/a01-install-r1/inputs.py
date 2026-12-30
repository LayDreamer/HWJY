from pathlib import Path
import json,zipfile,hashlib,subprocess,os,shutil
def h(b):return hashlib.sha256(b).hexdigest()
def save(p,d):Path(p).write_text(json.dumps(d,indent=1,ensure_ascii=False),encoding='utf-8')
