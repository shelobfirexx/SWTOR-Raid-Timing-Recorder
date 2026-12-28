using System;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Collections.Concurrent;
using System.Collections.Generic;

sealed class Setup {
 public bool zeal;
 public string player,queue,level,rating,disc,tag;
 public static string ParseRating(string value){
  string s=value.Trim();
  if(Regex.IsMatch(s,@"^[0-9]{1,2}[, .\u00a0][0-9]{3}$"))s=Regex.Replace(s,@"[, .\u00a0]","");
  int r;if(!Regex.IsMatch(s,@"^[0-9]{1,5}$")||!int.TryParse(s,out r)||r>50000)throw new ArgumentException("Enter the whole Alacrity rating shown under Details, e.g. 2157. Use 0 only if the sheet shows 0.");
  return r.ToString(Csv.Inv);
 }
 public string Record(string reason){
  var c=new Clock();
  return c.Mark(c.q)+","+c.utc.ToString("O",Csv.Inv)+","+reason+","+Csv.Cell(player)+","+Csv.Cell(tag)+","+Csv.Cell(disc)+","+level+","+rating+","+queue+","+(zeal?"1":"0");
 }
 public string Slug(){
  string a=Regex.Replace(tag+"-"+player,@"[^A-Za-z0-9_-]+","-").Trim('-','_');
  if(a.Length==0)a="player";return a.Substring(0,Math.Min(32,a.Length));
 }
}
static class Archive {
 public static readonly string Base=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SWTOR Raid Timing");
 public static string Runs {get{return Path.Combine(Base,"Sessions");}}
 public static string Zips {get{return Path.Combine(Base,"To share");}}
 public static string LatestPending(){
  if(!Directory.Exists(Runs))return null;
  return Directory.GetDirectories(Runs,"Raid-*").OrderByDescending(x=>x).FirstOrDefault(x=>File.Exists(Path.Combine(x,"setup.csv"))&&!File.Exists(Path.Combine(Zips,Path.GetFileName(x)+".zip")));
 }
 static bool Link(string path){return (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0;}
 public static string Save(string src,string folder){
  if(Link(src))throw new IOException("Cannot export linked folder.");
  Directory.CreateDirectory(folder);
  string file=Path.Combine(folder,Path.GetFileName(src)+".zip"),temp=file+"."+Guid.NewGuid().ToString("N")+".partial";
  using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
  using(var z=new ZipArchive(stream,ZipArchiveMode.Create)){
   var list=new List<string>();
   foreach(string name in new[]{"setup.csv","zeal_procs.csv","batches.csv","activations.csv","characters.csv","timeline.csv","SUMMARY.txt","presses.csv","coverage.csv","ability_matches.csv","press_evidence.csv","left_clicks.csv","ground_targets.csv","input_clock.csv","input_alignment.csv","shortcut_status.csv"}){
    var p=Path.Combine(src,name);if(File.Exists(p))list.Add(p);
   }
   foreach(string d in Directory.GetDirectories(src)){
    string n=Path.GetFileName(d);if(Link(d))continue;
    if(n=="combat"){
     foreach(var p in Directory.GetFiles(d,"*.txt"))
      if(Regex.IsMatch(Path.GetFileName(p),@"^\d+-combat_\d{4}-\d\d-\d\d_\d\d_\d\d_\d\d_\d+\.txt$",RegexOptions.IgnoreCase))list.Add(p);
    }else if(Regex.IsMatch(n,@"^game-[0-9]+$")){
     foreach(string k in new[]{"network.csv","clock.csv","frames.csv"}){
      string p=Path.Combine(d,k);if(File.Exists(p))list.Add(p);
     }
    }
   }
   foreach(string p in list){
    if(Link(p))continue;
    var entry=z.CreateEntry(p.Substring(src.Length+1).Replace('\\','/'),CompressionLevel.Fastest);
    using(var input=new FileStream(p,FileMode.Open,FileAccess.Read,FileShare.Read))
    using(var to=entry.Open())input.CopyTo(to);
   }
  }
  File.Move(temp,file);return file;
 }
}
sealed class Session {
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint id);
 public static bool Admin {get{return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);}}
 long stopTicks;
 public bool stop {
  get{return Interlocked.Read(ref stopTicks)!=0;}
  set{if(value)Interlocked.CompareExchange(ref stopTicks,DateTime.UtcNow.Ticks,0);}
 }
 public DateTime StopUtc {get{return new DateTime(Interlocked.Read(ref stopTicks),DateTimeKind.Utc);}}
 public const int GraceMs=5000;
 public volatile string net="Waiting for SWTOR",frames="Waiting for SWTOR",log="Waiting for log activity",savedRating="—",status="Starting",problem="",zip="",info="";
 public volatile bool done;public long started;
 public readonly string path;
 internal bool practice;
 internal string report="";
 internal bool TestExpired(long q){return practice&&q-started>=30L*Stopwatch.Frequency;}
 internal bool StopRequested(){return stop||TestExpired(Clock.Now);}

 readonly string logsDirectory,exportDirectory;
 readonly Func<Process> findGame;
 public readonly bool include,frame;
 public CombatInput inputs;
 public int updates=0;
 public volatile int applied,zealProcs;public volatile bool savedZeal;
 public Session(Setup plan,bool includeLogs,bool framesOn,string logFolder):this(plan,includeLogs,framesOn,Archive.Runs,Archive.Zips,logFolder,Game){}
 internal Session(Setup plan,bool includeLogs,bool framesOn,string sessions,string exports,string logsRoot,Func<Process> finder){
  logsDirectory=logsRoot;exportDirectory=exports;findGame=finder;
  path=Path.Combine(sessions,"Raid-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss",Csv.Inv)+"-"+plan.Slug()+"-"+Guid.NewGuid().ToString("N").Substring(0,6));
  include=includeLogs;frame=framesOn;Change(plan);started=Clock.Now;
 }
 readonly ConcurrentQueue<Tuple<string,string,string,bool>> settings=new ConcurrentQueue<Tuple<string,string,string,bool>>();
 public void Change(Setup p){settings.Enqueue(Tuple.Create(p.Record(updates++==0?"start":"setup_change"),p.rating,p.queue,p.zeal));}
 internal static Process Game(){
  var all=Process.GetProcessesByName("swtor");
  if(all.Length==0)return null;
  Process pick=all[0];foreach(Process p in all)try{if(p.MainWindowHandle!=IntPtr.Zero){pick=p;break;}}catch{}
  foreach(var p in all)if(p!=pick)p.Dispose();
  return pick;
 }
 internal static bool Focused(int pid){uint v;GetWindowThreadProcessId(GetForegroundWindow(),out v);return v==pid&&pid>0;}
 static void Finish(ref Capture capture,ref Process game,ref long f,ref int n){
  if(capture!=null){capture.Dispose();f+=capture.FrameCount;n+=capture.Samples;capture=null;}
  if(game!=null){game.Dispose();game=null;}
 }
 public void Run(){
  RaidLogs logs=null;Process game=null;Capture cap=null;int parts=0,polls=0,samples=0;
  long framesN=0,zero=Clock.Now,next=zero,prev=0;double longest=0;
  var first=new Clock();var prior=first;string warning="";long late=0;
  try{
   string output=practice?null:path;
   if(!practice)Directory.CreateDirectory(path);
   using(var setup=Csv.Open(output,"setup.csv","local_time,qpc,utc,reason,player,raid_tag,discipline,level,alacrity_rating,queue_ms,zeal_5pct"))
   using(var time=Csv.Open(output,"timeline.csv","local_time,qpc,utc,frequency_hz,segment,focused,poll_gap_ms,utc_minus_monotonic_ms,log_rows,activations")){
    try{
     if(include){logs=new RaidLogs(logsDirectory,output);if(inputs!=null){logs.buttons=inputs;inputs.Start();}}else log="Log capture disabled";
     do{
      if(TestExpired(Clock.Now))stop=true;
      bool finalPass=stop; Clock c=new Clock();double gap=prev==0?0:(c.q-prev)*1000.0/Stopwatch.Frequency;
      if(inputs!=null&&Math.Abs((c.utc-prior.At(c.q)).TotalMilliseconds)>100)inputs.alignment.systemJump=true;
      prior=c;longest=Math.Max(longest,gap);prev=c.q;
      Tuple<string,string,string,bool> entry;
      while(settings.TryDequeue(out entry)){
       setup.WriteLine(entry.Item1);setup.Flush();savedRating=entry.Item2;savedZeal=entry.Item4;applied++;if(inputs!=null)inputs.Change(applied,entry.Item3);
      }
      if(cap!=null && game.HasExited){if(inputs!=null)inputs.ProcessId(0);Finish(ref cap,ref game,ref framesN,ref samples);net=frames="Waiting for game to reopen";}
      if(cap==null&&!stop&&polls%5==0 && (game=findGame())!=null){
       string d=Path.Combine(path,"game-"+(++parts).ToString("D2"));
       cap=new Capture(game.Id,practice?null:d,frame);if(inputs!=null)inputs.ProcessId(game.Id);
      }
      if(cap!=null && !stop){
       cap.Tick();net=cap.netText;frames=cap.frameText;
       if(net.Contains("access_denied")||(!Admin&&net.Contains("estats_error")))net="Unavailable   /   needs administrator access";
      }
      if(logs!=null){
       if(stop){finalPass=true;logs.EndAt(StopUtc);}
       logs.Poll(c,polls%5==0||finalPass);zealProcs=logs.ZealApplies;
       log=logs.warning!=""?logs.warning:(logs.Recent?"":"Idle   /   ")+logs.message;
      }
      bool focused=game!=null&&Focused(game.Id);
      time.WriteLine(c.Mark(c.q)+","+c.utc.ToString("O",Csv.Inv)+","+Stopwatch.Frequency+","+(game==null?0:parts)+","+(focused?1:0)+","+Csv.Num(gap)+","+Csv.Num((c.utc-first.At(c.q)).TotalMilliseconds)+","+(logs==null?"":logs.Lines.ToString())+","+(logs==null?"":logs.Events.ToString()));
      if(polls%5==0){
       time.Flush();
       if(!practice&&new DriveInfo(Path.GetPathRoot(path)).AvailableFreeSpace<536870912L)throw new IOException("Low disk space. Keep the session folder and free space before export.");
      }
      polls++;status=game==null?"Waiting for SWTOR":"Recording";
      info=logs==null?"Telemetry only":(logs.owner==""?"Waiting for character":logs.owner)+"    /    "+(logs==null?0:logs.Events).ToString("N0")+" activations";
      if(finalPass)break; if(stop)continue;
      next+=Stopwatch.Frequency/5;
      int wait=(int)((next-Clock.Now)*1000/Stopwatch.Frequency);if(wait>0)Thread.Sleep(Math.Min(200,wait));else next=Clock.Now;
     }while(true);
     // Stop takes effect now. Drain the game log only, never extend telemetry
     // collection to cover the wait. Keep actual observation times in batches.
     var grace=Stopwatch.StartNew();if(inputs!=null)inputs.Join();
     Finish(ref cap,ref game,ref framesN,ref samples);
     if(!practice&&logs!=null && logs.Watching){
      logs.EndAt(StopUtc);
      long before=logs.Lines;
      status="Finishing combat log";
      do{
       int wait=GraceMs-(int)grace.ElapsedMilliseconds;
       if(wait>0)Thread.Sleep(Math.Min(200,wait));
       logs.Poll(new Clock(),false);zealProcs=logs.ZealApplies;
       log=logs.message;
      }while(grace.ElapsedMilliseconds<GraceMs);
      late=logs.Lines-before;
     }
    }finally{
     status="Finalising";if(inputs!=null)inputs.Join();
     Finish(ref cap,ref game,ref framesN,ref samples);if(logs!=null)logs.Dispose();
    }
   }
  }catch(Exception ex){problem="Recording interrupted. "+ex.Message;}
  try{
   long duration=Math.Max(0,(long)(((stop?StopUtc:DateTime.UtcNow)-first.utc).TotalSeconds));
   if(practice){
    status=problem==""?"Test complete":"Test interrupted";info="No session files or ZIP created.";
    report=Volunteer.Report(true,duration,include,frame,parts,samples,framesN,logs,inputs,problem);
    return;
   }
   string inputSummary="Combat keybinds  off";
   if(inputs!=null){
    try{
     status="Checking input timing";inputs.Export(path);
     int covered=inputs.fights.Count(f=>f.spans.Count>0);
     int actionPulls=inputs.fights.Count(f=>f.acts.Count>0);
     inputSummary="Selected combat keybinds  "+inputs.buttons.Length+"   |   Presses analysed (raw letter, modified Space and OEM key times excluded)  "+inputs.Saved+"   |   Inferred matches (by fold)  "+inputs.Inferred+"   |   Activations with matched presses  "+inputs.Matched;
     inputSummary+=Environment.NewLine+"Combat entries  "+inputs.fights.Count+"   |   With owner actions  "+actionPulls+"   |   With keybind coverage  "+covered;
     if(covered==0)warning+="No keybind coverage. Check combat log, focus and pause status. ";
     inputSummary+=Environment.NewLine+"Left-click timing  "+(inputs.clicksEnabled?"on, "+inputs.ClickSaved+" sampled button downs":"off")+
      Environment.NewLine+"Ground activations  "+inputs.GroundCount+"   |   Possible repeat key  "+inputs.GroundKey+"   |   Possible click  "+inputs.GroundLeft+
      Environment.NewLine+"See ground_targets.csv. A selection is not a submission. Confirmations are candidates only. Check clock alignment before timing them.";
     inputSummary+=Environment.NewLine+"Activation clocks  "+inputs.alignment.aligned+" frame-aligned, "+inputs.alignment.uncheckedCount+" unverified raw, "+inputs.alignment.blocked+" suppressed. See input_clock.csv and input_alignment.csv."+
      Environment.NewLine+"Keybind pauses  "+inputs.PauseCount+"   |   Owner actions observed while paused  "+inputs.PausedActions+"   |   Capture warnings  "+inputs.Warnings+". See shortcut_status.csv.";
     int emptyPulls=inputs.fights.Count(f=>f.acts.Count>=4&&f.spans.Count==0);
     if(inputs.Paused||inputs.PausedActions>0||inputs.Warnings>0||emptyPulls>0)warning+="Check keybind interruptions. "+emptyPulls+" active pulls without coverage. ";
     if(inputs.clockConflict.Count>0||inputs.alignment.blocked>0)warning+="Clock conflict. Affected log matches suppressed. ";
     if(inputs.alignment.uncheckedCount>0)warning+="Some input times use an unverified clock. ";
     if(inputs.failed)warning+="Keybind sampler interrupted. ";
     if(inputs.Saved==0)warning+="No combat presses. ";
     else if(inputs.Matched==0)warning+="No confident press matches. ";
    }catch(Exception){inputSummary="Keybind export incomplete. Disregard any partial input files.";warning+="Keybind export incomplete. ";}
   }
   if(include && (logs==null||logs.Events==0)) warning+="No activation events. ";
   if(!include)warning+="Telemetry only. ";
   if(samples==0)warning+="No fresh TCP samples. ";
   if(frame && framesN==0)warning+="No frames. ";
   if(logs!=null && (logs.Issues>0||logs.Skipped>0||logs.Fragments>0||logs.warning!=""))warning+="Check log continuity. ";
   if(problem!="")warning+="Interrupted. ";
   string summary=string.Join(Environment.NewLine,new[]{
    "SWTOR Raid Timing 1.6.5  |  local session",
    "Start UTC  "+first.utc.ToString("O",Csv.Inv),"End UTC  "+(stop?StopUtc:DateTime.UtcNow).ToString("O",Csv.Inv),
    "Late log rows recovered  "+late,"Incomplete final fragments  "+(logs==null?0:logs.Fragments),
    "Game segments  "+parts,"TCP polls with fresh RTT  "+samples,"Frame records  "+framesN,
    "Log capture  "+include,"Log rows  "+(logs==null?0:logs.Lines),"Player activations  "+(logs==null?0:logs.Events),
    "Skipped log lines or fragments  "+(logs==null?0:logs.Skipped),"Truncations  "+(logs==null?0:logs.Issues),
    "Setup entries  "+applied,inputSummary,
    "Last saved Zeal +5% checkbox  "+(applied==0?"unknown":savedZeal?"on":"off")+"  |  See setup.csv for changes.",
    logs==null?"Zeal +25% detection unavailable.":"Zeal +25% observed  "+logs.ZealApplies+" applications, "+logs.ZealRemoves+" removals. See zeal_procs.csv. Missing events do not rule out a boost.",
    "Longest recorder interval in ms  "+Csv.Num(longest),"Elevated  "+Admin,"Checks  "+(warning==""?"streams present":warning),
    "Alacrity ratings are entered by the player. See setup.csv for each timestamped change.",
    "RTT and jitter are TCP estimates. Event UTC is reconstructed from the SWTOR clock. QPC is local to this PC."});
   File.WriteAllText(Path.Combine(path,"SUMMARY.txt"),summary,new UTF8Encoding(false));
   try{report=Volunteer.Report(false,duration,include,frame,parts,samples,framesN,logs,inputs,warning);}
   catch{report="Report unavailable. Check SUMMARY.txt before sharing."; }
   status="Creating ZIP";zip=Archive.Save(path,exportDirectory);
   info=warning.Length==0?"Recording saved. Open the ZIP folder to share.":warning.Trim();
   status=warning.Length==0?"ZIP ready":"ZIP ready • check coverage";
  }catch(Exception ex){status=practice?"Test failed":"Export failed";problem=(practice?"No ZIP created. ":"Session files retained. ")+ex.Message;}
  finally{done=true;}
 }
}

