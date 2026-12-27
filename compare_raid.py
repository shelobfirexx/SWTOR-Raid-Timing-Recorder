"""Optional raid leader check. Python 3.10+, standard library. Reads ZIPs without extracting."""
from pathlib import Path
from collections import Counter, defaultdict
from bisect import bisect_left,bisect_right
from datetime import datetime
import csv,io,sys,zipfile,statistics as st,math,re,argparse

def read(z,k):
    if k not in z.namelist():return
    file=z.getinfo(k)
    if file.file_size>1_800_000_000:raise ValueError('Stream too large: '+k)
    with z.open(file) as b,io.TextIOWrapper(b,encoding='utf-8-sig') as f:
        for r in csv.DictReader(f):
            if None in r or None in r.values():
                print('Skipping an incomplete row in',k)
                continue
            yield r
def safe(v):
    if isinstance(v,str) and v.lstrip()[:1] in ('=','@','+','-'):return "'"+v
    return v
def save(path,cols,rows):
    with path.open('w',newline='',encoding='utf-8-sig') as f:
        w=csv.writer(f)
        w.writerow(cols.split())
        for row in rows:w.writerow([safe(v) for v in row])
def stamp(v):return round(datetime.fromisoformat(v.replace('Z','+00:00')).timestamp()*1000)
def pct(z,q=.5):
    if not z:return ''
    v=sorted(z);p=(len(v)-1)*q;i=int(p)
    return round(v[i]+(v[min(i+1,len(v)-1)]-v[i])*(p-i),3)
def sessions(file):
    with zipfile.ZipFile(file) as z:
        ev=defaultdict(list);s=list(read(z,'setup.csv'))
        for row in read(z,'activations.csv'):
            actor=row['actor_id'];skill=row['ability_id']
            if not actor.isdigit() or not skill.isdigit():continue
            ev[actor,skill].append((stamp(row['event_utc']),row['part'],int(row['line']),row['self']))
        for xs in ev.values():xs.sort()
        nets=defaultdict(list);jits=defaultdict(list);ret=Counter()
        frames=defaultdict(Counter)
        for name in z.namelist():
            if re.fullmatch(r'game-\d+/network\.csv',name):
                for r in read(z,name):
                    key=name.split('/')[0],int(r['connection'])
                    if r['status']=='ok' and r['sample_ms']:nets[key].append(float(r['sample_ms']))
                    if r['jitter_ms']:jits[key].append(float(r['jitter_ms']))
                    if r['retransmitted_packets_delta']:ret[key]+=int(r['retransmitted_packets_delta'])
            if re.fullmatch(r'game-\d+/frames\.csv',name):
                for r in read(z,name):
                    ms=float(r['ms_between_presents'])
                    if 0<ms<60000:frames[name.split('/')[0],int(r['swap_chain'])][round(ms,1)]+=1
        def framepct(h,q):
            total=h.total();n=0
            for x in sorted(h):
                n+=h[x]
                if n>=q*total:return x
        streams=[]
        for (seg,key),v in sorted(nets.items()):
            j=jits[seg,key];streams.append([file.name,seg,'TCP',key,len(v),pct(v),pct(v,.95),pct(j),pct(j,.95),ret[seg,key]])
        for (seg,key),v in sorted(frames.items()):
            streams.append([file.name,seg,'frames',key,v.total(),framepct(v,.50),framepct(v,.95),'','',''])
        return ev,s,streams,list(read(z,"zeal_procs.csv"))

def match(A,B):
    # Candidate constant offset from infrequent source/ability combinations.
    # Require unique partners in BOTH directions. No synthetic matches across missing rows.
    common=sorted(A.keys() & B.keys());hist=Counter()
    for k in common:
        a,b=A[k],B[k]
        if max(len(a),len(b))>45:continue
        for x in a:
            for y in b:
                d=y[0]-x[0]
                if abs(d)<86400000:hist[round(d/100)]+=1
    if not hist:
        # Fallback for small ability sets on already synchronised machines.
        for k in common:
            b=[y[0] for y in B[k]]
            for x in A[k][:120]:
                for y in b[bisect_left(b,x[0]-5000):bisect_right(b,x[0]+5000)]:
                    hist[round((y-x[0])/100)]+=1
    if not hist:return None,[]
    guess=100*max(sorted(hist),key=lambda k:(hist[k]+hist[k+1]+hist[k-1],hist[k],-abs(k)))
    def collect(shift,radius):
        output=[]
        for k in common:
            a,b=A[k],B[k];u=[x[0] for x in a];v=[y[0] for y in b]
            for x in a:
                lo=bisect_left(v,x[0]+shift-radius)
                if bisect_right(v,x[0]+shift+radius)!=lo+1:continue
                y=b[lo]
                if bisect_right(u,y[0]-shift+radius)-bisect_left(u,y[0]-shift-radius)!=1:continue
                output.append((x[0],y[0],k,x,y))
        return sorted(output)
    pairs=collect(guess,300)
    if len(pairs)<15:return None,[]
    shift=st.median(y-x for x,y,*_ in pairs)
    pairs=collect(shift,150)
    if len(pairs)<15 or len({k[0] for _,_,k,*_ in pairs})<2:return None,[]
    return shift,pairs

def main(args):
    p=argparse.ArgumentParser(description='Give the reference recorder ZIP first, then other client ZIPs. Or supply one folder of recorder ZIPs.')
    p.add_argument('files',nargs='+',type=Path);p.add_argument('--out',type=Path)
    a=p.parse_args(args);files=a.files
    if len(files)==1 and files[0].is_dir():files=sorted(files[0].glob('Raid-*.zip'))
    if not files:p.error('No Raid-*.zip files found')
    out=a.out or Path('raid-check-'+datetime.now().strftime('%Y%m%d-%H%M%S'))
    out.mkdir(parents=True,exist_ok=False)
    ref=None;coverage=[];streams=[];shifts=[];setups=[];seen=set();procs=[]
    proc_cols="event_utc log_local qpc_seen part line actor_id effect_id event"
    for i,path in enumerate(files,1):
        if path.resolve() in seen:continue
        seen.add(path.resolve())
        try:ev,profiles,data,boosts=sessions(path)
        except (TypeError,ValueError,OSError,KeyError,zipfile.BadZipFile,csv.Error,RuntimeError,OverflowError) as err:
            coverage.append([path.name,'error '+type(err).__name__]+['']*7);continue
        streams+=data
        for r in boosts:procs.append([path.name]+[r.get(k,"") for k in proc_cols.split()])
        for r in profiles:setups.append([path.name]+[r.get(k,'') for k in 'utc player raid_tag discipline level alacrity_rating queue_ms zeal_5pct'.split()])
        n=sum(map(len,ev.values()))
        if not n:
            coverage.append([path.name,'no activations',0]+['']*6);continue
        if ref is None:
            ref=ev;print('Reference',path.name,n);coverage.append([path.name,'reference',n]+['']*6);continue
        offset,z=match(ref,ev)
        if not z:
            coverage.append([path.name,'no reliable overlap',n]+['']*6);continue
        deltas=[b-t-offset for t,b,*_ in z]
        actors=len(set(k[0] for _,_,k,*_ in z))
        coverage.append([path.name,'matched',n,len(z),actors,offset,pct(deltas),pct([abs(x) for x in deltas],.95),round((z[-1][0]-z[0][0])/1000,1)])
        print('Matched',path.name,len(z),'events across',actors,'actors. Other minus reference',offset,'ms.')
        groups=defaultdict(list)
        for v in z:groups[(v[0]-z[0][0])//60000].append(v[1]-v[0]-offset)
        for m,v in sorted(groups.items()):shifts.append([path.name,m,len(v),pct(v),pct(v,.05),pct(v,.95)])
        save(out/('matches-%02d.csv'%i),'reference_unix_ms other_unix_ms other_minus_reference_ms residual_ms actor_id ability_id reference_part reference_line other_part other_line self_reference self_other',
             ([t,b,b-t,b-t-offset,k[0],k[1],x[1],x[2],y[1],y[2],x[3],y[3]] for t,b,k,x,y in z))
    save(out/'coverage.csv','archive status activations matches actors offset_ms median_residual_ms p95_abs_residual_ms matched_span_s',coverage)
    save(out/'drift.csv','archive minute_from_first_match matches median_residual_ms p05_ms p95_ms',shifts)
    save(out/'streams.csv','archive segment type stream observations median_ms p95_ms jitter_median_ms jitter_p95_ms retransmissions',streams)
    save(out/'setups.csv','archive utc player raid_label discipline level alacrity_rating queue_ms zeal_5pct',setups)
    save(out/'zeal_procs.csv','archive '+proc_cols,procs)
    print('Saved',out)
if __name__=='__main__':main(sys.argv[1:])

