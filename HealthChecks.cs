using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;

static class HealthChecks {
 static int n;
 static void Check(bool ok,string label){if(!ok)throw new Exception("Health check failed: "+label);n++;}
 static DateTime zero=new DateTime(2026,12,26,23,45,0,DateTimeKind.Utc);
 static Clock At(int ms){return new Clock{utc=zero.AddMilliseconds(ms),q=(long)(ms*Stopwatch.Frequency/1000.0)};}
 static CombatInput Create(){
  var s=new CombatInput(new[]{new Bind(392),new Bind(400),new Bind(408)},()=>false,()=>DateTime.MaxValue,true);
  s.ProcessId(7);s.Change(1,"500");return s;
 }
 static string Folder(string root,string name){return Directory.CreateDirectory(Path.Combine(root,name)).FullName;}
 static void SyntheticClock(string root,int error,bool jump,bool disagreement,bool outage=false){
  var s=Create();
  var path=Folder(root,"align"+error+jump+disagreement+outage);
  string game=Folder(path,"game-01");
  var random=new Random(23012);
  var times=new List<int>();
  // Independent presentation cadence with irregular frame intervals. Generate
  // event bursts in the inter-frame region, unbiased by the sampled buttons.
  using(var w=new StreamWriter(Path.Combine(game,"frames.csv"))){
   w.WriteLine("local_time,qpc,swap_chain,ms_between_presents");
   for(int t=0;t<95000;t+=random.Next(7,19)){
    times.Add(t);
    if(outage&&t>=40000&&t<45000)continue;
    var stamp=new DateTimeOffset(zero.AddMilliseconds(t)).ToOffset(TimeSpan.FromHours(1));
    w.WriteLine(stamp.ToString("yyyy-MM-ddTHH:mm:ss.ffffffzzz",Csv.Inv)+","+t+",1,10");
   }
  }
  var f=new CombatInput.Fight{start=zero,last=zero.AddSeconds(100),actor="1",part="p",number=1,setup=1,queue=500};
  s.fights.Add(f);
  f.spans.Add(new CombatInput.Span{start=zero,end=f.last,polls=90});
  for(int j=250;j<times.Count-250;j+=18){
   var when=zero.AddMilliseconds((times[j]+times[j+1])/2);
   bool act=(j/18)%2==1;
   var raw=when.AddMilliseconds(error+(disagreement&&act?22:0));
   s.alignment.Event("p",raw,act);
   s.Heartbeat("p",raw,when.AddMilliseconds(45));
   if(act)f.acts.Add(new CombatInput.Act{utc=raw,seen=when.AddMilliseconds(45),line=j,skill="51",name="Action"});
  }
  if(outage)f.acts.Add(new CombatInput.Act{utc=zero.AddSeconds(98),seen=zero.AddSeconds(99),line=99999,skill="51",name="Action"});
  if(jump)s.alignment.Jump("p");
  s.Export(path);
  if(outage){
   var gap=f.acts.Where(a=>a.seen>=zero.AddSeconds(41)&&a.seen<=zero.AddSeconds(44)).ToList();
   Check(gap.Count>0&&gap.All(a=>a.unsafeTime),"no extrapolation across frame outage");
   Check(f.acts.Last().unsafeTime,"no extrapolation after last frame");
   Check(s.alignment.aligned>100,"retain supported activations around outage");
   Check(File.ReadLines(Path.Combine(path,"press_evidence.csv")).Skip(1).Count(l=>l.Contains(",clock_conflict,clock_conflict,"))==s.alignment.blocked,"blocked activations cannot match");
   return;
  }
  if(jump||disagreement){
   Check(s.alignment.blocked==f.acts.Count&&s.alignment.aligned==0,"reject unstable offset or jump");
   return;
  }
  Check(s.alignment.aligned==f.acts.Count&&s.alignment.aligned>100,"validated window");
  Check(f.acts.All(a=>Math.Abs((a.seen-a.utc).TotalMilliseconds-45)<=2),"alignment sign and time zone");
  Check(!s.clockConflict.Any(),"cleared reversible gap");
  Check(File.ReadLines(Path.Combine(path,"input_alignment.csv")).Skip(1).All(l=>l.EndsWith(",aligned")),"raw and corrected stamps");
 }
 public static void Test(string root){
  using(var notice=new ShortcutNotice())Check(notice.IsPassive,"no focus or click handling in warning window");
  var s=Create();
  Func<int,bool> front=id=>id==7,no=k=>false,never=k=>{throw new Exception("poll while paused");};
  s.Heartbeat("p",zero.AddMilliseconds(410),zero);
  s.Observe("p","1",zero.AddMilliseconds(410),1,"enter","","",zero);
  Check(s.Step(At(0),front,no),"future raw time uses receipt for live eligibility");
  Check(!s.Step(At(4),front,k=>k==13),"chat guard");
  Check(s.Health(At(8).utc,At(8).q)=="paused","persistent pause warning");
  Check(CombatInput.Notify("paused","",0,0)&&!CombatInput.Notify("paused","paused",44,45)&&CombatInput.Notify("paused","paused",45,45),"repeat after deadline");
  Check(CombatInput.Advice("paused",true).Contains("F10")&&!CombatInput.Advice("paused",false).Contains("F10"),"unavailable hotkey fallback");
  s.Observe("p","1",At(2000).utc,2,"ability","a","A");
  s.Observe("p","1",At(3000).utc,3,"exit","","");
  s.Observe("p","1",At(5000).utc,4,"enter","","");
  Check(!s.Step(At(6000),front,never)&&s.PausedActions==1,"no automatic resume on pull");
  s.Pause(false);
  Check(s.Step(At(6100),front,k=>k==49)&&s.Count==0,"resume ignores held press");
  for(int i=0;i<5;i++){
   int ms=7000+4000*i;
   s.Observe("p","1",At(ms).utc,i+5,"ability","a","A");
   s.Step(At(ms),front,no);
  }
  Check(s.Health(At(23000).utc,At(23000).q)=="no_presses","warn for silent sampling");
  s.Step(At(23004),front,k=>k==49);
  Check(s.Health(At(23004).utc,At(23004).q)==""&&s.Count==1,"warning clears on fresh edge");
  s.Step(At(37000),front,never);
  Check(s.Health(At(37000).utc,At(37000).q)=="stale_log","stale combat alert");
  s.failed=true;
  Check(s.Health(At(38000).utc,At(38000).q)=="sampler_failed","failed worker warning");
  var dir=Folder(root,"status");s.Export(dir);
  string status=File.ReadAllText(Path.Combine(dir,"shortcut_status.csv"));
  Check(status.Contains("chat_guard_pause")&&status.Contains("resumed")&&status.Contains("sampler_failed")&&!status.Contains("B01"),"status records no shortcuts");
  var sim=Create();sim.Observe("p","1",zero,1,"enter","","");
  for(int ms=0;ms<=120100;ms+=4){
   int key=49+(ms/1500)%3;
   sim.Step(At(ms),front,k=>k==key&&ms%1500>=1080&&ms%1500<1120);
   if(ms>0&&ms%1500==0)sim.Observe("p","1",At(ms).utc,ms,"ability",key.ToString(),"A"+key);
  }
  sim.Pause(true);
  for(int i=81;i<=320;i++)sim.Observe("p","1",At(i*1500).utc,i*1500,"ability",(49+(i-1)%3).ToString(),"A");
  string tail=Folder(root,"tail");sim.Export(tail);
  Check(sim.Matched==80&&sim.PausedActions==240,"long uncovered tail cannot destroy earlier mapping");
  Check(File.ReadAllLines(Path.Combine(tail,"press_evidence.csv")).Count(row=>row.Contains(",partial_coverage,"))==240,"unobserved presses never imputed");
  SyntheticClock(root,421,false,false);SyntheticClock(root,-180,false,false);
  SyntheticClock(root,421,true,false);SyntheticClock(root,421,false,true);
  SyntheticClock(root,421,false,false,true);
  Console.WriteLine("Clock and shortcut health checks passed: "+n);
 }
}
