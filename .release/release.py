"""Stage and check the two releases against the source commit and GitHub's asset digests."""
import hashlib,json,os,subprocess,sys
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
def record(tag):
    records=[r for r in api('releases?per_page=100') if r['tag_name']==tag]
    verify(len(records)<2,'Multiple drafts for '+tag)
    if not records:return None
    r=records[0]
    verify(r['target_commitish']==tip and r['name']==versions[tag][0] and r['prerelease']==(tag==mod),'Unexpected release '+tag)
    return r
def folder(tag):return inst/('payload' if tag==mod else 'publish')
def digest(p):
    with p.open('rb') as f:return 'sha256:'+hashlib.file_digest(f,'sha256').hexdigest()
def confirm(tag,download=False):
    r=record(tag)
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
    r=record(tag)
    if not r:
        verify(not api('git/matching-refs/tags/'+tag),'Tag already exists '+tag)
        gh('release','create',tag,'-R',repo,'--draft','--target',tip,'--title',title,'--notes-file',str(kit/notes),
           '--prerelease' if tag==mod else '--prerelease=false')
        r=record(tag)
    for name in names:
        if name not in {a['name'] for a in r['assets']}:
            verify(r['draft'],'Refusing to alter an existing release')
            gh('release','upload',tag,'-R',repo,str(folder(tag)/name))
    confirm(tag)
verify(api('commits/main')['sha']==tip,'main has changed')
if sys.argv[1]=='mod':draft(mod)
elif sys.argv[1]=='download':confirm(mod,True)
elif sys.argv[1]=='installer':draft(app)
elif sys.argv[1]=='publish':
    for tag in [mod,app]:confirm(tag)
    for tag in [mod,app]:
        if record(tag)['draft']:
            gh('release','edit',tag,'-R',repo,'--draft=false','--latest=false' if tag==mod else '--latest')
        verify(not confirm(tag)['draft'] and api('commits/'+tag)['sha']==tip,'Tag verification failed')
    verify(api('releases/latest')['tag_name']==app,'Check the latest release')
else:raise SystemExit('Unknown step')
