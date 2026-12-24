"""Prepare the exact catalog payloads from the packaged helper, release inputs and vendor assets."""
from pathlib import Path
from hashlib import sha256
from zipfile import ZipFile,ZipInfo
import json,subprocess,sys,io,shutil
stage=Path(__file__).resolve().parent
out=Path.cwd()
def check(data,h,name):
    if sha256(data).hexdigest()!=h:
        raise ValueError('Digest mismatch for '+name+' got '+sha256(data).hexdigest())
    return data
with ZipFile(stage/'bedrock-files.zip') as files:
    hashes={k:h for h,k in (line.split('  ',1) for line in files.read('SHA256SUMS.txt').decode().splitlines())}
    if sys.argv[1]=='source':
        key='Source/BedrockLAN-MCo-op-source.zip'
        ZipFile(io.BytesIO(check(files.read(key),hashes[key],key))).extractall(out)
        sys.exit(0)
    dest=out/'MCo-op-Bedrock-26.3-win-x64.zip'
    with ZipFile(dest,'w') as z:
        for name,url in json.loads((stage/'layout.json').read_text()).items():
            if url.startswith('https://cdn.modrinth.com/'):
                target=out/Path(name).name
                if not target.exists():
                    subprocess.run(['curl','--proto','=https','-fsSL','--retry','4','--max-time','180','-o',str(target),url],check=True)
                data=target.read_bytes()
            elif url=='BedrockLanAdvertiser.exe':
                data=(out/'publish'/url).read_bytes()
            else:
                data=files.read(name)
            if name!='SHA256SUMS.txt':check(data,hashes[name],name)
            info=ZipInfo(name,(2026,12,24,0,0,0))
            info.external_attr=0o100644<<16
            z.writestr(info,data)
    installer=Path(sys.argv[2])
    payload=installer/'payload'
    payload.mkdir(exist_ok=True)
    for item,root in [(json.loads((installer/'bedrock.json').read_text()),out),
                      (json.loads((installer/'catalog.json').read_text())[0]['mod'],stage)]:
        name=item['name']
        check((root/name).read_bytes(),item['hash'],name)
        shutil.copyfile(root/name,payload/name)
        print('Verified',name,item['hash'])
