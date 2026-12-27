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
  buttons=source.OrderBy(b=>Guid.NewGuid()).ToArray();keys=buttons.Where(b=>!b.Wheel).Select(x=>x.Key).Distinct().ToArray();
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
 WheelReader wheel;
 readonly WheelSteps steps=new WheelSteps();
 int priorMask;
 void Loop(){
  bool timer=false;
  try{
   if(buttons.Any(b=>b.Wheel))wheel=new WheelReader();
   while(!finish&&!stopped()){
    bool sampling=Step(new Clock(),Session.Focused,IsDown);
    if(!sampling&&wheel!=null)wheel.Disable();
    if(!sampling&&timer){timeEndPeriod(1);timer=false;}
    if(sampling&&!timer)timer=timeBeginPeriod(1)==0;
    Thread.Sleep(sampling?4:35);
   }
  }catch{failed=true;status="Shortcut sampler unavailable";}
  finally{if(wheel!=null)wheel.Dispose();if(timer)timeEndPeriod(1);}
 }
 internal bool Step(Clock clock,Func<int,bool> front,Func<int,bool> down,short[] simulatedWheel=null){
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
   // No wheel device is registered without a selected scroll binding and an eligible poll.
   if(wheel!=null)wheel.Poll(active==null);
   if(!front(id)||stopped()||finish){active=null;return false;}
   double gap=active==null?0:(clock.q-active.qEnd)*1000.0/Stopwatch.Frequency;
   if(active!=null&&Math.Abs((t-active.end).TotalMilliseconds-gap)>100)clockConflict.Add(f.part);
   if(active==null||gap<=0||gap>25||Math.Abs((t-active.end).TotalMilliseconds-gap)>5){
    // Never manufacture a down event on focus, pause, a clock jump or a polling hole.
    steps.Reset();active=new Span{start=t,qStart=clock.q};f.spans.Add(active);
   }else{
    active.worst=Math.Max(gap,active.worst);
    if(wheel!=null||simulatedWheel!=null){
     // Reject wheel messages on a modifier boundary instead of guessing which chord fired.
     if(priorMask!=mask)steps.Reset();
     else{
      if(wheel!=null)foreach(short delta in wheel.deltas)WheelTap(f,clock,gap,mask,delta);
      if(simulatedWheel!=null)foreach(short delta in simulatedWheel)WheelTap(f,clock,gap,mask,delta);
     }
    }
    if(left&&!leftHeld){f.clicks.Add(new Tap{utc=t,qpc=clock.q,gap=gap,slot=-1});ClickCount++;}
    for(int i=0;i<keys.Length;i++)if(now[i]&&!held[i]){
     int code=keys[i]*8+mask;
     int index=Array.FindIndex(buttons,b=>b.code==code);if(index<0)continue;
     f.taps.Add(new Tap{utc=t,qpc=clock.q,gap=gap,slot=index});Count++;
    }
   }
   priorMask=mask;leftHeld=left;Array.Copy(now,held,now.Length);active.end=t;active.qEnd=clock.q;active.polls++;
   status="Sampling • "+Count+" presses"+(clicksEnabled?" • "+ClickCount+" clicks":"");return true;
  }
 }
 void WheelTap(Fight f,Clock clock,double gap,int mask,short delta){
  int key=steps.Push(delta);
  if(key==0)return;
  int slot=Array.FindIndex(buttons,b=>b.code==key*8+mask);
  if(slot<0)return;
  f.taps.Add(new Tap{utc=clock.utc,qpc=clock.q,gap=gap,slot=slot});Count++;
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

// One timing observation per Windows packet at most. Do not invent intermediate timestamps.
sealed class WheelSteps {
 int remainder;
 public void Reset(){remainder=0;}
 public int Push(short delta){
  if(delta==0)return 0;
  if((long)delta*remainder<0)remainder=0;
  remainder+=delta;
  if(Math.Abs(remainder)<120)return 0;
  remainder%=120;return delta>0?Bind.WheelUp:Bind.WheelDown;
 }
}

// x64 only. A message-only window on the sampling thread receives raw mouse input.
// Only vertical wheel deltas survive packet decoding. No hooks or input suppression.
sealed class WheelReader:IDisposable {
 [StructLayout(LayoutKind.Sequential)]
 struct Device {public ushort page,usage;public uint flags;public IntPtr target;}
 [StructLayout(LayoutKind.Sequential)]
 struct Msg {public IntPtr hwnd;public uint message;public UIntPtr wParam;public IntPtr lParam;public uint time;public int x,y;public uint reserved;}
 // RAWINPUTHEADER (24 bytes), then RAWMOUSE (24 bytes).
 [StructLayout(LayoutKind.Explicit,Size=48)]
 struct Packet {
  [FieldOffset(0)]public uint type;
  [FieldOffset(28)]public ushort flags;
  [FieldOffset(30)]public short delta;
 }
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]
 static extern IntPtr CreateWindowExW(uint ex,string cls,string name,uint style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr param);
 [DllImport("user32.dll")]static extern bool DestroyWindow(IntPtr h);
 [DllImport("user32.dll")]static extern bool RegisterRawInputDevices(ref Device device,uint count,uint size);
 [DllImport("user32.dll")]static extern bool PeekMessageW(out Msg msg,IntPtr hwnd,uint min,uint max,uint remove);
 [DllImport("user32.dll")]static extern uint GetRawInputData(IntPtr handle,uint command,out Packet packet,ref uint size,uint header);
 [DllImport("user32.dll")]static extern IntPtr DefWindowProcW(IntPtr hwnd,uint msg,UIntPtr wp,IntPtr lp);
 IntPtr window;
 public readonly List<short> deltas=new List<short>();
 static bool Register(IntPtr target){
  var d=new Device{page=1,usage=2,flags=target==IntPtr.Zero?1U:0x100U,target=target};
  return RegisterRawInputDevices(ref d,1,(uint)Marshal.SizeOf(typeof(Device)));
 }
 internal static short Vertical(uint type,ushort flags,short data){
  return type==0&&(flags&0x400)!=0?data:(short)0;
 }
 public void Poll(bool reset){
  if(reset)Disable();
  deltas.Clear();
  if(window==IntPtr.Zero){
   window=CreateWindowExW(0,"STATIC","",0,0,0,0,0,new IntPtr(-3),IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
   if(window==IntPtr.Zero||!Register(window))throw new InvalidOperationException("Wheel timing unavailable.");
   return;
  }
  Msg msg;int read=0;
  while(PeekMessageW(out msg,window,0xff,0xff,1)){
   try{
    if(++read>512){Disable();deltas.Clear();return;}
    uint bytes=48;Packet packet;
    if(GetRawInputData(msg.lParam,0x10000003,out packet,ref bytes,24)!=48)continue;
    short delta=Vertical(packet.type,packet.flags,packet.delta);
    if(delta!=0)deltas.Add(delta);
   }finally{if(window!=IntPtr.Zero)DefWindowProcW(msg.hwnd,msg.message,msg.wParam,msg.lParam);}
  }
 }
 public void Disable(){
  deltas.Clear();
  if(window==IntPtr.Zero)return;
  Register(IntPtr.Zero);DestroyWindow(window);window=IntPtr.Zero;
 }
 public void Dispose(){Disable();}
}
