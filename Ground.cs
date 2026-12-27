using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using Act=CombatInput.Act;
using Fight=CombatInput.Fight;
using Tap=CombatInput.Tap;

// Snapshot from StatTrace disc.ndjson, ablTargetRule=tgtRuleGround only.
// Skill IDs are compared at ability-family granularity. Never infer from a name or damage radius.
static class Ground {
 static readonly Dictionary<long,string> names=new Dictionary<long,string>{
  {785128611643392L,"Diversion"},
  {801294868545536L,"Hail of Bolts"},
  {801359293054976L,"Stealth Scan"},
  {807282052956160L,"Sweeping Gunfire"},
  {808261305499648L,"Force Storm"},
  {808433104191488L,"Death Field"},
  {808703687131136L,"Revivification"},
  {812732366454784L,"Forcequake"},
  {812990064492544L,"Salvation"},
  {814201245270016L,"Death from Above"},
  {869606323388416L,"Suppressive Fire"},
  {985514605805568L,"Kolto Missile"},
  {993073748246528L,"Plasma Probe"},
  {996745945284608L,""},
  {996750240251904L,""},
  {996754535219200L,""},
  {996758830186496L,""},
  {998000075735040L,""},
  {998094565015552L,""},
  {998158989524992L,""},
  {999090997428224L,"Kolto Bomb"},
  {1159319047372800L,"Incendiary Grenade"},
  {2025029835423744L,"Stealth Scan"},
  {2145301804613632L,"Orbital Strike"},
  {2157001295527936L,"Force in Balance"},
  {2292571938226176L,"Mortar Volley"},
  {2296252725198848L,"Sweeping Blasters"},
  {2524220999335936L,"XS Freighter Flyby"},
  {2917201916985344L,""},
  {3402082249867264L,"Kolto Waves"},
  {3406411576901632L,"Kolto Waves"},
  {3431223602970624L,"Diversion"},
  {3963997116170240L,"Artillery Blitz"},
  {3991184259153920L,"Toxic Haze"},
  {3996475658862592L,"Bushwhack"},
  {4085454496333824L,"Deadly Onslaught"},
  {4491487819595776L,""},
  {4560014022803456L,""},
 };
 public static readonly string[] Labels=names.Values.Where(v=>v!="").Distinct().OrderBy(v=>v).ToArray();
 static long Family(string skill){long id;return long.TryParse(skill,out id)&&id>0?id&~0xffffffffL:0;}
 public static bool Is(string skill){return names.ContainsKey(Family(skill));}
 public static bool Label(string skill,string name,string label){
  if(label=="")return false;
  string ground;
  if(names.TryGetValue(Family(skill),out ground)&&ground!="")return String.Equals(ground,label,StringComparison.OrdinalIgnoreCase);
  return !Labels.Contains(label)&&String.Equals(name,label,StringComparison.OrdinalIgnoreCase);
 }
 public const string Header="part,actor_id,setup,ability_id,fight,line,event_utc,ability,button_id,method,clicks_enabled,lookback_ms,log_seen_utc,selection_utc,confirmation_utc,selection_to_confirmation_ms,confirmation_kind,status,extra_keys,possible_clicks,post_log_input,letter_summary";
 static string Stamp(DateTime t){return t.ToString("yyyy-MM-ddTHH:mm:ss.ffffffZ",Csv.Inv);}
 public const int Lookback=2000;
 public static string Write(CombatInput src,Fight f,Act a,int slot,string method,StreamWriter w){
  src.GroundCount++;
  bool letter=slot>=0&&src.buttons[slot].MatchedOnly;
  DateTime lo=a.utc.AddMilliseconds(-Lookback);
  // The time the recorder read the activation is an upper bound, never substituted as the start.
  DateTime hi=a.seen>a.utc?a.seen:a.utc;
  string status="",kind="";
  Tap open=null,commit=null;
  int extra=0,clicks=0; bool needsClock=false;
  if(a.unsafeTime||src.clockConflict.Contains(f.part)||hi>a.utc.AddSeconds(1))status="clock_conflict";
  else if(slot<0)status="unmapped";
  else if(!f.spans.Any(s=>s.start<=lo&&s.end>=hi))status="partial_coverage";
  else {
   var keys=f.taps.Where(p=>p.slot==slot&&p.utc>=lo&&p.utc<=hi).OrderBy(p=>p.qpc).ToArray();
   if(keys.Length==0)status="selection_unknown";
   else{
    open=keys[0];extra=keys.Length-1;
    var hit=src.clicksEnabled?f.clicks.Where(p=>p.utc>=open.utc&&p.utc<=hi).OrderBy(p=>p.qpc).ToArray():new Tap[0];
    clicks=hit.Length;
    // A click can select another target, and repeated keys can be retries.
    if(f.acts.Any(b=>b!=a&&Is(b.skill)&&b.utc>=open.utc&&b.utc<=hi))status="overlapping_targets";
    else if(extra+clicks==0)status=src.clicksEnabled?"confirmation_unknown":"clicks_off";
    else if(extra+clicks>1)status="ambiguous";
    else{
     Tap second=extra==1?keys[1]:hit[0];
     if(second.qpc<=open.qpc||(second.utc-open.utc).TotalMilliseconds<=Math.Max(open.gap,second.gap))status="order_uncertain";
     else {
      commit=second;kind=extra==1?"repeat_key":"left_click";
      if(extra==1)src.GroundKey++;else src.GroundLeft++;
      needsClock=second.utc>a.utc;
      status=needsClock?"candidate_clock_review":"candidate";
     }
    }
   }
  }
  // For letter and OEM binds, expose only the timing of a fully matched candidate.
  if(letter&&commit==null){open=null;extra=0;clicks=0;}
  w.WriteLine(f.part+","+f.actor+","+f.setup+","+a.skill+","+f.number+","+a.line+","+Stamp(a.utc)+","+Csv.Cell(a.name)+","+
    Evidence.Slot(slot)+","+method+","+(src.clicksEnabled?"1":"0")+","+Lookback+","+Stamp(hi)+","+
    (open==null?"":Stamp(open.utc))+","+(commit==null?"":Stamp(commit.utc))+","+
    (commit==null?"":Csv.Num((commit.utc-open.utc).TotalMilliseconds))+","+kind+","+status+","+
    (open==null?"":extra.ToString(Csv.Inv))+","+(open==null?"":clicks.ToString(Csv.Inv))+","+
    (needsClock?"1":"0")+","+(letter?"1":"0"));
  return status;
 }
}
