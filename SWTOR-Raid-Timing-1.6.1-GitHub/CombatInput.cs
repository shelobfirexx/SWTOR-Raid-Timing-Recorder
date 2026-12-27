using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

// No hooks. The sampler is only constructed for an explicit, nonempty selection.
// A local character's EnterCombat and recurring activations allow a short lease.
// The interval is trimmed back to the last confirmed combat timestamp at export.
sealed class CombatInput {
 [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
 [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
 [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);
 static bool IsDown(int k){return GetAsyncKeyState(k)<0;}
 internal sealed class Tap {
  public DateTime utc;public long qpc;public double gap;public int slot;
 }
 internal sealed class Span {
  public DateTime start,end;public long qStart,qEnd;public int polls;public double worst;
 }
 internal sealed class Act {
  public DateTime utc,seen;public long line;public string skill,name;
 }
 internal sealed class Fight {
  public int number,setup,queue;public string actor,part;public DateTime start,last;
  public readonly List<Span> spans=new List<Span>();
  public readonly List<Tap> clicks=new List<Tap>();
  public readonly List<Tap> taps=new List<Tap>();
  public readonly List<Act> acts=new List<Act>();
 }
 internal readonly List<Fight> fights=new List<Fight>();
 internal readonly List<string> review=new List<string>();
 internal readonly HashSet<string> clockConflict=new HashSet<string>();
 internal readonly Bind[] buttons;
 readonly int[] keys;
 readonly bool[] held,now;
 readonly object gate=new object();
 readonly Func<bool> stopped;
 readonly Func<DateTime> stopUtc;
 volatile bool finish;
 volatile int pid;
 Thread worker;
 Fight current;Span active;
 int plan,queue;bool pause;
 public volatile bool failed;
 public volatile string status="Waiting for your next pull";
 public int Count {get;private set;}
 public int Saved,Matched,Inferred,Known,ClickCount,ClickSaved,GroundCount,GroundKey,GroundLeft;
 public readonly bool clicksEnabled;
 bool leftHeld;
 public bool Paused {get{lock(gate)return pause;}}
 public void Pause(bool value){lock(gate){pause=value;active=null;status=pause?"Paused • resume after typing":"Waiting for combat";}}
 public CombatInput(Bind[] source,Func<bool> stop,Func<DateTime> limit,bool leftClicks=false){
  clicksEnabled=leftClicks;
  if(source==null||source.Length==0||source.Any(b=>!Bind.Valid(b.code))||source.Select(b=>b.code).Distinct().Count()!=source.Length)throw new ArgumentException("Choose distinct combat shortcuts.");
  // Random order prevents the output IDs from revealing a preset or scan order.
  buttons=source.OrderBy(b=>Guid.NewGuid()).ToArray();keys=buttons.Select(x=>x.Key).Distinct().ToArray();
  held=new bool[keys.Length];now=new bool[keys.Length];stopped=stop;stopUtc=limit;
 }
 public void Change(int number,string value){
  lock(gate){
   plan=number;int n;queue=int.TryParse(value,out n)?n:-1;
   current=null;active=null;
  }
 }
 public void ProcessId(int id){lock(gate){if(pid!=id){current=null;active=null;pid=id;}}}
 public void Heartbeat(string part,DateTime stamp,DateTime seen){
  lock(gate){
   if((stamp-seen).TotalMilliseconds>100)clockConflict.Add(part);
   if(current!=null&&current.part==part&&stamp>current.last)current.last=stamp;
  }
 }
 public void Observe(string part,string actor,DateTime t,long line,string kind,string skill,string name,DateTime? firstSeen=null){
  lock(gate){
   if(kind=="enter"){
    current=null;active=null;
    if(pid==0||stopped())return;
    current=new Fight{part=part,actor=actor,number=fights.Count+1,setup=plan,queue=queue,start=t,last=t};
    fights.Add(current);return;
   }
   if(current==null||current.part!=part||current.actor!=actor)return;
   if(kind=="reset"){current=null;active=null;return;}
   if(t<current.start)return;
   if(kind=="exit"){
    current.last=t;current=null;active=null;return;
   }
   if(kind!="ability")return;
   if(t>current.last)current.last=t;
   current.acts.Add(new Act{utc=t,seen=firstSeen??t,line=line,skill=skill,name=name});
  }
 }
 public void Start(){
  worker=new Thread(Loop){IsBackground=true,Name="Consented quickbar timing"};worker.Start();
 }
 public void Join(){finish=true;if(worker!=null)worker.Join();}
 void Loop(){
  bool timer=false;
  try{
   while(!finish&&!stopped()){
    bool sampling=Step(new Clock(),Session.Focused,IsDown);
    if(!sampling&&timer){timeEndPeriod(1);timer=false;}
    if(sampling&&!timer)timer=timeBeginPeriod(1)==0;
    Thread.Sleep(sampling?4:35);
   }
  }catch{failed=true;status="Shortcut sampler unavailable";}
  finally{if(timer)timeEndPeriod(1);}
 }
 internal bool Step(Clock clock,Func<int,bool> front,Func<int,bool> down){
  lock(gate){
   var f=current;var t=clock.utc;int id=pid;
   if(finish||stopped()||pause||id<=0||f==null||t<f.start||(t-f.last).TotalSeconds>8||!front(id)){
    active=null;
    status=pause?"Paused • resume after typing":f==null?"Waiting for your next pull":id<=0||!front(id)?"Waiting for game focus":"Waiting for a fresh log event";
    return false;
   }
   // Safety controls are never emitted, including in the event of a failed sample.
   if(down(13)||down(191)){Pause(true);return false;}
   int mask=(down(16)?1:0)|(down(18)?2:0)|(down(17)?4:0);
   for(int i=0;i<keys.Length;i++)now[i]=down(keys[i]);
   bool left=clicksEnabled&&down(1);
   if(!front(id)||stopped()||finish){active=null;return false;}
   double gap=active==null?0:(clock.q-active.qEnd)*1000.0/Stopwatch.Frequency;
   if(active!=null&&Math.Abs((t-active.end).TotalMilliseconds-gap)>100)clockConflict.Add(f.part);
   if(active==null||gap<=0||gap>25||Math.Abs((t-active.end).TotalMilliseconds-gap)>5){
    // Never manufacture a down event on focus, pause, a clock jump or a polling hole.
    active=new Span{start=t,qStart=clock.q};f.spans.Add(active);
   }else{
    active.worst=Math.Max(gap,active.worst);
    if(left&&!leftHeld){f.clicks.Add(new Tap{utc=t,qpc=clock.q,gap=gap,slot=-1});ClickCount++;}
    for(int i=0;i<keys.Length;i++)if(now[i]&&!held[i]){
     int code=keys[i]*8+mask;
     int index=Array.FindIndex(buttons,b=>b.code==code);if(index<0)continue;
     f.taps.Add(new Tap{utc=t,qpc=clock.q,gap=gap,slot=index});Count++;
    }
   }
   leftHeld=left;Array.Copy(now,held,now.Length);active.end=t;active.qEnd=clock.q;active.polls++;
   status="Sampling • "+Count+" presses"+(clicksEnabled?" • "+ClickCount+" clicks":"");return true;
  }
 }
 public void Export(string path){
  Join();
  foreach(var f in fights){
   if(stopped()&&stopUtc()<f.last)f.last=stopUtc();
   f.taps.RemoveAll(p=>p.utc>f.last||p.utc<f.start);
   f.clicks.RemoveAll(p=>p.utc>f.last||p.utc<f.start);
   ClickSaved+=f.clicks.Count;
   f.spans.RemoveAll(s=>s.start>f.last||s.end<s.start||s.polls<2);
   foreach(var s in f.spans)if(s.end>f.last){
    s.qEnd=s.qStart+(long)((f.last-s.start).TotalSeconds*Stopwatch.Frequency);
    s.end=f.last;
   }
   Saved+=f.taps.Count;
  }
  try{Evidence.Write(this,path);}
  finally{foreach(var f in fights)f.taps.RemoveAll(p=>buttons[p.slot].MatchedOnly);}
 }
}
