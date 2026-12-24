"""Stage and check the two releases against the source commit and GitHub's asset digests."""
import hashlib,json,os,subprocess,sys,time,http.client
from pathlib import Path
repo='jyoung2000/mCo-op'
tip='b2190028ff367256f3c6168ae1806bccffa32baf'
kit=Path(__file__).resolve().parent
inst=Path.cwd()/'installer'
mod='v0.1.3'
app='installer-v0.1.7'
versions={mod:('MCo-op 0.1.3 for Java 26.3 - Bedrock LAN preview','mod-release.md',
               ['MCo-op-0.1.3.jar','MCo-op-Bedrock-26.3-win-x64.zip']),
          app:('MCo-op Installer 0.1.7 - Windows x64','installer-release.md',['MCo-op-Installer.exe'])}
def gh(*args):
    return subprocess.check_output(['gh',*args],encoding='utf8').strip()
def api(path):
    return json.loads(gh('api',f'repos/{repo}/{path}'))
def verify(ok,reason):
    if not ok:raise SystemExit(reason)
def change(path,payload):
    return json.loads(subprocess.check_output(['gh','api','--method','POST' if path=='releases' else 'PATCH',
        f'repos/{repo}/{path}','--input','-'],input=json.dumps(payload).encode()))
def record(tag,required=True):
    for wait in [0,2,4,8]:
        time.sleep(wait)
        records=[r for r in api('releases?per_page=100') if r['tag_name']==tag or
                 (r['draft'] and r['name']==versions[tag][0] and r['target_commitish']==tip)]
        verify(len(records)<2,'Multiple drafts for '+tag)
        if records:
            r=api("releases/"+str(records[0]['id']))
            print('Found',tag,r['id'],r['tag_name'],'draft',r['draft'],len(r['assets']),'assets')
            verify(r['target_commitish']==tip and r['name']==versions[tag][0] and r['prerelease']==(tag==mod),'Unexpected release '+tag)
            return r
        if not required:return None
    raise SystemExit('Draft not visible for '+tag)
def folder(tag):return inst/('payload' if tag==mod else 'publish')
def digest(p):
    with p.open('rb') as f:return 'sha256:'+hashlib.file_digest(f,'sha256').hexdigest()
def confirm(tag,download=False):
    for wait in [0,2,5,8]:
        time.sleep(wait)
        r=record(tag)
        if len(r['assets'])==len(versions[tag][2]) and all(a.get('digest') for a in r['assets']):break
    verify(r and sorted(a['name'] for a in r['assets'])==sorted(versions[tag][2]),'Missing or unexpected assets')
    for a in r['assets']:
        dest=folder(tag)/a['name']
        if download:
            dest.parent.mkdir(exist_ok=True)
            with dest.open('wb') as f:
                subprocess.run(['gh','api',f"repos/{repo}/releases/assets/{a['id']}",'-H','Accept: application/octet-stream'],stdout=f,check=True)
        verify(a['state']=='uploaded' and a['size']==dest.stat().st_size and a['digest']==digest(dest),'Upload mismatch for '+str(dest))
        print('Verified',a['name'],a['digest'])
    return r
def draft(tag):
    title,notes,names=versions[tag]
    r=record(tag,required=tag==mod)
    if not r:
        verify(not api('git/matching-refs/tags/'+tag),'Tag already exists '+tag)
        r=change('releases',dict(name=title,tag_name=tag,target_commitish=tip,draft=True,
                 prerelease=(tag==mod),body=(kit/notes).read_text(encoding='utf8')))
        print('Staged',r['id'],r['tag_name'])
    for name in names:
        if name not in {a['name'] for a in r['assets']}:
            verify(r['draft'],'Refusing to alter an existing release')
            p=folder(tag)/name
            host=http.client.HTTPSConnection('uploads.github.com',timeout=300)
            with p.open('rb') as f:
                host.request('POST',f"/repos/{repo}/releases/{r['id']}/assets?name={name}",body=f,headers={
                    'Authorization':'Bearer '+os.environ['GH_TOKEN'],'User-Agent':'MCo-op-publish',
                    'Content-Type':'application/octet-stream','Content-Length':str(p.stat().st_size)})
            response=host.getresponse()
            verify(response.status==201,'Upload failure '+str(response.status))
            verify(json.loads(response.read())['digest']==digest(p),'Uploaded file differs from the build')
            host.close()
    confirm(tag)
verify(api('commits/main')['sha']==tip,'main has changed')
if sys.argv[1]=='mod':draft(mod)
elif sys.argv[1]=='download':confirm(mod,True)
elif sys.argv[1]=='installer':draft(app)
elif sys.argv[1]=='publish':
    for tag in [mod,app]:confirm(tag)
    for tag in [mod,app]:
        r=record(tag)
        if r['draft']:
            verify(not api('git/matching-refs/tags/'+tag),'Conflicting tag '+tag)
            result=change("releases/"+str(r['id']),dict(tag_name=tag,target_commitish=tip,draft=False,
                                  prerelease=(tag==mod),make_latest='false' if tag==mod else 'true'))
            verify(not result['draft'] and result['tag_name']==tag,'Release did not publish')
            print(result['html_url'])
            time.sleep(5)
        verify(not confirm(tag)['draft'] and api('commits/'+tag)['sha']==tip,'Tag verification failed')
    verify(api('releases/latest')['tag_name']==app,'Check the latest release')
else:raise SystemExit('Unknown step')
