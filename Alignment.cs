using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Globalization;

// A registration of the game's log clock to local presentation timing.
// Neither button presses nor assumed activation deadlines enter the fit.
// Keep the original combat file, activations.csv, and sampler QPCs immutable.
sealed class InputClock {
 const int Range=1000;
 const long Width=900000;
 static long Ms(DateTime t){return t.Ticks/TimeSpan.TicksPerMillisecond;}
 static string Iso(DateTime t){return t.ToString("yyyy-MM-ddTHH:mm:ss.ffffffZ",Csv.Inv);}
 sealed class Burst {public long start,last;public bool activation;}
 readonly Dictionary<string,List<Burst>> events=new Dictionary<string,List<Burst>>();
 readonly HashSet<string> jumps=new HashSet<string>();
 internal void Jump(string part){lock(jumps)jumps.Add(part);}
 internal bool systemJump;
 internal int aligned,blocked,uncheckedCount;
 internal void Event(string part,DateTime utc,bool activation){
  List<Burst> data;
  if(!events.TryGetValue(part,out data))events[part]=data=new List<Burst>();
  var t=Ms(utc);
  var last=data.Count>0?data[data.Count-1]:null;
  if(last!=null&&last.last-t>100)Jump(part);
  if(last==null||t-last.last>35)data.Add(new Burst{start=t,last=t,activation=activation});
  else{last.activation|=activation;last.last=Math.Max(last.last,t);}
 }
 // Milliseconds relative to a nearby epoch preserve sub-ms frame times.
 sealed class Frames {
  public long epoch;
  public List<double> t=new List<double>();
  public static Frames Read(string path){
   var frames=new Frames();
   foreach(var folder in Directory.GetDirectories(path,"game-*").OrderBy(s=>s)){
    string file=Path.Combine(folder,"frames.csv");
    if(!File.Exists(file))continue;
    if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0||(File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)continue;
    string chain=null;
    foreach(var row in File.ReadLines(file).Skip(1)){
     int comma=row.IndexOf(','),q=row.IndexOf(',',comma+1),end=row.IndexOf(',',q+1);
     if(comma<0||q<0||end<0)throw new InvalidDataException();
     string next=row.Substring(q+1,end-q-1);
     if(chain!=null&&chain!=next)throw new InvalidDataException();
     chain=next;
     var stamp=DateTimeOffset.ParseExact(row.Substring(0,comma),"yyyy-MM-dd'T'HH:mm:ss.ffffffzzz",Csv.Inv,DateTimeStyles.None).UtcDateTime;
     if(frames.t.Count==0)frames.epoch=Ms(stamp);
     double x=(stamp.Ticks-frames.epoch*10000)/10000.0;
     if(frames.t.Count!=0&&x<=frames.t.Last())throw new InvalidDataException();
     frames.t.Add(x);
    }
   }
   return frames;
  }
  // Rebuild a bounded grid for a single quarter hour. Exclude the neighbourhood
  // of presentation outages from both training and validation.
  public float[] Grid(long start){
   var grid=new float[Width+2*Range+1];
   double origin=start-epoch-Range;
   int j=t.BinarySearch(origin);if(j<0)j=~j;j=Math.Max(1,j);
   for(int i=0;i<grid.Length;i++){
    double x=origin+i;
    while(j<t.Count&&t[j]<x)j++;
    if(j>=t.Count)break;
    if(x<t[j-1]||t[j]-t[j-1]>250)continue;
    grid[i]=(float)Math.Min(4,Math.Min(t[j]-x,x-t[j-1]));
   }
   return grid;
  }
  public bool Inside(long x){
   double v=x-epoch;
   if(t.Count<2||v<t[0]+1300||v>t.Last()-1300)return false;
   return Covered(v);
  }
  public bool Covers(DateTime candidate){
   return Covered((candidate.Ticks-epoch*10000)/10000.0);
  }
  bool Covered(double v){
   int i=t.BinarySearch(v);if(i<0)i=~i;
   else return true;
   return i>0&&i<t.Count&&t[i]-t[i-1]<=250;
  }
 }
 sealed class Window {
  public long start;
  public double mid,peak,score,baseline,contrast;
  public int train,test,delta;
  public bool accept;
  public Burst[] rows;
  public void Fit(Frames frames){
   train=rows.Count(b=>!b.activation);test=rows.Length-train;
   if(train<90||test<40)return;
   mid=Median(rows.Select(b=>(double)b.start));
   var grid=frames.Grid(start);
   var values=new double[2*Range+1];
   // Empirical signal: log bursts concentrate between frame presents.
   foreach(var b in rows)if(!b.activation){
    int j=(int)(b.start-start);
    for(int i=0;i<values.Length;i++)values[i]+=grid[j+i];
   }
   peak=Array.IndexOf(values,values.Max())-Range;
  }
  public void Validate(Frames frames,double origin,double offset,double drift){
   var grid=frames.Grid(start);
   var scan=new double[81];
   foreach(var b in rows)if(b.activation){
    int j=(int)(b.start-start)+Range;
    int shift=(int)Math.Round(offset+(b.start-origin)*drift);
    if(Math.Abs(shift)>Range-40)return;
    baseline+=grid[j];
    for(int i=0;i<scan.Length;i++)scan[i]+=grid[j+shift+i-40];
   }
   score=scan[40]/test;baseline/=test;
   delta=Array.IndexOf(scan,scan.Max())-40;
   contrast=score-scan.Average()/test;
   // A fitted trend has to predict independent activation bursts locally.
   accept=Math.Abs(delta)<=4&&contrast>=.10&&score>=baseline-.025;
  }
 }
 static double Median(IEnumerable<double> v){
  var a=v.OrderBy(x=>x).ToArray();return (a[a.Length/2]+a[(a.Length-1)/2])/2;
 }
 sealed class Model {
  public Dictionary<long,Window> windows=new Dictionary<long,Window>();
  public double origin,offset,drift;
  public bool valid;
  public double Correction(long x){return offset+(x-origin)*drift;}
  public bool CanUse(long x){
   Window w;return valid&&windows.TryGetValue(x-x%Width,out w)&&w.accept;
  }
  public void Fit(Frames frames,List<Burst> bursts){
   foreach(var g in bursts.Where(b=>frames.Inside(b.start)).GroupBy(b=>b.start-b.start%Width)){
    var w=new Window{start=g.Key,rows=g.ToArray()};windows[g.Key]=w;w.Fit(frames);
   }
   var use=windows.Values.Where(w=>w.mid!=0).OrderBy(w=>w.start).ToArray();
   if(use.Length==0)return;
   origin=use[0].start;
   if(use.Length>=3){
    drift=Median(from x in use from y in use where y.mid>x.mid select (y.peak-x.peak)/(y.mid-x.mid));
    offset=Median(use.Select(w=>w.peak-drift*(w.mid-origin)));
    var good=use.Where(w=>Math.Abs(w.peak-(offset+(w.mid-origin)*drift))<12).ToArray();
    if(good.Length<Math.Max(3,(use.Length+1)/2))return;
    double x0=good.Average(w=>w.mid),y0=good.Average(w=>w.peak);
    drift=good.Sum(w=>(w.mid-x0)*(w.peak-y0))/good.Sum(w=>(w.mid-x0)*(w.mid-x0));
    offset=y0+(origin-x0)*drift;
   }else{
    if(use.Length==2&&Math.Abs(use[0].peak-use[1].peak)>12)return;
    offset=Median(use.Select(w=>w.peak));
   }
   if(Math.Abs(drift*3600000)>250)return;
   foreach(var w in use)w.Validate(frames,origin,offset,drift);
   valid=use.Count(w=>w.accept)>use.Length/2;
  }
 }
 internal void Apply(CombatInput src,string path){
  Frames frames=null;
  bool broken=false;
  try{frames=Frames.Read(path);}catch{broken=true;}
  using(var summary=Csv.Open(path,"input_clock.csv","part,window_utc,status,training_bursts,validation_bursts,peak_ms,offset_at_window_ms,drift_ms_per_hour,raw_score,aligned_score,contrast,validation_residual_ms"))
  using(var detail=Csv.Open(path,"input_alignment.csv","part,line,raw_event_utc,input_event_utc,offset_ms,status")){
   foreach(var group in src.fights.GroupBy(f=>f.part)){
    var part=group.Key;
    var model=new Model();
    List<Burst> data;
    bool hard=systemJump||jumps.Contains(part);
    if(!hard&&!broken&&frames.t.Count>1&&events.TryGetValue(part,out data)){
     try{model.Fit(frames,data);}catch{model=new Model();hard=true;}
    }
    bool conflict=src.clockConflict.Contains(part)||hard;
    // A failed trend or an unsuccessful validation cannot clear a conflict.
    bool failedFit=model.windows.Values.Any(w=>w.mid!=0)&&!model.valid;
    if(model.valid)src.clockConflict.Remove(part);
    else if(conflict||failedFit)src.clockConflict.Add(part);
    bool unsafePart=src.clockConflict.Contains(part);
    string state=hard?"clock_jump":unsafePart?"clock_conflict":broken?"frame_error":model.valid?"aligned":"raw_unverified";
    if(model.windows.Count==0)summary.WriteLine(part+",,"+state+",0,0,,,,,,,");
    foreach(var w in model.windows.Values.OrderBy(w=>w.start)){
     string label=model.valid&&!w.accept?"unvalidated_window":state;
     summary.WriteLine(part+","+Iso(new DateTime(w.start*10000,DateTimeKind.Utc))+","+label+","+w.train+","+w.test+","+
      (w.mid==0?",,,,,,":w.peak.ToString(Csv.Inv)+","+Csv.Num(model.Correction(w.start))+","+Csv.Num(model.drift*3600000)+","+Csv.Num(w.baseline)+","+Csv.Num(w.score)+","+Csv.Num(w.contrast)+","+w.delta));
    }
    foreach(var f in group){
     if(model.CanUse(Ms(f.start)))f.start=f.start.AddTicks((long)Math.Round(model.Correction(Ms(f.start))*10000));
     if(model.CanUse(Ms(f.last)))f.last=f.last.AddTicks((long)Math.Round(model.Correction(Ms(f.last))*10000));
     foreach(var a in f.acts){
      var raw=a.utc;long x=Ms(raw);
      double shift=0;
      bool ok=model.CanUse(x);
      a.unsafeTime=unsafePart||(model.valid&&!ok);
      if(ok){
       shift=model.Correction(x);
       var candidate=raw.AddTicks((long)Math.Round(shift*10000));
       // A validated quarter hour can still contain a presentation outage.
       if(!frames.Covers(candidate)||(a.seen!=default(DateTime)&&candidate>a.seen.AddMilliseconds(100))){a.unsafeTime=true;shift=0;}
       else a.utc=candidate;
      }
      if(a.unsafeTime)blocked++;else if(ok)aligned++;else uncheckedCount++;
      detail.WriteLine(part+","+a.line+","+Iso(raw)+","+Iso(a.utc)+","+Csv.Num(shift)+","+(a.unsafeTime?"clock_conflict":state));
     }
    }
   }
  }
  events.Clear();
 }
}
