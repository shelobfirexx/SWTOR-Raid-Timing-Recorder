from pathlib import Path
from zipfile import ZipFile,ZIP_DEFLATED
import hashlib,shutil,sys
root=Path(__file__).parent.resolve()
out=Path(sys.argv[1]).resolve()
base='SWTOR-Raid-Timing-1.6.4'
pkg=out/(base+'-Players')
pkg.mkdir(parents=True,exist_ok=True)
def digest(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def bundle(name,src,files):
 target=out/(base+'-'+name+'.zip')
 with ZipFile(target,'w',compression=ZIP_DEFLATED) as z:
  for f in files:z.write(src/f,f)
 with ZipFile(target) as z:
  assert z.testzip() is None and set(z.namelist())==set(files)
  for f in files:assert z.read(f)==(src/f).read_bytes()
 print(target.name,len(files),target.stat().st_size,digest(target))
files=['SWTOR-Raid-Timing.exe','START HERE.txt','PresentMon-LICENSE.txt']
for n in files:shutil.copy2(root/n,pkg/n)
(pkg/'SHA256SUMS.txt').write_text(''.join(digest(pkg/n)+'  '+n+'\n' for n in files))
bundle('Players',pkg,files+['SHA256SUMS.txt'])
shutil.copy2(root/files[0],out/(base+'.exe'))
shutil.copy2(root/'LEADER.md',out/(base+'-Guide.md'))
bundle('Leader-and-Source',root,['PRIVACY.md','LEADER.md','START HERE.txt','compare_raid.py','check_ready.py','test_ready.py','test_ground.py','package.py','build.ps1','app.manifest','timing.ico','PresentMon.exe','PresentMon-LICENSE.txt']+[n+'.cs' for n in 'PathStats Capture Logs Session Recorder Volunteer VolunteerChecks Quickbars CombatInput Alignment ShortcutHealth HealthChecks Evidence Ground GroundChecks ButtonMap Checks InputChecks ReplayPulls'.split()])
