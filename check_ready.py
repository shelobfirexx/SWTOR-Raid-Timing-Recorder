"""Optional leader-side classification. Independent ready-time bounds in local UTC required."""
import csv
from bisect import bisect_left, bisect_right
from collections import defaultdict, Counter
from datetime import datetime, timezone, timedelta
from pathlib import Path
import argparse
import zipfile
import io

def utc(t):
    d = datetime.fromisoformat(t.replace('Z','+00:00'))
    if d.tzinfo is None:
        raise ValueError('A UTC offset is required')
    return d.astimezone(timezone.utc)

def rows(z,name):
    if z.namelist().count(name)!=1 or z.getinfo(name).file_size>200_000_000:
        raise ValueError('Missing, duplicate or oversized stream '+name)
    with z.open(name) as f, io.TextIOWrapper(f,encoding='utf-8-sig',newline='') as s:
        yield from csv.DictReader(s)

def classify(event, lo, hi, spans, times):
    # All bounds are in the same observer clock. Conservative with polling uncertainty.
    if hi<lo: raise ValueError('Reversed ready-time bounds')
    if event.get('method')=='clock_conflict':return 'clock_conflict',0
    if event.get('timing_only')=='1':return 'summary_only',0
    if not event['queue_ms']:return 'unknown_queue',0
    q=int(event['queue_ms'])
    if not 0<=q<=1000:raise ValueError('Invalid queue window')
    if not q:return 'zero_queue',0
    if not event['button_id']:return 'unknown_binding',0
    finish=utc(event['event_utc'])
    if finish<lo:return 'activation_before_bounds',0
    width=timedelta(milliseconds=q)
    begin=lo-width
    cov=next((g for s,e,g in spans if s<=begin and e>=finish),None)
    if cov is None:return 'partial_coverage',0
    if not 0<=cov<=25:return 'poor_polling',0
    taps=times[bisect_left(times,begin):bisect_right(times,finish)]
    poll=timedelta(milliseconds=cov)
    if any(t-poll>=hi-width and t<=lo for t in taps):return 'inside_all_queue_windows',len(taps)
    if not taps:return 'no_match_observed',0
    if all(t-poll>hi for t in taps):return 'only_seen_after_latest_ready',len(taps)
    return 'timing_ambiguous',len(taps)

def evaluate(archive,deadlines,out):
    by_event={}
    for r in deadlines:
        k=r['part'],r['line']
        if k in by_event:raise ValueError('Duplicate deadline '+repr(k))
        by_event[k]=(utc(r['ready_low_utc']),utc(r['ready_high_utc']))
    counts=Counter()
    with zipfile.ZipFile(archive) as z:
        coverage=defaultdict(list)
        taps=defaultdict(list)
        for r in rows(z,'coverage.csv'):
            coverage[r['fight'],r['setup'],r['part'],r['actor_id']].append((utc(r['start_utc']),utc(r['end_utc']),float(r['max_poll_gap_ms'])))
        for r in rows(z,'presses.csv'):
            taps[r['fight'],r['setup'],r['button_id']].append(utc(r['press_utc']))
        for l in taps.values():l.sort()
        output=csv.writer(out)
        cols=['part','line','actor_id','ability_id','button_id','method','event_utc','queue_ms']
        output.writerow(cols+['ready_low_utc','ready_high_utc','observation','matching_presses'])
        def safe(t):return "'"+t if t.lstrip().startswith(('@','=','+','-')) else t
        for r in rows(z,'press_evidence.csv'):
            k=r['part'],r['line']
            if k not in by_event:continue
            a,b=by_event.pop(k)
            status,n=classify(r,a,b,coverage[r['fight'],r['setup'],r['part'],r['actor_id']],taps[r['fight'],r['setup'],r['button_id']])
            output.writerow([safe(r[x]) for x in cols]+[a.isoformat(),b.isoformat(),status,n])
            counts[status]+=1
    for (part,line),(a,b) in by_event.items():
        output.writerow([safe(part),safe(line)]+['']*6+[a.isoformat(),b.isoformat(),'no_input_record',0])
        counts['no_input_record']+=1
    return counts

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('zip',type=Path)
    p.add_argument('deadlines',type=Path,help='CSV with part,line,ready_low_utc,ready_high_utc')
    p.add_argument('output',type=Path,help='New CSV file')
    args=p.parse_args()
    with args.deadlines.open(encoding='utf-8-sig',newline='') as f,args.output.open('x',encoding='utf-8',newline='') as out:
        print(dict(evaluate(args.zip,csv.DictReader(f),out)))
