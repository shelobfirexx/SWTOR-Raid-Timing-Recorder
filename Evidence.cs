using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Fight=CombatInput.Fight;
using Act=CombatInput.Act;
using Tap=CombatInput.Tap;

// Association with local logged activation. The GCD deadline is NEVER derived here.
static class Evidence {
 sealed class Row {
  public Fight f;
  public Act a;
  public bool covered,trainable,aimTrainable;
  public HashSet<int> aimSeen=new HashSet<int>();
  public List<Tap> window=new List<Tap>();
  public HashSet<int> seen=new HashSet<int>();
 }
 sealed class Map {
  public int slot=-1,n,hit,others,otherHit;
  public double separation,margin;
  public string reason="too_few_observations";
 }
 static string Stamp(DateTime t){return t.ToString("yyyy-MM-ddTHH:mm:ss.ffffffZ",Csv.Inv);}
 internal static string Slot(int i){return i<0?"":"B"+(i+1).ToString("D2",Csv.Inv);}
 static int Width(Fight f){return (f.queue<0?1000:f.queue)+250;}
 static Row[] Build(IEnumerable<Fight> group){
  var rows=new List<Row>();
  foreach(Fight f in group){
   int start=0,aimStart=0;
   foreach(Act a in f.acts.OrderBy(x=>x.utc)){
    var row=new Row{f=f,a=a};
    if(a.unsafeTime){rows.Add(row);continue;}
    DateTime lo=a.utc.AddMilliseconds(-Width(f));
    row.covered=f.spans.Any(s=>s.start<=lo&&s.end>=a.utc);
    // One nominal frame of tolerance for learning the slot only. A button first
    // seen after an activation must never be counted as preceding that activation.
    DateTime upper=a.utc.AddMilliseconds(100);
    row.trainable=f.spans.Any(s=>s.start<=lo&&s.end>=upper);
    // Compare ground selections with equally wide reference windows.
    // This associates a shortcut only. It must not set or extend the queue.
    DateTime open=a.utc.AddMilliseconds(-Ground.Lookback);
    row.aimTrainable=f.spans.Any(s=>s.start<=open&&s.end>=upper);
    while(aimStart<f.taps.Count&&f.taps[aimStart].utc<open)aimStart++;
    for(int k=aimStart;k<f.taps.Count&&f.taps[k].utc<=upper;k++)row.aimSeen.Add(f.taps[k].slot);
    while(start<f.taps.Count&&f.taps[start].utc<lo)start++;
    for(int k=start;k<f.taps.Count&&f.taps[k].utc<=upper;k++){
     if(f.taps[k].utc<=a.utc)row.window.Add(f.taps[k]);row.seen.Add(f.taps[k].slot);
    }
    rows.Add(row);
   }
  }
  return rows.OrderBy(r=>r.a.utc).ToArray();
 }
 static Map Learn(Bind[] buttons,Row[] train,string skill,string name){
  var result=new Map();
  var labels=Enumerable.Range(0,buttons.Length).Where(i=>buttons[i].ability!=""&&Ground.Label(skill,name,buttons[i].ability)).ToArray();
  if(labels.Length==1){result.slot=labels[0];result.reason="player_label";return result;}
  if(labels.Length>1){result.reason="duplicate_label";return result;}
  bool ground=Ground.Is(skill);
  train=train.Where(r=>ground?r.aimTrainable:r.trainable).ToArray();
  var yes=train.Where(r=>r.a.skill==skill).ToArray();
  var no=train.Where(r=>r.a.skill!=skill).ToArray();
  result.n=yes.Length;result.others=no.Length;
  if(yes.Length<6||no.Length<12)return result;
  int best=-1;double second=0;
  for(int i=0;i<buttons.Length;i++){
   if(buttons[i].ability!="")continue;
   int a=yes.Count(r=>(ground?r.aimSeen:r.seen).Contains(i)),b=no.Count(r=>(ground?r.aimSeen:r.seen).Contains(i));
   double d=(double)a/yes.Length-(double)b/no.Length;
   if(d>result.separation){
    second=result.separation;result.separation=d;best=i;result.hit=a;result.otherHit=b;
   }else if(d>second)second=d;
  }
  result.margin=result.separation-second;
  if(best<0||result.hit<.70*yes.Length||result.separation<.45)result.reason="weak_association";
  else if(result.margin<.20)result.reason="ambiguous_buttons";
  else{result.reason="inferred";result.slot=best;}
  return result;
 }
 static string Key(Row r){return r.f.part+","+r.f.actor+","+r.f.setup+","+r.a.skill;}
 static void Score(CombatInput src,Row[] rows,StreamWriter map,StreamWriter results,StreamWriter ground){
  if(rows.Length==0)return;
  // Split chronologically on covered observations. An uncovered tail must
  // not consume an entire validation fold and disable all inference.
  var usable=rows.Where(r=>r.trainable).ToArray();
  int split=usable.Length>=2?Array.IndexOf(rows,usable[usable.Length/2]):rows.Length/2;
  var halves=new Dictionary<string,Map>[2];
  bool unsafeClock=src.clockConflict.Contains(rows[0].f.part);
  var skills=rows.GroupBy(r=>r.a.skill).ToDictionary(g=>g.Key,g=>g.First());
  for(int fold=0;fold<2;fold++){
   var test=fold==0?rows.Take(split).ToArray():rows.Skip(split).ToArray();
   if(test.Length==0)continue;
   DateTime lo=test.First().a.utc.AddSeconds(-2),hi=test.Last().a.utc.AddSeconds(2);
   var train=rows.Where(r=>r.a.utc<lo||r.a.utc>hi).ToArray();
   // Check for aliases across all observed skills, even if one is absent in the test half.
   var groundTrain=train.Where(r=>r.a.utc<lo.AddMilliseconds(-100)||r.a.utc>hi.AddMilliseconds(100)).ToArray();
   var fits=skills.ToDictionary(kv=>kv.Key,kv=>unsafeClock?new Map{reason="clock_conflict"}:Learn(src.buttons,Ground.Is(kv.Key)?groundTrain:train,kv.Key,kv.Value.a.name));
   foreach(var pair in fits.Values.Where(m=>m.slot>=0).GroupBy(m=>m.slot).Where(g=>g.Count()>1).ToList())
    foreach(var m in pair){m.slot=-1;m.reason="ambiguous_abilities";}
   halves[fold]=fits;
  }
  if(halves[0]!=null&&halves[1]!=null){
   foreach(var skill in skills.Keys){
    var a=halves[0][skill];var b=halves[1][skill];
    if(a.slot>=0&&b.slot>=0&&a.slot!=b.slot){a.slot=b.slot=-1;a.reason=b.reason="conflicting_halves";}
   }
  }
  for(int fold=0;fold<2;fold++){
   if(halves[fold]==null)continue;
   var fits=halves[fold];
   var test=fold==0?rows.Take(split).ToArray():rows.Skip(split).ToArray();
   src.review.Add("Setup "+test[0].f.setup+"   /   "+test[0].f.part.Substring(0,Math.Min(3,test[0].f.part.Length))+"   /   "+(fold==0?"First":"Second")+" half");
   foreach(var r in test.GroupBy(x=>x.a.skill).Select(g=>g.First()).OrderBy(x=>x.a.name)){
    Map m=fits[r.a.skill];
    src.review.Add("  "+r.a.name+"    →    "+(m.slot<0?"Unknown":src.buttons[m.slot].Shortcut+"  ["+Slot(m.slot)+"]")+"   ("+m.reason.Replace('_',' ')+")");
    if(m.reason=="inferred")src.Inferred++;
    if(m.reason=="player_label")src.Known++;
    map.WriteLine(Key(r)+","+Csv.Cell(r.a.name)+","+fold+","+Slot(m.slot)+","+m.reason+","+m.n+","+m.hit+","+m.others+","+m.otherHit+","+Csv.Num(m.separation)+","+Csv.Num(m.margin));
   }
   foreach(Row r in test){
    Map m=r.a.unsafeTime?new Map{reason="clock_conflict"}:fits[r.a.skill];var ts=r.window.Where(p=>p.slot==m.slot).ToArray();
    string reason=(unsafeClock||r.a.unsafeTime)?"clock_conflict":!r.covered?"partial_coverage":m.slot<0?"unmapped":ts.Length==0?"no_match_observed":"press_observed";
    bool limited=m.slot>=0&&src.buttons[m.slot].MatchedOnly;
    if(Ground.Is(r.a.skill)){
     Ground.Write(src,r.f,r.a,m.slot,m.reason,ground);
     reason="ground_target";ts=new Tap[0];
    }
    else{
     src.Eligible++;
     if(r.covered&&!unsafeClock&&!r.a.unsafeTime)src.Covered++;
     if(reason=="press_observed")src.Matched++;
     else if(limited)ts=new Tap[0];
    }
    string first=ts.Length==0?"":Csv.Num((r.a.utc-ts.First().utc).TotalMilliseconds);
    string last=ts.Length==0?"":Csv.Num((r.a.utc-ts.Last().utc).TotalMilliseconds);
    results.WriteLine(Key(r)+","+r.f.number+","+r.a.line+","+Stamp(r.a.utc)+","+Csv.Cell(r.a.name)+","+fold+","+(r.f.queue<0?"":r.f.queue.ToString())+","+Width(r.f)+","+Slot(m.slot)+","+m.reason+","+reason+","+(limited?"1":"0")+","+(m.slot<0||reason=="ground_target"?"":ts.Length.ToString())+","+first+","+last);
   }
  }
 }
 public static void Write(CombatInput src,string path){
  using(var taps=Csv.Open(path,"presses.csv","fight,setup,button_id,press_utc,qpc,poll_gap_ms"))
  using(var intervals=Csv.Open(path,"coverage.csv","fight,setup,part,actor_id,start_utc,end_utc,start_qpc,end_qpc,max_poll_gap_ms"))
  using(var map=Csv.Open(path,"ability_matches.csv","part,actor_id,setup,ability_id,ability,held_out_half,button_id,method,training_activations,training_hits,control_activations,control_hits,hit_rate_difference,runner_up_margin"))
  using(var ground=Csv.Open(path,"ground_targets.csv",Ground.Header))
  using(var clicks=src.clicksEnabled?Csv.Open(path,"left_clicks.csv","fight,setup,part,actor_id,click_utc,qpc,poll_gap_ms"):null)
  using(var evidence=Csv.Open(path,"press_evidence.csv","part,actor_id,setup,ability_id,fight,line,event_utc,ability,held_out_half,queue_ms,lookback_ms,button_id,method,evidence,timing_only,matching_downs,first_lead_ms,last_lead_ms")){
   foreach(Fight f in src.fights){
    if(clicks!=null)foreach(Tap p in f.clicks)clicks.WriteLine(f.number+","+f.setup+","+f.part+","+f.actor+","+Stamp(p.utc)+","+p.qpc+","+Csv.Num(p.gap));
    foreach(Tap p in f.taps)if(!src.buttons[p.slot].MatchedOnly)taps.WriteLine(f.number+","+f.setup+","+Slot(p.slot)+","+Stamp(p.utc)+","+p.qpc+","+Csv.Num(p.gap));
    foreach(var s in f.spans)intervals.WriteLine(f.number+","+f.setup+","+f.part+","+f.actor+","+Stamp(s.start)+","+Stamp(s.end)+","+s.qStart+","+s.qEnd+","+Csv.Num(s.worst));
   }
   foreach(var g in src.fights.GroupBy(f=>new{f.part,f.actor,f.setup}))Score(src,Build(g),map,evidence,ground);
   if(src.GroundCount>0){
    src.review.Add("Ground targets   /   "+src.GroundCount+" activations");
    src.review.Add("Possible confirmations   /   "+src.GroundLeft+" clicks, "+src.GroundKey+" second presses");
    src.review.Add("Check the clock before interpreting an apparent late confirmation.");
   }
  }
 }
}
