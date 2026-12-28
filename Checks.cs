using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Globalization;
using System.Collections.Generic;

class Checks {
 static int n;
 static void Check(bool ok,string label){if(!ok)throw new Exception("Check failed: "+label);n++;}
 static string NewDir(string parent,string name){var p=Path.Combine(parent,name);Directory.CreateDirectory(p);return p;}
 static string Event(int ms,string extra){
  return String.Format(Csv.Inv,"[23:59:59.{0:D3}] [@Player#123|(1,2,3)] [=] [Action {{4096}}] [Event {{836045448945472}}: AbilityActivate {{836045448945479}}] {1}\r\n",ms,extra);
 }
 static void Core(string root){
  foreach(var s in new[]{"2,157","2157","2 157","2.157"})Check(Setup.ParseRating(s)=="2157","whole rating "+s);
  foreach(var s in new[]{"","9.76","7.14%","2157.0","99999","-1","a","1,2"}){bool fail=false;try{Setup.ParseRating(s);}catch(ArgumentException){fail=true;}Check(fail,"invalid rating "+s);}
  var setup=new Setup{player="Player",tag="Raid / one",disc="Spec",level="85",rating="2157",queue="1000"};
  Check(setup.Record("start").EndsWith(",85,2157,1000,0"),"manual rating directly followed by queue");
  Check(Setup.ParseRating("0")=="0","rating zero");
  Check(setup.Record("start").Contains(",85,2157,"),"fields");
  Check(Csv.Cell("=cell").StartsWith("\"'"),"CSV label");
  var clock=new Clock();
  var f=new Frames();double ms;
  f.Parse("Application,ProcessID,SwapChainAddress,TimeInQPC,MsBetweenPresents",clock,123,out ms);
  string tail=",0x10,"+clock.q+",8.50";
  Check(f.Parse("swtor.exe,123"+tail,clock,123,out ms).EndsWith(",1,8.5000"),"frame");
  Check(f.Parse("game.exe,124"+tail,clock,123,out ms)==null,"foreign pid ignored");
  Check(f.Parse("swtor.exe,123,0x10,0,8.3",clock,123,out ms)==null,"bad QPC");
  var probe=new PathStats(9,new byte[20]);var v=new uint[40];v[32]=2;v[26]=34;v[31]=65;
  Check(probe.Format(v).StartsWith("baseline,"),"first");
  Check(probe.Format(v).StartsWith("no_update,"),"idle");
  v[32]++;v[31]+=36;v[26]=36;
  Check(probe.Format(v).Contains("ok,3,1,36,0,0,,36.000,0"),"RTT");
  v[32]+=2;v[31]+=74;v[26]=40;v[5]=1;
  Check(probe.Format(v).EndsWith(",4,37.000,1"),"jitter, sum, retransmission");
  v[32]=0;Check(probe.Format(v).StartsWith("baseline,")&&probe.stamp==0,"reset");
  using(var r=typeof(Capture).Assembly.GetManifestResourceStream("pm"))Check(r.Length==980320,"frame resource");
  using(Capture.Check("PresentMon.exe")){}
  string g=NewDir(root,"testlogs"),run=NewDir(root,"Raid-test");
  string path=Path.Combine(g,"combat_2026-12-20_03_30_01_004321.txt");
  File.WriteAllText(path,"[23:59:59.123] [@Player#123|(1,2,3)] [] [] [AreaEntered {836045448953664}: Area]\r\n"+Event(222,"BEFORE"),new UTF8Encoding(false));
  File.WriteAllText(Path.Combine(run,"setup.csv"),setup.Record("start"));
  File.WriteAllText(Path.Combine(run,"unrelated.txt"),"do not include");
  string a=Event(999,"ACTIVE"),b=Event(3,"NEXT").Replace("23:59:59","00:00:00");
  using(var r=new RaidLogs(g,run)){
   r.Poll(clock,true);Check(r.Lines==0,"baseline");
   File.AppendAllText(path,a.Substring(0,16));r.Poll(clock,false);Check(r.Lines==0,"partial");
   File.AppendAllText(path,a.Substring(16)+b);r.Poll(clock,false);r.Poll(clock,true);
   Check(r.Lines==2&&r.Events==2&&r.owner=="Player","tail and header");
   File.WriteAllText(Path.Combine(g,"combat_"+DateTime.Now.ToString("yyyy-MM-dd_HH_mm_ss",Csv.Inv)+"_444444.txt"),Event(101,"ROTATED"));
   r.Poll(clock,true);Check(r.Events==3,"new file");
   File.WriteAllText(path,Event(0,"TRUNCATED"));
   r.Poll(clock,true);Check(r.Events==4&&r.Issues==1,"truncation");
  }
  string[] anchors=File.ReadAllLines(Path.Combine(run,"activations.csv"));
  var t0=DateTimeOffset.Parse(anchors[1].Split(',')[0]);var t1=DateTimeOffset.Parse(anchors[2].Split(',')[0]);
  Check((t1-t0).TotalMilliseconds==4&&anchors[1].EndsWith(",123,4096,1"),"midnight + self");
  var zg=NewDir(root,"zeal-source");var zr=NewDir(root,"Raid-zeal");
  var zp=Path.Combine(zg,Path.GetFileName(path));
  string startZ="[23:59:59.123] [@Player#123|(1,2,3)] [] [] [AreaEntered {836045448953664}: Area]\r\n";
  string hitZ="[23:59:59.999] [@Player#123|(1,2,3)] [=] [Zeal {4218388029112320}] [ApplyEffect {836045448945477}: Alacrity Boost {4218388029112598}]\r\n";
  string endZ=hitZ.Replace("945477","945478").Replace("ApplyEffect","RemoveEffect").Replace("23:59:59.999","00:00:29.999");
  File.WriteAllText(zp,startZ+hitZ);
  using(var zlog=new RaidLogs(zg,zr)){
   File.AppendAllText(zp,hitZ.Replace("#123","#456")+hitZ.Replace("[=]","[@Other#456|x]")+hitZ.Replace("9112598","9112610")+hitZ.Replace("945477","945479")+hitZ.Substring(0,45));
   zlog.Poll(clock,true);Check(zlog.ZealApplies==0,"ignore pre-start, companion, others and non-apply rows");
   File.AppendAllText(zp,hitZ.Substring(45).Replace("Alacrity Boost","Bonus"));zlog.Poll(clock,false);
   Check(zlog.ZealApplies==1,"localised partial proc without keybind consent");
   File.AppendAllText(zp,endZ.Replace("[=]","[@Player#123|x]"));zlog.Poll(clock,true);
   Check(zlog.ZealRemoves==1,"explicit player target");
   zlog.EndAt(DateTime.UtcNow.AddDays(-2));File.AppendAllText(zp,hitZ);zlog.Poll(clock,false);
   Check(zlog.ZealApplies==1,"ignore boost beyond stop");
  }
  using(var zzp=ZipFile.OpenRead(Archive.Save(zr,root)))
  using(var srp=new StreamReader(zzp.GetEntry("zeal_procs.csv").Open())){
   srp.ReadLine();string app=srp.ReadLine(),rem=srp.ReadLine();
   Check(app.EndsWith(",5,123,4218388029112598,apply")&&rem.EndsWith(",6,123,4218388029112598,remove")&&srp.ReadLine()==null,"export owner events once");
   Check((DateTimeOffset.Parse(rem.Split(',')[0])-DateTimeOffset.Parse(app.Split(',')[0])).TotalSeconds==30,"boost midnight timestamps");
  }
  var d=NewDir(run,"game-01");
  File.WriteAllText(Path.Combine(d,"diagnostics.txt"),"do not include");File.WriteAllText(Path.Combine(d,"frames.csv"),"test data");
  var z=Archive.Save(run,root);
  using(var arc=ZipFile.OpenRead(z)){
   Check(!arc.Entries.Any(x=>x.FullName.Contains("unrelated")||x.FullName.Contains("diagnostics")),"whitelist");
   Check(arc.GetEntry("game-01/frames.csv")!=null,"signal streams");
   string lines;
   using(var rd=new StreamReader(arc.Entries.First(x=>x.FullName.StartsWith("combat/001-")).Open()))lines=rd.ReadToEnd();
   Check(lines==a+b,"no pre-session content, byte preservation");
  }
  var redirected=NewDir(root,"Clöud Docs");
  var localDocs=NewDir(root,"local Documents");
  string std=LogLocation.InDocuments(localDocs),cloud=LogLocation.InDocuments(redirected);
  string filename="combat_2026-12-22_01_02_03_444444.txt";
  Check(LogLocation.Resolve(redirected,localDocs)==cloud,"preferred path when missing");
  Directory.CreateDirectory(std);File.WriteAllText(Path.Combine(std,filename),"");
  Check(LogLocation.Resolve(redirected,localDocs)==std,"fallback to current local Documents");
  Directory.CreateDirectory(cloud);
  Check(LogLocation.Resolve(redirected,localDocs)==std,"active files beat empty folder");
  File.WriteAllText(Path.Combine(cloud,filename),"");
  Check(LogLocation.Resolve(redirected,localDocs)==cloud,"Windows redirected documents take priority");
  Check(LogLocation.Resolve("",localDocs)==std,"missing known folder");
  Check(LogLocation.Validate(g)==""&&LogLocation.Validate(localDocs)!="","valid custom and wrong parent");
  Check(LogLocation.Validate(NewDir(NewDir(root,"another"),"CombatLogs"))=="","allow empty CombatLogs");
  Check(LogLocation.Validate(Path.Combine(root,"Does not exist"))!="","reject missing directory");
  var custom=NewDir(root,"custom folder");
  var customPath=Path.Combine(custom,filename); File.WriteAllText(customPath,"");
  var late=NewDir(root,"late night");
  using(var slice=new RaidLogs(custom,late)){
   var origin=new DateTime(2026,12,23,0,0,0,2,DateTimeKind.Local);
   var fake=new Clock();fake.utc=origin.AddSeconds(2).ToUniversalTime();
   slice.EndAt(origin.ToUniversalTime());
   string text=Event(999,"FIRST")+Event(2,"INCLUSIVE").Replace("23:59:59","00:00:00");
   File.AppendAllText(customPath,text.Substring(0,30));slice.Poll(fake,false);
   Check(slice.Fragments==1&&slice.Lines==0,"partial line unresolved");
   File.AppendAllText(customPath,text.Substring(30)+Event(3,"EXCLUDE").Replace("23:59:59","00:00:00"));
   slice.Poll(fake,false);slice.Poll(fake,false);
   Check(slice.Fragments==0&&slice.Lines==2&&slice.Events==2,"midnight, last millisecond and duplicate poll");
   using(var rd=new StreamReader(new FileStream(Directory.GetFiles(Path.Combine(late,"combat")).Single(),FileMode.Open,FileAccess.Read,FileShare.ReadWrite)))Check(rd.ReadToEnd()==text,"keep only pre-stop content");
  }
  var input=NewDir(root,"synthetic");var output=NewDir(root,"To share");
  // Run the real export and framework tooltip setter without a game or visible tray icon.
  using(var icon=new System.Windows.Forms.NotifyIcon()){
   foreach(int mode in new[]{0,1,2,3}){
    var empty=new Session(setup,mode!=0,false,root,output,NewDir(root,"empty-log-"+mode),()=>null);
    if(mode>=2){
     empty.inputs=new CombatInput(new[]{new Bind(392)},()=>empty.stop,()=>empty.StopUtc);
     empty.inputs.Pause(mode==3);
    }
    empty.status=new string('x',100);
    icon.Text=Recorder.TrayText(empty);
    Check(icon.Text.Length<=63,"bounded tooltip "+mode);
    empty.stop=true;empty.Run();
    Check(empty.done&&empty.problem==""&&File.Exists(empty.zip),"empty session ZIP "+mode);
    icon.Text=Recorder.TrayText(empty);
    Check(icon.Text.Contains("ZIP ready")&&icon.Text.Contains("check coverage")&&!icon.Text.Contains("keybinds on")&&!icon.Text.Contains("keys paused"),"finished tooltip "+mode);
    using(var emptyArchive=ZipFile.OpenRead(empty.zip)){
     using(var r=new StreamReader(emptyArchive.GetEntry("SUMMARY.txt").Open())){
      string summary=r.ReadToEnd();
      Check(summary.Contains(mode==0?"Telemetry only":"No activation events")&&(mode<2||summary.Contains("No combat presses")),"empty coverage summary "+mode);
     }
     Check((emptyArchive.GetEntry("presses.csv")!=null)==(mode>=2),"keybind opt in "+mode);
    }
   }
  }
  var running=new Session(setup,true,false,root,output,input,()=>null);

  var noPress=new Session(setup,true,false,root,output,input,()=>null);
  noPress.inputs=new CombatInput(new[]{new Bind(392)},()=>noPress.stop,()=>noPress.StopUtc);
  var second=new System.Threading.Thread(noPress.Run){IsBackground=true};
  second.Start();
  Check(System.Threading.SpinWait.SpinUntil(()=>noPress.applied==1,5000),"no-press session ready");
  var worker=new System.Threading.Thread(running.Run){IsBackground=true};
  worker.Start();
  Check(System.Threading.SpinWait.SpinUntil(()=>running.applied==1,5000),"session ready");
  var startedPath=Path.Combine(input,"combat_"+DateTime.Now.ToString("yyyy-MM-dd_HH_mm_ss",Csv.Inv)+"_123456.txt");
  File.WriteAllText(startedPath,Event(111,"EXAMPLE").Replace("23:59:59.111",DateTime.Now.ToString("HH:mm:ss.fff",Csv.Inv)));
  Check(running.savedRating=="2157","initial manual rating");
  setup.zeal=true;setup.rating="2101";running.Change(setup);
  Check(System.Threading.SpinWait.SpinUntil(()=>running.applied==2,4000),"updated rating");
  Check(running.savedRating=="2101"&&running.savedZeal,"saved rating updates after flush");
  running.stop=true;noPress.stop=true;
  Check(System.Threading.SpinWait.SpinUntil(()=>running.status=="Finishing combat log",3000),"log-only grace period");
  var edge=running.StopUtc.ToLocalTime();
  System.Threading.Thread.Sleep(500);
  var delayed=Event(113,"LATE").Replace("23:59:59.113",edge.AddMilliseconds(-100).ToString("HH:mm:ss.fff",Csv.Inv));
  var exclude=Event(114,"POST").Replace("23:59:59.114",edge.AddMilliseconds(100).ToString("HH:mm:ss.fff",Csv.Inv));
  File.AppendAllText(startedPath,delayed+exclude);
  Check(worker.Join(7500)&&running.done&&running.problem=="","export finished "+running.problem);
  Check(second.Join(7500)&&noPress.done&&noPress.problem=="","activation-only export");
  using(var icon=new System.Windows.Forms.NotifyIcon())
  using(var emptyArchive=ZipFile.OpenRead(noPress.zip))
  using(var r=new StreamReader(emptyArchive.GetEntry("SUMMARY.txt").Open())){
   icon.Text=Recorder.TrayText(noPress);
   var summary=r.ReadToEnd();
   Check(icon.Text.Contains("ZIP ready")&&summary.Contains("No combat presses")&&!summary.Contains("No activation events"),"activations without presses");
   Check(summary.Contains("With keybind coverage  0")&&summary.Contains("No keybind coverage."),"no coverage labelled separately from no matching presses");
  }
  using(var zz=ZipFile.OpenRead(running.zip)){
   using(var rr=new StreamReader(zz.Entries.Single(x=>x.FullName.StartsWith("combat/")).Open())){
    string data=rr.ReadToEnd();
    Check(data.Contains("EXAMPLE")&&data.Contains("LATE")&&!data.Contains("POST"),"late arrival included, post-stop event excluded");
   }
   using(var rr=new StreamReader(zz.GetEntry("SUMMARY.txt").Open())){
    string data=rr.ReadToEnd();
    Check(data.Contains("Late log rows recovered  1")&&data.Contains("Player activations  2")&&data.Contains("End UTC  "+running.StopUtc.ToString("O",Csv.Inv)),"accurate session boundary and late count");
   }
  }
  var calls=new List<ProcessStartInfo>();
  string result=FolderViewer.Show(output,running.zip,calls.Add);
  Check(result=="" && calls.Count==1,"single request to reveal exported ZIP");
  Check(File.Exists(calls[0].FileName) && String.Equals(Path.GetDirectoryName(calls[0].FileName),Environment.GetFolderPath(Environment.SpecialFolder.Windows),StringComparison.OrdinalIgnoreCase),"Windows Explorer path exists");
  Check(!calls[0].UseShellExecute && calls[0].Arguments=="/select,\""+running.zip+"\"","select ZIP in a path with spaces");
  calls.Clear();
  Check(FolderViewer.Show(input,"",calls.Add)=="" && calls.Single().Arguments=="\""+input+"\"","log folder opens");
  calls.Clear();
  Check(FolderViewer.Show(output,Path.Combine(output,"unknown.zip"),calls.Add)=="" && calls.Single().Arguments=="\""+output+"\"","open folder after ZIP moved");
  calls.Clear();
  result=FolderViewer.Show(output,running.zip,x=>{calls.Add(x);if(calls.Count==1)throw new System.ComponentModel.Win32Exception(2);});
  Check(result=="" && calls.Count==2 && calls[1].UseShellExecute && calls[1].FileName==output,"missing Explorer falls back to opening folder through shell");
  result=FolderViewer.Show(output,running.zip,x=>{throw new System.ComponentModel.Win32Exception(2);});
  Check(result.Contains("saved successfully") && result.Contains(running.zip) && File.Exists(running.zip),"failed launch retains ZIP and displays its path");
  result=FolderViewer.Show(input,"",x=>{throw new UnauthorizedAccessException();});
  Check(result.Contains(input) && !result.Contains("saved successfully"),"log folder launch failure gives correct path");
  using(var arc=ZipFile.OpenRead(running.zip)){
   Check(arc.GetEntry("presses.csv")==null && arc.GetEntry("coverage.csv")==null&&arc.GetEntry("press_evidence.csv")==null&&arc.GetEntry("ability_matches.csv")==null,"keybinds off by default");
   Check(arc.GetEntry("timeline.csv")!=null && arc.GetEntry("SUMMARY.txt")!=null,"clock and summary");
   Check(arc.GetEntry("cadence.csv")==null && !File.Exists(Path.Combine(running.path,"cadence.csv")),"no live effect data");
   using(var summary=new StreamReader(arc.GetEntry("SUMMARY.txt").Open())){
    var text=summary.ReadToEnd();Check(!text.Contains("Periodic spans")&&!text.Contains("Estimated percentage"),"manual summary");
   }
   using(var f2=new StreamReader(arc.GetEntry("setup.csv").Open())){
    Check(f2.ReadLine()=="local_time,qpc,utc,reason,player,raid_tag,discipline,level,alacrity_rating,queue_ms,zeal_5pct","no inferred rating field");
    var content=f2.ReadToEnd();Check(content.Contains(",2157,1000,0")&&content.Contains(",2101,1000,1"),"both manual setups");
   }
   using(var f2=new StreamReader(arc.GetEntry("activations.csv").Open()))
    Check(f2.ReadToEnd().Contains(",123,4096,"),"last pending log included");
  }
  var without=new Session(setup,false,false,root,output,input,()=>null);
  setup.rating="0";without.Change(setup);without.stop=true;without.Run();
  Check(without.savedRating=="0","zero explicitly saved without a combat log");
  using(var arc=ZipFile.OpenRead(without.zip)){
   Check(arc.GetEntry("zeal_procs.csv")==null,"no proc stream when log disabled");
   Check(!arc.Entries.Any(x=>x.FullName.Contains("combat")||x.FullName.Contains("activation")||x.FullName.Contains("characters")),"telemetry-only opt out");
  }
  Console.WriteLine("Offline checks passed: "+n);
 }
 static void Replay(Stream input,string root,string name){
  string path=Path.Combine(NewDir(root,"log-"+name),"combat_2026-12-23_00_00_20_327257.txt");
  string dst=NewDir(root,"Raid-"+name);
  File.WriteAllBytes(path,new byte[0]);
  byte[] buf=new byte[230081];int size;long written=0;
  using(var recorder=new RaidLogs(Path.GetDirectoryName(path),dst))
  using(var writer=new FileStream(path,FileMode.Append,FileAccess.Write,FileShare.ReadWrite)){
   while((size=input.Read(buf,0,buf.Length))>0){
    writer.Write(buf,0,size);writer.Flush();written+=size;
    var clock=new Clock();
    string chunk=Encoding.ASCII.GetString(buf,0,size);
    var match=System.Text.RegularExpressions.Regex.Match(chunk,@"\[(\d\d:\d\d:\d\d\.\d\d\d)\] \[",System.Text.RegularExpressions.RegexOptions.RightToLeft);
    if(match.Success)clock.utc=DateTime.SpecifyKind(new DateTime(2026,12,23).Add(TimeSpan.Parse(match.Groups[1].Value,Csv.Inv)),DateTimeKind.Local).ToUniversalTime();
    recorder.Poll(clock,true);
   }
   Console.WriteLine(name+" "+written+" bytes, "+recorder.Lines+" rows, "+recorder.Events+" player activations, "+recorder.Skipped+" skipped.");
   Check(recorder.Events>100,"real log");
  }
  Archive.Save(dst,root);
 }
 // Reproduce an earlier export using only its source log, byte boundaries and stop time.
 // The final write is a controlled replay. Actual write times after Stop are unknown.
 static void DelayedReplay(string root,string source,string zip){
  using(var emptyArchive=ZipFile.OpenRead(zip)){
   string[] summary,batches;
   using(var sr=new StreamReader(emptyArchive.GetEntry("SUMMARY.txt").Open()))summary=sr.ReadToEnd().Split(new[]{"\r\n","\n"},StringSplitOptions.RemoveEmptyEntries);
   using(var sr=new StreamReader(emptyArchive.GetEntry("batches.csv").Open()))batches=sr.ReadToEnd().Split(new[]{"\r\n","\n"},StringSplitOptions.RemoveEmptyEntries).Skip(1).ToArray();
   DateTimeOffset stop=DateTimeOffset.Parse(summary.Single(x=>x.StartsWith("End UTC  ")).Substring(9),Csv.Inv);
   string dir=NewDir(root,"timed-source"),dest=NewDir(root,"timed-replay");
   string path=Path.Combine(dir,Path.GetFileName(source));byte[] bytes;
   using(var file=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
   using(var reader=new BinaryReader(file))bytes=reader.ReadBytes(int.Parse(batches.Last().Split(',')[4])+2048);
   int start=int.Parse(batches[0].Split(',')[3]),pos=start;
   using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.ReadWrite)){
    f.Write(bytes,0,start);f.Flush();
    using(var r=new RaidLogs(dir,dest)){
     foreach(string batch in batches){
      string[] cols=batch.Split(',');int end=int.Parse(cols[4]);
      f.Write(bytes,pos,end-pos);f.Flush();pos=end;
      var tick=new Clock();tick.utc=DateTimeOffset.Parse(cols[0],Csv.Inv).UtcDateTime;
      r.Poll(tick,false);
     }
     Console.WriteLine("Observed batches: "+r.Lines+" rows, "+r.Events+" player activations.");
     r.EndAt(stop.UtcDateTime);
     var late=new Clock();late.utc=stop.UtcDateTime.AddSeconds(2);
     f.Write(bytes,pos,bytes.Length-pos);f.Flush();r.Poll(late,false);r.Poll(late,false);
     Console.WriteLine("After simulated delayed write: "+r.Lines+" rows, "+r.Events+" player activations.");
     byte[] actual;using(var reader=new FileStream(Directory.GetFiles(Path.Combine(dest,"combat")).Single(),FileMode.Open,FileAccess.Read,FileShare.ReadWrite))using(var mem=new MemoryStream()){reader.CopyTo(mem);actual=mem.ToArray();}
     int cutoff=pos;var boundary=stop.ToLocalTime().ToString("HH:mm:ss.fff",Csv.Inv);
     while(cutoff+14<=bytes.Length&&String.CompareOrdinal(Encoding.ASCII.GetString(bytes,cutoff+1,12),boundary)<=0){
      int nl=Array.IndexOf(bytes,(byte)10,cutoff);if(nl<0)break;cutoff=nl+1;
     }
     Check(actual.SequenceEqual(new ArraySegment<byte>(bytes,start,cutoff-start)),"byte-exact through Stop");
     Console.WriteLine("Replayed slice matches source through Stop: "+actual.Length+" bytes. Later rows excluded.");
    }
   }
  }
 }
 static void MapChecks(string root){
  string name="Raid-20261226-120000-Example-123abc",folder=Path.Combine(root,"private");
  var all=new[]{new Bind(392,"Example skill"),new Bind(65*8+5),new Bind(96*8+2),new Bind(112*8),new Bind(5*8)}.Concat(Bind.Preset(0,0).Skip(1)).ToArray();
  var local=new ButtonMap(name,all);
  Check(local.Shortcut(0)==Bind.Label(49)&&local.Shortcut(1)=="Shift + Ctrl + A"&&local.Shortcut(2)=="Alt + Num 0","button labels with modifiers");
  Check(local.Shortcut(3)=="F1"&&local.Shortcut(4)=="Mouse 4","function and mouse labels");
  Check(!Directory.Exists(folder)&&ButtonMap.Saved(folder).Length==0,"memory-only by default");
  Check(Evidence.Slot(0)=="B01"&&Evidence.Slot(99)=="B100","ID padding");
  using(var form=new ButtonMapView(local,folder)){
   var h=form.Handle;foreach(System.Windows.Forms.Control x in form.Controls){h=x.Handle;}
   form.PerformLayout();
   var rows=form.Controls.OfType<System.Windows.Forms.ListView>().Single().Items;
   Check(rows.Count==all.Length&&rows[1].Text=="B02"&&rows[1].SubItems[1].Text=="Shift + Ctrl + A","all keybind rows, correct order");
   using(var bmp=new System.Drawing.Bitmap(form.Width,form.Height)){
    form.DrawToBitmap(bmp,new System.Drawing.Rectangle(0,0,form.Width,form.Height));
    bmp.Save(Path.Combine(root,"private-view.png"),System.Drawing.Imaging.ImageFormat.Png);
   }
   var filter=form.Controls.OfType<System.Windows.Forms.TextBox>().Single();
   filter.Text="b05";Check(rows.Count==1&&rows[0].SubItems[1].Text=="Mouse 4","search by ID preserves order");
   filter.Text="mouse";Check(rows.Count==1&&rows[0].Text=="B05","search by keybind preserves order");
   Check(!Directory.Exists(folder),"review and search do not write files");
  }
  local.Save(folder);
  Check(ButtonMap.Saved(folder).Single()==name,"explicit save");
  var saved=ButtonMap.Load(folder,name);
  Check(saved.Count==all.Length&&Enumerable.Range(0,all.Length).All(i=>local.Shortcut(i)==saved.Shortcut(i)),"saved list matches every row");
  using(var form=new ButtonMapView(null,folder)){
   Check(form.Controls.OfType<System.Windows.Forms.ListView>().Single().Items.Count==all.Length,"new view opens protected list");
  }
  string second="Raid-20261226-120101-Example-ee3344";
  var alternate=new ButtonMap(second,all.Reverse().ToArray());alternate.Save(folder);
  Check(ButtonMap.Load(folder,second).Shortcut(0)==local.Shortcut(all.Length-1),"separate sessions keep their own ID orders");
  bool invalid=false;
  try{ButtonMap.Location(folder,"../bad");}catch(InvalidDataException){invalid=true;}
  Check(invalid,"reject unsafe name");
  string renamed="Raid-20261226-120202-Example-ff7788";
  File.Copy(ButtonMap.Location(folder,second),ButtonMap.Location(folder,renamed));
  bool blocked=false;
  try{ButtonMap.Load(folder,renamed);}catch(System.Security.Cryptography.CryptographicException){blocked=true;}
  Check(blocked,"reject protected lists for another session");
  using(var form=new ButtonMapView(null,folder)){
   Check(form.Controls.OfType<System.Windows.Forms.ListView>().Single().Items.Count==0,"unreadable session must not show another list");
  }
 }
 [STAThread]public static void Main(string[] args){
  CultureInfo.CurrentCulture=new CultureInfo("de-DE");
  var root=NewDir(Directory.GetCurrentDirectory(),"checks-"+Guid.NewGuid().ToString("N").Substring(0,9));
  if(args.Length==2&&args[0]=="--pilot"){ReplayPulls.Run(args[1],root);return;}
  Console.WriteLine(root);Core(root);InputChecks.TestAll(root);GroundChecks.Test(root);HealthChecks.Test(root);
  if(args.Length==1){
   InputChecks.Replay(root,args[0],-1,false);
   InputChecks.Replay(root,args[0],-1,true);

  }
  System.Windows.Forms.Application.EnableVisualStyles();
  GroundChecks.UI();VolunteerChecks.Test(root);MapChecks(root);Console.WriteLine("Button ID checks passed. Total recorder checks including button IDs: "+n);
  using(var preview=new Quickbars(new[]{new Bind(392),new Bind(393),new Bind(392+2)})){
   var h=preview.Handle;foreach(System.Windows.Forms.Control x in preview.Controls){h=x.Handle;}preview.PerformLayout();
   using(var image=new System.Drawing.Bitmap(preview.Width,preview.Height)){
    preview.DrawToBitmap(image,new System.Drawing.Rectangle(0,0,preview.Width,preview.Height));
    image.Save(Path.Combine(root,"keybinds.png"),System.Drawing.Imaging.ImageFormat.Png);
   }
  }
  using(var panel=new Recorder(true)){
   var handle=panel.Handle;foreach(System.Windows.Forms.Control x in panel.Controls){handle=x.Handle;}panel.PerformLayout();using(var image=new System.Drawing.Bitmap(panel.Width,panel.Height)){
    panel.DrawToBitmap(image,new System.Drawing.Rectangle(0,0,panel.Width,panel.Height));
    image.Save(Path.Combine(root,"preview.png"),System.Drawing.Imaging.ImageFormat.Png);
   }
  }
  if(args.Length==2&&args[0]=="--mixed")InputChecks.Replay(root,args[1],-1,false);
  else if(args.Length==2)DelayedReplay(root,args[0],args[1]);
  if(args.Length==3){
   using(var local=File.OpenRead(args[0]))Replay(local,root,"local");
   using(var emptyArchive=ZipFile.OpenRead(args[1]))using(var other=emptyArchive.GetEntry("1336089.txt").Open())Replay(other,root,"remote");
   using(var raid=File.OpenRead(args[2]))Replay(raid,root,"raid");
  }
 }
}



