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

# Local client target rules. A legacy ZIP must never score the ground selection as submission.
GROUND={785128611643392 >> 32, 801294868545536 >> 32, 801359293054976 >> 32, 807282052956160 >> 32, 808261305499648 >> 32, 808433104191488 >> 32, 808703687131136 >> 32, 812732366454784 >> 32, 812990064492544 >> 32, 814201245270016 >> 32, 869606323388416 >> 32, 985514605805568 >> 32, 993073748246528 >> 32, 996745945284608 >> 32, 996750240251904 >> 32, 996754535219200 >> 32, 996758830186496 >> 32, 998000075735040 >> 32, 998094565015552 >> 32, 998158989524992 >> 32, 999090997428224 >> 32, 1159319047372800 >> 32, 2025029835423744 >> 32, 2145301804613632 >> 32, 2157001295527936 >> 32, 2292571938226176 >> 32, 2296252725198848 >> 32, 2524220999335936 >> 32, 2917201916985344 >> 32, 3402082249867264 >> 32, 3406411576901632 >> 32, 3431223602970624 >> 32, 3963997116170240 >> 32, 3991184259153920 >> 32, 3996475658862592 >> 32, 4085454496333824 >> 32, 4491487819595776 >> 32, 4560014022803456 >> 32}
def is_ground(event):
    key=event.get("ability_id","")
    return event.get("evidence")=="ground_target" or (key.isdecimal() and (int(key)>>32) in GROUND)

def classify_ground(event, info, aligned, lo, hi, spans, times, clicks):
    if hi<lo: raise ValueError('Reversed ready-time bounds')
    if not info:return 'ground_confirmation_unknown',0
    if any(event[k]!=info[k] for k in ('actor_id','ability_id','fight','setup','button_id','event_utc','method')):
        return 'ground_inconsistent_records',0
    if info['status'] not in ('candidate','candidate_clock_review'):
        return 'ground_'+info['status'],0
    if info['clicks_enabled']!='1':return 'ground_clicks_off',0
    if info['letter_summary']=='1' or event.get('timing_only')=='1':return 'ground_summary_only',0
    if not aligned:return 'ground_alignment_required',0
    activation=utc(aligned)
    selection=utc(info['selection_utc'])
    confirm=utc(info['confirmation_utc'])
    first_seen=utc(info['log_seen_utc'])
    if not (selection<confirm<=activation<=first_seen) or abs((activation-utc(event['event_utc'])).total_seconds())>1:
        return 'ground_clock_review',0
    if selection not in times or not event['button_id']:return 'ground_unverified_selection',0
    kind=info['confirmation_kind']
    if kind not in ('repeat_key','left_click'):return 'ground_confirmation_unknown',0
    if confirm not in (times if kind=='repeat_key' else clicks):return 'ground_unverified_confirmation',0
    # Independently require a unique selection and one subsequent possible commit.
    begin=utc(event['event_utc'])-timedelta(milliseconds=int(info['lookback_ms']))
    if [t for t in times if begin<=t<=activation]!=([selection,confirm] if kind=='repeat_key' else [selection]):
        return 'ground_ambiguous',0
    if [t for t in clicks if selection<=t<=activation]!=([confirm] if kind=='left_click' else []):
        return 'ground_ambiguous',0
    if not any(s<=selection<confirm<=activation<=e and 0<=g<=25 for s,e,g in spans):
        return 'ground_partial_coverage',0
    # Only the possible confirmation participates in the diagnostic comparison.
    probe=dict(event, event_utc=aligned, ability_id='0',evidence='candidate')
    status,n=classify(probe,lo,hi,spans,[confirm])
    return 'ground_candidate_'+status,n

def classify(event, lo, hi, spans, times):
    # All bounds are in the same observer clock. Conservative with polling uncertainty.
    if hi<lo: raise ValueError('Reversed ready-time bounds')
    if is_ground(event):return 'ground_confirmation_unknown',0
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
        by_event[k]=(utc(r['ready_low_utc']),utc(r['ready_high_utc']),r.get('activation_local_utc',''))
    counts=Counter()
    with zipfile.ZipFile(archive) as z:
        coverage=defaultdict(list)
        taps=defaultdict(list)
        ground={};clicks=defaultdict(list)
        if 'ground_targets.csv' in z.namelist():
            for row in rows(z,'ground_targets.csv'):
                key=row['part'],row['line']
                if key in ground:raise ValueError('Duplicate ground row')
                ground[key]=row
        if 'left_clicks.csv' in z.namelist():
            for row in rows(z,'left_clicks.csv'):
                clicks[row['fight'],row['setup'],row['part'],row['actor_id']].append(utc(row['click_utc']))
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
            a,b,aligned=by_event.pop(k)
            f=r['fight'],r['setup'],r['part'],r['actor_id']
            times=taps[r['fight'],r['setup'],r['button_id']]
            if is_ground(r) or k in ground:
                status,n=classify_ground(r,ground.get(k),aligned,a,b,coverage[f],times,clicks[f])
            else:
                status,n=classify(r,a,b,coverage[f],times)
            output.writerow([safe(r[x]) for x in cols]+[a.isoformat(),b.isoformat(),status,n])
            counts[status]+=1
    for (part,line),(a,b,aligned) in by_event.items():
        output.writerow([safe(part),safe(line)]+['']*6+[a.isoformat(),b.isoformat(),'no_input_record',0])
        counts['no_input_record']+=1
    return counts

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('zip',type=Path)
    p.add_argument('deadlines',type=Path,help='CSV with part,line,ready_low_utc,ready_high_utc and optional independently aligned activation_local_utc for ground targets')
    p.add_argument('output',type=Path,help='New CSV file')
    args=p.parse_args()
    with args.deadlines.open(encoding='utf-8-sig',newline='') as f,args.output.open('x',encoding='utf-8',newline='') as out:
        print(dict(evaluate(args.zip,csv.DictReader(f),out)))
