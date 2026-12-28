using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Diagnostics;

static class Csv {
 public static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
 public static string Num(double x){return x.ToString("0.####",Inv);}
 public static StreamWriter Open(string folder,string name,string head){
  if(folder==null)return new StreamWriter(Stream.Null);
  var w=new StreamWriter(new FileStream(Path.Combine(folder,name),FileMode.CreateNew,FileAccess.Write,FileShare.Read),new UTF8Encoding(false));
  w.WriteLine(head);w.Flush();return w;
 }
 public static string Cell(string v){
  if(v==null)return "";
  v=v.Replace("\r"," ").Replace("\n"," ").Replace("\t"," ").Trim();
  if(v.Length>0 && "=+-@".IndexOf(v[0])>=0)v="'"+v;
  return "\""+v.Replace("\"","\"\"")+"\"";
 }
}
// Resolve known folders for the account running the recorder. Do not search other profiles.
static class LogLocation {
 public static string InDocuments(string docs){
  return String.IsNullOrWhiteSpace(docs)?"":Path.Combine(docs,"Star Wars - The Old Republic","CombatLogs");
 }
 public static string[] Files(string folder){
  return Directory.GetFiles(folder,"combat_*.txt").Where(x=>RaidLogs.IsName(x)).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).ToArray();
 }
 public static bool HasLog(string folder){
  try{return Directory.Exists(folder)&&Files(folder).Length>0;}
  catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
 }
 public static string Resolve(params string[] docs){
  var options=docs.Select(InDocuments).Where(x=>x!="").Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
  string preferred=options.FirstOrDefault(HasLog);
  return preferred??options.FirstOrDefault(Directory.Exists)??options.FirstOrDefault()??"";
 }
 public static string Auto(){
  var home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
  var cloud=Environment.GetEnvironmentVariable("OneDrive");
  return Resolve(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
    String.IsNullOrEmpty(home)?"":Path.Combine(home,"Documents"),
    String.IsNullOrEmpty(cloud)?"":Path.Combine(cloud,"Documents"));
 }
 public static string Validate(string chosen){
  if(!Directory.Exists(chosen))return "Choose the folder that contains the SWTOR combat logs.";
  try{
   if(Files(chosen).Length>0||String.Equals(new DirectoryInfo(chosen).Name,"CombatLogs",StringComparison.OrdinalIgnoreCase))return "";
  }catch(IOException){return "Cannot read that folder.";}catch(UnauthorizedAccessException){return "Windows denied access to this folder.";}
  return "Select CombatLogs itself or a folder containing SWTOR combat_*.txt files.";
 }
}
sealed class RaidLogs:IDisposable {
 public static bool IsName(string path){return filePattern.IsMatch(Path.GetFileName(path));}
 DateTime? cutoff;
 public void EndAt(DateTime stopUtc){cutoff=stopUtc.ToUniversalTime();}
 public bool Watching {get{return active.Count!=0;}}
 int? finalFragments;
 public int Fragments {get{return finalFragments??active.Values.Count(p=>p.tail.Length>0);}}

 readonly string root,session;readonly DateTime begin;
 static readonly Regex filePattern=new Regex(@"^combat_\d{4}-\d{2}-\d{2}_\d{2}_\d{2}_\d{2}_\d+\.txt$",RegexOptions.IgnoreCase);
 static readonly Regex rowPattern=new Regex(@"^\[\d\d:\d\d:\d\d\.\d\d\d\] \[");
 readonly Dictionary<string,Part> active=new Dictionary<string,Part>(StringComparer.OrdinalIgnoreCase);
 readonly HashSet<string> known=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
 StreamWriter batches,anchors,who,zeal;
 public int ZealApplies,ZealRemoves;
 const string PlayerBoost="4218388029112598";
 static Encoding strict=new UTF8Encoding(false,true);
 class Part {
  public string path,part,uid="",name="",actorPrefix="";
  // Scope identity to this file and its local owner. No cross-character carryover.
  public string discipline="";
  public bool awaitingDiscipline;
  public long pos,lines;
  public bool skip;
  public Stream dest;
  public MemoryStream tail=new MemoryStream();
 }
 int count; long last;
 public CombatInput buttons;
 public string owner="",message="Waiting for log activity",warning="";
 public long Lines,Events,Skipped,OwnerEvents;
 public int Issues;
 public bool Recent{get{return last!=0 && Clock.Now-last<Stopwatch.Frequency*20;}}
 public RaidLogs(string logs,string dir){
  root=logs;session=dir;begin=DateTime.Now;
  try{
   if(dir!=null)Directory.CreateDirectory(Path.Combine(dir,"combat"));
   batches=Csv.Open(dir,"batches.csv","seen_local,qpc,part,source_begin_byte,source_end_byte,first_saved_line,lines,last_log_time,skipped,read_ms");
   anchors=Csv.Open(dir,"activations.csv","event_utc,log_local,qpc_seen,part,line,actor_id,ability_id,self");
   who=Csv.Open(dir,"characters.csv","seen_local,qpc,part,actor_id,character,kind,detail");
   zeal=Csv.Open(dir,"zeal_procs.csv","event_utc,log_local,qpc_seen,part,line,actor_id,effect_id,event");
   Discover(true);
  }catch{Dispose();throw;}
 }
 static string Decode(byte[] data,int n){
  try{return strict.GetString(data,0,n);}catch(DecoderFallbackException){return Encoding.GetEncoding(1252).GetString(data,0,n);}
 }
 static FileStream Read(string p){return new FileStream(p,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);}
 void Identify(Part p,FileStream f){
  // Only use the original opening header to identify whose perspective this file represents.
  f.Position=0;byte[] b=new byte[1200];int n=f.Read(b,0,b.Length);
  var m=Regex.Match(Decode(b,n),@"^\uFEFF?\[\d\d:\d\d:\d\d\.\d\d\d\] \[@([^\r\n#|]{1,70})#(\d+)\|[^\r\n]*?\{83604544895366[45]\}");
  if(m.Success){
   p.uid=m.Groups[2].Value;p.name=m.Groups[1].Value;p.actorPrefix="[@"+p.name+"#"+p.uid+"|";
  }
 }
 void Discover(bool initial){
  if(!Directory.Exists(root)){warning="CombatLogs folder missing. Enable game logging.";return;}
  string[] list=LogLocation.Files(root);
  foreach(var path in list){
   if(known.Contains(path))continue;
   if(initial && path!=list.Last()){known.Add(path);continue;}
   if(!initial){
    DateTime t;string name=Path.GetFileName(path);
    if(!DateTime.TryParseExact(name.Substring(7,19),"yyyy-MM-dd_HH_mm_ss",Csv.Inv,DateTimeStyles.None,out t)||t<begin.AddSeconds(-3)) {known.Add(path);continue;}
   }
   try{
    if((File.GetAttributes(path)&FileAttributes.Directory)!=0)continue;
    using(var f=Read(path)){
     Part p=new Part{path=path,part=(++count).ToString("D3")+"-"+Path.GetFileName(path)};
     if(initial && f.Length>0){
      Identify(p,f);
      p.pos=f.Length; f.Position=p.pos-1;p.skip=f.ReadByte()!=10;
     }
     active.Add(path,p);known.Add(path);
     if(p.uid!="")owner=p.name;
    }
   }catch(IOException){if(initial)throw;warning="Log is busy. Retrying.";}
  }
 }
 static string Field(string s){int x=s.IndexOf('|');return x<0?s:s.Substring(0,x);}
 static string Id(string a){
  int i=a.IndexOf('#');if(i<1||a[0]!='@'||(a.IndexOf('|')>=0&&i>a.IndexOf('|')))return "";
  string id=Field(a).Substring(i+1);return id.Length>0&&id.All(char.IsDigit)?id:"";
 }
 static readonly string[] sep={"] ["};
 // The client repeats DisciplineChanged after EnterCombat, even on a new
 // batch or timestamp. Compare class and discipline IDs, ignoring localized
 // names and item rating. Unknown/malformed changes fail closed.
 static readonly Regex disciplineIds=new Regex(@"\{836045448953665\}:\s*[^{}\]]+\{([0-9]+)\}\s*/\s*[^{}\]]+\{([0-9]+)\}\s*\]");
 static string ContextEvent(Part p,string e){
  if(e.Contains("{836045448945489}")){p.awaitingDiscipline=true;return "enter";}
  if(e.Contains("{836045448945490}")){p.awaitingDiscipline=false;return "exit";}
  if(e.Contains("{836045448953664}")){p.awaitingDiscipline=false;p.discipline="";return "reset";}
  var match=disciplineIds.Match(e);
  string next=match.Success?match.Groups[1].Value+"/"+match.Groups[2].Value:"";
  // A session started in an existing instance may have no earlier spec.
  // A first declaration at pull start establishes it but never opens combat.
  bool repeat=next!=""&&(p.discipline==next||(p.discipline==""&&p.awaitingDiscipline));
  p.discipline=next;
  p.awaitingDiscipline=false;
  return repeat?null:"reset";
 }
 static DateTimeOffset EventTime(string line,DateTimeOffset observed){
  long ms=int.Parse(line.Substring(1,2))*3600000+int.Parse(line.Substring(4,2))*60000+int.Parse(line.Substring(7,2))*1000+int.Parse(line.Substring(10,3));
  var t=new DateTimeOffset(observed.Date,observed.Offset).AddMilliseconds(ms);
  if((observed-t).TotalHours>12)t=t.AddDays(1);else if((observed-t).TotalHours < -12)t=t.AddDays(-1);
  return t;
 }
 // Use the recipient, not the source. The companion has a separate effect ID.
 void IndexZeal(Part p,string line,long q,DateTimeOffset seen){
  string[] a=line.Split(sep,5,StringSplitOptions.None);
  if(a.Length!=5||p.uid=="")return;
  string target=Id(a[2]=="="?a[1]:a[2]);
  if(target!=p.uid)return;
  string effect=a[4].Split(']')[0].TrimEnd();
  if(!effect.EndsWith("{"+PlayerBoost+"}",StringComparison.Ordinal))return;
  bool apply=effect.Contains("{836045448945477}");
  if(!apply&&!effect.Contains("{836045448945478}"))return;
  string stamp=EventTime(line,seen).UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ",Csv.Inv);
  zeal.WriteLine(stamp+","+line.Substring(1,12)+","+q+","+p.part+","+p.lines+","+target+","+PlayerBoost+","+(apply?"apply":"remove"));
  zeal.Flush();
  if(apply)ZealApplies++;else ZealRemoves++;
 }
 void Parse(Part p,string line,Clock c,long q,DateTimeOffset seen){
  if(buttons!=null)buttons.alignment.Event(p.part,EventTime(line,seen).UtcDateTime,line.Contains("{836045448945479}"));
  if(line.Contains("{"+PlayerBoost+"}"))IndexZeal(p,line,q,seen);
  if(line.Length<20||line[16]!='@')return;
  if(buttons!=null&&p.uid!=""&&string.CompareOrdinal(line,15,p.actorPrefix,0,p.actorPrefix.Length)==0){
   buttons.Heartbeat(p.part,EventTime(line,seen).UtcDateTime,seen.UtcDateTime);
  }
  // Raw lines are saved before this indexer runs. Only inspect player activations and identity changes.
  if((buttons==null||(!line.Contains("{836045448945489}")&&!line.Contains("{836045448945490}")))&&!line.Contains("{836045448945479}")&&!line.Contains("{836045448953665}")&&!line.Contains("{836045448953664}"))return;
  string[] a=line.Split(sep,5,StringSplitOptions.None);
  if(a.Length!=5)return;
  string id=Id(a[1]);if(id=="")return;
  string e=a[4];bool self=id==p.uid;
  if(self && buttons!=null && (e.Contains("{836045448945489}")||e.Contains("{836045448945490}")||e.Contains("{836045448953665}")||e.Contains("{836045448953664}"))){
   string kind=ContextEvent(p,e);
   if(kind!=null)buttons.Observe(p.part,id,EventTime(line,seen).UtcDateTime,p.lines,kind,"","",seen.UtcDateTime);
  }
  if(self && (e.Contains("{836045448953665}") || e.Contains("{836045448953664}"))){
   who.WriteLine(c.Mark(q)+","+p.part+","+id+","+Csv.Cell(p.name)+",change,"+Csv.Cell(e.Split(']')[0]));return;
  }
  if(!e.Contains("{836045448945479}"))return;
  if(self)p.awaitingDiscipline=false;
  int l=a[3].LastIndexOf('{'),r=a[3].LastIndexOf('}');
  if(r<=l+1 || l<0)return;
  string skill=a[3].Substring(l+1,r-l-1);if(!skill.All(char.IsDigit))return;
  string stamp=EventTime(line,seen).UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ",Csv.Inv);
  if(self)OwnerEvents++;
  if(self&&buttons!=null)buttons.Observe(p.part,id,EventTime(line,seen).UtcDateTime,p.lines,"ability",skill,a[3].Substring(0,l).Trim(),seen.UtcDateTime);
  Events++;anchors.WriteLine(stamp+","+line.Substring(1,12)+","+q+","+p.part+","+p.lines+","+id+","+skill+","+(p.uid==""?"":self?"1":"0"));
 }
 void Consume(Part p,Clock c){
  long q=Clock.Now;FileStream f;
  try{f=Read(p.path);}catch(FileNotFoundException){active.Remove(p.path);if(p.dest!=null)p.dest.Dispose();return;}
  catch(IOException){warning="Log is busy. Retrying.";return;}
  using(f){
   long end=f.Length;
   if(end<p.pos){
    if(p.dest!=null)p.dest.Dispose();
    p=active[p.path]=new Part{path=p.path,part=(++count).ToString("D3")+"-"+Path.GetFileName(p.path)};
    Issues++;
   }
   if(end<=p.pos)return;
   long from=p.pos,originalLines=p.lines,discard=Skipped;
   if(p.uid=="")Identify(p,f);
   var seen=new DateTimeOffset(c.At(q)).ToLocalTime();
   f.Position=from;string lastTime="";
   byte[] buf=new byte[32768];
   while(p.pos<end){
    int n=f.Read(buf,0,(int)Math.Min(end-p.pos,buf.Length));if(n==0)break;
    for(int i=0;i<n;i++){
     if(!p.skip)p.tail.WriteByte(buf[i]);
     if(p.tail.Length>65536){p.skip=true;p.tail.SetLength(0);}
     if(buf[i]!=10)continue;
     if(!p.skip){
      byte[] b=p.tail.GetBuffer();int len=(int)p.tail.Length;
      string line=Decode(b,len).TrimStart('\uFEFF');
      if(rowPattern.IsMatch(line)){
       // Log writes can arrive seconds late. While finishing, keep only events
       // stamped at or before Stop. Do not create files for post-stop activity.
       if(cutoff.HasValue && EventTime(line,seen).UtcDateTime>cutoff.Value){
        p.tail.SetLength(0);continue;
       }
       if(p.dest==null){
        p.dest=session==null?Stream.Null:new FileStream(Path.Combine(session,"combat",p.part),FileMode.CreateNew,FileAccess.Write,FileShare.Read);
        owner=p.name;
        who.WriteLine(c.Mark(q)+","+p.part+","+p.uid+","+Csv.Cell(p.name)+",header,"+Csv.Cell("owner from opening event"));
       }
       p.dest.Write(b,0,len);Lines++;p.lines++;lastTime=line.Substring(1,12);
       Parse(p,line,c,q,seen);
      }else Skipped++;
     }else Skipped++;
     p.skip=false;p.tail.SetLength(0);
    }
    p.pos+=n;
   }
   if(p.dest!=null)p.dest.Flush();
   if(cutoff.HasValue && p.lines==originalLines && Skipped==discard)return;
   last=q;
   batches.WriteLine(c.Mark(q)+","+p.part+","+from+","+p.pos+","+(originalLines+1)+","+(p.lines-originalLines)+","+lastTime+","+(Skipped-discard)+","+Csv.Num((Clock.Now-q)*1000.0/Stopwatch.Frequency));
   message=String.Format(Csv.Inv,"{0:N0} rows    /    {1:N0} activations",Lines,Events);
  }
 }
 public void Poll(Clock c,bool discover){
  if(discover){warning="";Discover(false);}
  foreach(Part p in active.Values.ToArray())Consume(p,c);
  if(discover){anchors.Flush();batches.Flush();who.Flush();}
 }
 public void Dispose(){
  finalFragments=Fragments;
  foreach(Part p in active.Values){if(p.dest!=null)p.dest.Dispose();p.tail.Dispose();}
  foreach(var w in new[]{batches,anchors,who,zeal})if(w!=null)w.Dispose();
 }
}
