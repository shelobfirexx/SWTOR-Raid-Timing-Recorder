using System;
using System.Linq;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Globalization;

static class InputChecks {
 static int n;
 static void Test(bool ok,string msg){if(!ok)throw new Exception("Shortcut test failed: "+msg);n++;}
 static DateTime start=new DateTime(2026,12,23,14,0,0,DateTimeKind.Utc);
 static Clock Fake(DateTime t){return new Clock{q=(long)((t-start).TotalSeconds*Stopwatch.Frequency),utc=t};}
 static string Dir(string root,string name){var d=Path.Combine(root,name);Directory.CreateDirectory(d);return d;}
 static CombatInput Input(params Bind[] b){
  var m=new CombatInput(b,()=>false,()=>DateTime.MaxValue);
  m.ProcessId(123);m.Change(1,"500");return m;
 }
 static void CheckWheel(string root){
  string xml="<Keybindings Version='1'><KeybindingGroup>"+
   "<Keybinding Name='LeftQuickslot12'><Key>257</Key></Keybinding>"+
   "<Keybinding Name='LeftQuickslot7'><Key>121</Key></Keybinding>"+
   "<Keybinding Name='LeftQuickslot6'><Key>113</Key></Keybinding>"+
   "<Keybinding Name='BottomCenterQuickslot9'><Key>112</Key></Keybinding>"+
   "<Keybinding Name='ZoomOut'><Key>120</Key></Keybinding></KeybindingGroup></Keybindings>";
  var issues=new List<string>();var slots=new List<string>();Bind[] b;
  using(var stream=new MemoryStream(Encoding.UTF8.GetBytes(xml)))b=Bind.ParseDetailed(stream,issues,slots);
  Test(issues.Count==0&&b.Length==4&&slots.Count==3,"four quickbar codes accepted, zoom excluded");
  Test(slots[0].Contains("LeftQuickslot7")&&slots[0].Contains("Shift + Wheel Down"),"review slot before import");
  Test(b.Select(x=>x.Shortcut).SequenceEqual(new[]{"Wheel Up","Shift + Wheel Up","Shift + Wheel Down","Shift + Space"}),"all four labels");
  Test(b[0].ReverseWheel().code==120&&b[2].ReverseWheel().code==113&&b[3].ReverseWheel()==b[3],"reverse import only");
  Test(Bind.Preset(Bind.Groups.Length-1,0).Length==0&&Bind.Preset(Bind.Groups.Length-1,1).Single().code==257,"no plain Space");
  Test(Bind.Preset(Bind.Groups.Length-3,4).Single().code==116&&Bind.Preset(Bind.Groups.Length-2,2).Single().code==122,"individual wheel presets");
  Test(WheelReader.Vertical(0,0x400,-120)==-120&&WheelReader.Vertical(0,0x401,120)==120,"signed vertical input");
  Test(WheelReader.Vertical(0,0x800,120)==0&&WheelReader.Vertical(1,0x400,120)==0&&WheelReader.Vertical(0,1,120)==0,"no horizontal, keyboard or click packets");
  var m=Input(b);
  Action<int,int,short> poll=(ms,mask,d)=>m.Step(Fake(start.AddMilliseconds(ms)),id=>true,key=>{
    if(key==14||key==15)throw new Exception("Wheel code polled as VK");
    return (key==16&&(mask&1)!=0)||(key==32&&(mask&2)!=0)||(key==13&&(mask&4)!=0);
   },new[]{d});
  poll(0,0,120);Test(m.Count==0,"no wheel before combat");
  m.Observe("w","1",start,1,"enter","","");
  poll(4,0,120);poll(8,0,-120);Test(m.Count==0,"initial baseline and unapproved direction");
  poll(12,0,60);poll(16,0,60);Test(m.Count==1,"high resolution threshold");
  poll(20,1,-120);Test(m.Count==1,"ambiguous modifier boundary");
  poll(24,1,-120);poll(28,1,120);poll(32,3,0);
  Test(m.fights[0].taps.Select(t=>m.buttons[t.slot].code).SequenceEqual(new[]{112,121,113,257}),"direction and chord routing");
  poll(36,1,60);m.Pause(true);poll(40,1,120);m.Pause(false);poll(44,1,120);poll(48,1,60);
  Test(m.Count==4,"no paused or stale partial scroll");
  m.Step(Fake(start.AddMilliseconds(52)),id=>false,key=>false,new short[]{120});
  poll(56,1,120);poll(100,1,120);Test(m.Count==4,"focus and coverage gaps");
  poll(104,1,240);Test(m.Count==5,"one observation for a coalesced packet");
  poll(108,5,120);Test(m.Paused&&m.Count==5,"chat stops scroll");
  m.Observe("w","1",start.AddMilliseconds(110),2,"exit","","");
  var dir=Dir(root,"wheel-test");m.Export(dir);
  var lines=File.ReadAllLines(Path.Combine(dir,"presses.csv"));
  Test(lines.Length==5&&lines.All(x=>!x.Contains("Wheel")&&!x.Contains("Space")),"anonymous wheel timing and matched-only Space");
 }
 static void CheckExpandedKeys(string root){
  Test(Bind.LayoutLabel(49,"&")=="1 · &"&&Bind.LayoutLabel(50,"é")=="2 · é"&&Bind.LayoutLabel(53,"(")=="5 · (","French top row");
  Test(Bind.LayoutLabel(226,"<")=="< (OEM 226)"&&Bind.LayoutLabel(222,"")=="OEM 222","ISO and unnamed keys");
  Test(Bind.Allowed.Distinct().Count()==Bind.Allowed.Length&&Bind.Allowed.All(k=>Bind.Label(k).Length>0),"distinct named keys");
  int[] keys={186,187,188,189,190,192,219,220,221,222,223,226,33,34,35,36,37,38,39,40,45,46,106,107,108,109,110,111,124,135};
  Test(keys.All(k=>Enumerable.Range(0,8).All(m=>Bind.Valid(k*8+m))),"expanded keys with exact modifiers");
  Test(new[]{1,2,9,13,16,17,18,27,32,191,255,256}.All(k=>!Bind.Valid(k*8)),"reserved controls excluded");
  Test(Enumerable.Range(Bind.Groups.Length-8,8).SelectMany(g=>Bind.Preset(g,6)).All(b=>b.Mask==6),"new preset modifiers");
  var codes=new[]{226*8+1,226*8+1,188*8+4,37*8,107*8,0,13*8,191*8+1,1*8,32*8,4096};
  string xml="<Keybindings Version='1'><KeybindingGroup>"+string.Concat(codes.Select((c,i)=>"<Keybinding Name='LeftQuickslot"+(i+1)+"'><Key>"+c+"</Key></Keybinding>"))+"<Keybinding Name='Chat'><Key>8</Key></Keybinding></KeybindingGroup></Keybindings>";
  var issues=new List<string>();Bind[] result;
  using(var stream=new MemoryStream(Encoding.UTF8.GetBytes(xml)))result=Bind.ParseDetailed(stream,issues);
  Test(issues.Count==5&&result.Length==4,"five skipped, duplicate collapsed, empty and chat ignored");
  Test(issues[0].Contains("LeftQuickslot7")&&issues[0].Contains("Enter")&&issues[1].Contains("Shift +")&&issues[1].Contains("chat pause"),"slot and chat reasons");
  Test(issues[2].Contains("separate consent")&&issues[3].Contains("plain Space")&&issues[4].Contains("XML 4096")&&issues[4].Contains("Unknown key"),"explicit and unknown reasons");
  Test(result.Single(b=>b.Key==226).Mask==1&&result.Count(b=>b.MatchedOnly)==2,"OEM privacy and Shift retained");
  issues.Clear();
  using(var stream=new MemoryStream(Encoding.UTF8.GetBytes(xml.Replace("<Key>0</Key>","<Key>bad</Key>"))))Bind.ParseDetailed(stream,issues);
  Test(issues.Count==6&&issues[0].Contains("invalid numeric"),"malformed entry identified");
  var sim=Input(result);sim.Observe("p","1",start,1,"enter","","");
  sim.Step(Fake(start),id=>true,k=>false);
  sim.Step(Fake(start.AddMilliseconds(4)),id=>true,k=>k==226||k==16);
  sim.Step(Fake(start.AddMilliseconds(8)),id=>true,k=>k==37);
  Test(sim.Count==2,"ISO key and arrow simulated edges");
  sim.Step(Fake(start.AddMilliseconds(12)),id=>true,k=>k==191);
  Test(sim.Paused,"slash guard");
  sim.Observe("p","1",start.AddMilliseconds(20),2,"exit","","");
  string path=Dir(root,"expanded");sim.Export(path);
  Test(File.ReadAllLines(Path.Combine(path,"presses.csv")).Length==2,"raw ISO press omitted, arrow retained");
 }
 public static void TestAll(string root){
  CheckExpandedKeys(root);CheckWheel(root);
  string profile=Dir(root,"different profile");
  string folder=Quickbars.ExportDirectory(profile,null);
  Test(folder==Path.Combine(profile,@"SWTOR\swtor\settings\Keybindings"),"profile relative exports");
  Test(Quickbars.SingleXml(folder)==""&&!Directory.Exists(folder),"missing folder unchanged");
  Directory.CreateDirectory(folder);
  File.WriteAllText(Path.Combine(folder,"layout.txt"),"");
  Test(Quickbars.SingleXml(folder)=="","no xml");
  File.WriteAllText(Path.Combine(folder,"My layout.XML"),"");
  Test(Quickbars.SingleXml(folder)=="My layout.XML","single export suggested");
  File.WriteAllText(Path.Combine(folder,"second.xml"),"");
  Test(Quickbars.SingleXml(folder)=="","multiple exports require selection");
  var other=Dir(root,"custom export");
  Test(Quickbars.ExportDirectory(profile,other)==other,"custom folder");
  Test(Quickbars.ExportDirectory(profile,Path.Combine(other,"missing"))==folder,"custom missing fallback");
  var preset=Bind.Preset(0,0);
  Test(preset.Length==40&&preset.Select(x=>x.code).Distinct().Count()==40,"unique preset");
  Test(preset.All(x=>x.Key>=48&&x.Key<=57&&new[]{0,1,2,4}.Contains(x.Mask)&&x.ability==""),"unlabelled digits only");
  for(int g=1;g<Bind.FirstLetters;g++){
   var row=Bind.Preset(g,5);
   Test(row.Length==new[]{0,10,12,12,10,3}[g]&&row.All(x=>x.Mask==5&&x.ability==""),"group "+g);
  }
  var rows=Enumerable.Range(Bind.FirstLetters,Bind.LetterGroups.Length).Select(g=>Bind.Preset(g,5)).ToArray();
  Test(rows.All(row=>row.Length<=6&&row.All(x=>x.Letter&&x.Mask==5&&x.ability=="")),"scoped letter groups with exact modifier");
  Test(rows.SelectMany(row=>row).Select(x=>x.Key).OrderBy(k=>k).SequenceEqual(Enumerable.Range(65,26)),"each letter available once");
  var combatRow=Bind.Preset(Bind.FirstLetters,0);
  Test(string.Concat(combatRow.Select(x=>x.ToString()))=="QERF","letter preset without XML");
  int skip;string xml="<Keybindings Version='1'><KeybindingGroup><Keybinding Name='Quickslot1'><Key>392</Key><Key>0</Key></Keybinding><Keybinding Name='LeftQuickslot1'><Key>393</Key></Keybinding><Keybinding Name='Quickslot2'><Key>520</Key></Keybinding><Keybinding Name='Chat'><Key>400</Key></Keybinding><Keybinding Name='Quickslot2_StarFighter'><Key>416</Key></Keybinding></KeybindingGroup></Keybindings>";
  using(var f=new MemoryStream(Encoding.UTF8.GetBytes(xml))){
   var b=Bind.Parse(f,out skip);Test(skip==0&&b.Length==3&&b[2].Letter&&b[0].Key==49&&b[1].Mask==1,"only supported quickbar keys");
  }
  bool rejected=false;
  try{using(var f=new MemoryStream(Encoding.UTF8.GetBytes("<!DOCTYPE x><Keybindings Version='1'/>")))Bind.Parse(f,out skip);}
  catch(System.Xml.XmlException){rejected=true;}Test(rejected,"DTD rejected");
  Test(!Bind.Valid(32*8)&&!Bind.Valid(13*8)&&!Bind.Valid(1*8)&&Bind.Valid(6*8),"no arbitrary keys");
  string bar="<Keybindings Version='1'><KeybindingGroup>"+string.Concat(Enumerable.Range(1,12).Select(i=>"<Keybinding Name='Quickslot"+i+"'><Key>"+((64+i)*8)+"</Key></Keybinding>"))+"<Keybinding Name='Chat'><Key>720</Key></Keybinding></KeybindingGroup></Keybindings>";
  using(var stream=new MemoryStream(Encoding.UTF8.GetBytes(bar))){
   var imported=Bind.Parse(stream,out skip);
   Test(imported.Length==12&&imported.All(x=>x.Letter&&x.Key!=90),"12 letters, chat excluded");
   Test(Input(imported).buttons.Length==12,"all imported shortcuts accepted");
  }
  Test(!preset.Any(x=>x.Letter),"no preset letters");
  var m=Input(new Bind(392),new Bind(393),new Bind(6*8));
  Func<int,bool> ok=id=>id==123,forbidden=id=>{throw new Exception("Ineligible poll");};
  Test(!m.Step(Fake(start),ok,forbidden),"no input before combat");
  m.Observe("p","1",start,1,"enter","","");
  Test(!m.Step(Fake(start),id=>false,forbidden),"background");
  Func<int,int[],bool> step=(ms,keys)=>m.Step(Fake(start.AddMilliseconds(ms)),ok,k=>keys.Contains(k));
  step(4,new[]{49});step(8,new[]{49});step(12,new[]{49,16});
  Test(m.Count==0,"held across focus and modifier ignored");
  step(16,new int[0]);step(20,new[]{49,17});step(24,new[]{49});Test(m.Count==0,"wrong modifiers");
  step(28,new int[0]);step(32,new[]{49,16});step(36,new[]{49,16});
  Test(m.Count==1&&m.buttons[m.fights[0].taps.First().slot].Mask==1,"exact shifted edge only");
  step(40,new int[0]);step(44,new[]{49,6});Test(m.Count==3,"two approved buttons");
  step(48,new int[0]);step(52,new[]{13});Test(m.Paused,"chat guard");
  Test(!m.Step(Fake(start.AddMilliseconds(56)),ok,forbidden),"pause latched");m.Pause(false);
  step(60,new int[0]);step(100,new[]{49});Test(m.Count==3,"poll hole");
  step(104,new int[0]);step(108,new[]{49});Test(m.Count==4,"new edge after hole");
  Test(!m.Step(Fake(start.AddSeconds(9)),ok,forbidden),"stale combat gate");
  m.Observe("p","1",start.AddMilliseconds(50),3,"exit","","");
  Test(!m.Step(Fake(start.AddSeconds(10)),ok,forbidden),"exit");
  string d=Dir(root,"shortcut-confirmed");m.Export(d);
  var map=new ButtonMap("Raid-20261226-120000-Test-aabbcc",m.buttons);
  string firstId=File.ReadLines(Path.Combine(d,"presses.csv")).Skip(1).First().Split(',')[2];
  Test(m.Matched==0&&map.Count==3,"no recognised abilities required to show shortcut list");
  Test(map.Shortcut(int.Parse(firstId.Substring(1))-1)=="Shift + "+Bind.Label(49),"actual first exported button ID matches private list");
  Test(Enumerable.Range(0,map.Count).Any(i=>map.Shortcut(i)=="Mouse 5"),"mouse label available");
  // Even a protected local list accidentally placed in the session directory
  // must remain outside the allowlist for both normal and recovery exports.
  map.Save(d);
  Test(m.Saved==3,"late exit trims unconfirmed tail");
  File.WriteAllText(Path.Combine(d,"mybindings.xml"),xml);
  using(var a=ZipFile.OpenRead(Archive.Save(d,root))){
   Test(a.Entries.Count==8&&a.GetEntry("input_clock.csv")!=null&&a.GetEntry("input_alignment.csv")!=null&&a.GetEntry("shortcut_status.csv")!=null&&a.GetEntry("ground_targets.csv")!=null&&a.GetEntry("left_clicks.csv")==null&&a.GetEntry("mybindings.xml")==null,"only whitelisted artifacts");
   using(var r=new StreamReader(a.GetEntry("presses.csv").Open())){
    string text=r.ReadToEnd();Test(text.Contains("B0")&&!text.Contains("Shift")&&!text.Contains("Mouse")&&!text.Contains("key"),"no binding details");
   }
  }
  var sp=Input(new Bind(392));var lp=Dir(root,"view");var logs=Dir(root,"log-view");
  string p=Path.Combine(logs,"combat_2026-12-23_12_30_00_999999.txt");
  File.WriteAllText(p,"[13:59:00.012] [@Owner#123|(1,2,3)] [] [] [AreaEntered {836045448953664}: Area]\r\n");
  using(var read=new RaidLogs(logs,lp)){
   read.buttons=sp;
   string enter="[14:00:00.000] [@Owner#123|(1,2,3)] [] [] [Event {836045448945472}: EnterCombat {836045448945489}]\r\n";
   File.AppendAllText(p,enter.Replace("Owner#123","Other#456"));read.Poll(Fake(start),true);
   Test(sp.fights.Count==0,"other player cannot open gate");
   File.AppendAllText(p,enter+"[14:00:00.123] [@Owner#123|(1,2,3)] [=] [Action {4096}] [Event {836045448945472}: AbilityActivate {836045448945479}]\r\n");
   read.Poll(Fake(start),false);
   Test(sp.fights.Single().acts.Single().name=="Action","own activation parsed");
   File.AppendAllText(p,enter.Replace("14:00:00.000","14:00:01.000").Replace("EnterCombat","ExitCombat").Replace("945489","945490"));
   read.Poll(Fake(start),false);Test(!sp.Step(Fake(start.AddSeconds(2)),ok,forbidden),"exit event closes gate");
  }
  PullBoundaries(root);
  var stopped=new CombatInput(new[]{new Bind(392)},()=>true,()=>start);
  stopped.ProcessId(123);stopped.Observe("p","1",start,1,"enter","","");Test(!stopped.Step(Fake(start),ok,forbidden),"stop");
  foreach(bool letters in new[]{false,true})foreach(bool bulk in new[]{false,true})foreach(bool tied in new[]{false,true}){
   var binds=new[]{new Bind(392),new Bind(400),new Bind(408),new Bind(416)};
   var sim=Input(letters?combatRow.Concat(bulk?preset:new Bind[0]).ToArray():bulk?preset:binds);sim.Observe("p","1",start,1,"enter","","");
   for(int ms=0;ms<=120100;ms+=4){
    int i=ms/1500;int delay=ms%1500;
    sim.Step(Fake(start.AddMilliseconds(ms)),ok,k=>(k==(letters?combatRow[i%3].Key:49+i%3)||(tied&&k==(letters?combatRow[3].Key:52)&&i%3==0))&&delay>=1080&&delay<1120);
    if(delay==0&&ms>0)sim.Observe("p","1",start.AddMilliseconds(ms),i+1,"ability",(100+(i-1)%3).ToString(),"Skill "+((i-1)%3));
   }
   string where=Dir(root,(letters?"letters":"digits")+(bulk?"preset":"")+(tied?"tie":"clean"));sim.Export(where);
   Test(sim.Saved==(tied?107:80),"exact repeat counts");
   Test(sim.Inferred==(tied?4:6)&&sim.Matched==(tied?53:80),"cross-fit matches, ties abstain");
   var evidence=File.ReadAllLines(Path.Combine(where,"press_evidence.csv")).Skip(1).ToArray();
   if(letters){
    Test(File.ReadAllLines(Path.Combine(where,"presses.csv")).Length==1,"no raw letter times");
    Test(sim.fights.All(f=>f.taps.Count==0),"discard letter taps");
    Test(evidence.Count(x=>x.Contains(",press_observed,1,"))==sim.Matched,"summary only");
   }
   Test(evidence.Count(x=>x.EndsWith(",1,420,420"))==sim.Matched,"lead time");
   if(tied)Test(evidence.Count(x=>x.Contains("ambiguous_buttons"))==27,"27 confounded abstentions");
  }
  var unsafeTime=Input(new Bind(392,"Skill"));
  unsafeTime.Observe("p","1",start,1,"enter","","");
  unsafeTime.Heartbeat("p",start.AddSeconds(2),start);
  unsafeTime.Observe("p","1",start.AddSeconds(2),2,"ability","1","Skill");
  var bad=Dir(root,"clock-conflict");unsafeTime.Export(bad);
  Test(unsafeTime.Matched==0&&File.ReadAllLines(Path.Combine(bad,"press_evidence.csv")).Last().Contains("clock_conflict,clock_conflict"),"no match across clock conflict, even with label");
  var late=Input(new Bind(392,"Skill"));late.Observe("p","1",start,1,"enter","","");
  for(int ms=0;ms<=1212;ms+=4)late.Step(Fake(start.AddMilliseconds(ms)),ok,k=>k==49&&ms==1040);
  late.Observe("p","1",start.AddSeconds(1),2,"ability","1","Skill");
  late.Observe("p","1",start.AddSeconds(1.2),3,"exit","","");
  var after=Dir(root,"post");late.Export(after);
  Test(late.Saved==1&&late.Matched==0&&File.ReadAllLines(Path.Combine(after,"press_evidence.csv")).Last().Contains("no_match_observed"),"post-activation shortcut never credited");
  Console.WriteLine("Shortcut checks passed: "+n);
 }
 // Offline combat state regression. Only artificial shortcut states are supplied.
 static void PullBoundaries(string root){
  var dir=Dir(root,"boundaries");var log=Dir(root,"boundary-log");
  var file=Path.Combine(log,"combat_2026-12-23_13_58_00_919191.txt");
  var input=Input(new Bind(392));
  string who=" [@Owner#123|(1,2,3)] [] [] [";
  string enter="[14:00:00.000]"+who+"Event {836045448945472}: EnterCombat {836045448945489}]\r\n";
  string exit=enter.Replace("14:00:00.000","14:00:01.000").Replace("EnterCombat","ExitCombat").Replace("945489","945490");
  string area="[14:00:00.000]"+who+"AreaEntered {836045448953664}: Area {156}]\r\n";
  string spec="[14:00:00.000]"+who+"DisciplineChanged {836045448953665}: Sorcerer {16141067119934185414}/Corruption {2031339142381587}] (343)\r\n";
  string action="[14:00:00.123] [@Owner#123|(1,2,3)] [=] [Skill {7123}] [Event {836045448945472}: AbilityActivate {836045448945479}]\r\n";
  File.WriteAllText(file,area);
  DateTime epoch=DateTime.SpecifyKind(start,DateTimeKind.Local).ToUniversalTime();
  using(var parser=new RaidLogs(log,dir)){
   parser.buttons=input;
   Action<string> send=lines=>{
    File.AppendAllText(file,lines);
    parser.Poll(new Clock{q=Clock.Now,utc=epoch.AddMilliseconds(150)},false);
   };
   send(enter+spec+action);
   Test(input.fights.Single().acts.Count==1,"first discipline during pull establishes identity");
   Func<int,bool> yes=id=>true;
   Func<int,bool> never=k=>{throw new Exception("unexpected sampling");};
   for(int j=0;j<15;j++){
    var stamp=epoch.AddMilliseconds(160+j*4);
    var clock=new Clock{utc=stamp,q=Stopwatch.Frequency+(long)(j*.004*Stopwatch.Frequency)};
    Test(input.Step(clock,yes,k=>k==49&&j>=4&&j<10),"synthetic coverage across pull header");
   }
   send(exit+spec);
   Test(!input.Step(Fake(epoch.AddSeconds(1)),yes,never),"repeat does not reopen combat");
   send(enter);send(spec.Replace("00.000","00.014").Replace("(343)","(344)")+action);
   Test(input.fights.Last().acts.Count==1,"repeat across log batches, rating and timestamp changes");
   send(spec.Replace("Owner#123","Other#456").Replace("1587}","1591}")+action);
   Test(input.fights.Last().acts.Count==2,"another actor cannot invalidate owner");
   send(spec.Replace("1587}","1591}")+action);
   Test(input.fights.Last().acts.Count==2&&!input.Step(Fake(epoch),yes,never),"changed discipline closes combat");
   send(enter+area+action);
   Test(input.fights.Last().acts.Count==0&&!input.Step(Fake(epoch),yes,never),"area transition closes combat");
   send(enter+spec.Replace(" {2031339142381587}","")+action);
   Test(input.fights.Last().acts.Count==0&&!input.Step(Fake(epoch),yes,never),"malformed discipline fails closed");
   send(spec+enter+spec.Replace("85414}","85415}")+action);
   Test(input.fights.Last().acts.Count==0,"changed class closes combat");
   send(spec+enter+spec);
   input.Pause(true);send(spec);
   Test(!input.Step(Fake(epoch),yes,never)&&input.Paused,"repeat cannot override pause");
   input.Pause(false);send(exit);
   Test(!input.Step(Fake(epoch.AddSeconds(1)),yes,never),"exit remains closed");
  }
  input.Export(dir);
  Test(input.Saved==1&&File.ReadAllLines(Path.Combine(dir,"coverage.csv")).Length==2,"one synthetic press and one interval exported");
 }
 // Optional private replay. Real historical down/up and log timestamps, simulated
 // visibility every 200 ms plus a chosen logging delay, or use the original log-growth
 // snapshots when lag is negative. No keyboard or game access.
 public static void Replay(string root,string folder,int lag,bool label){
  var src=Directory.GetFiles(folder,"combat_*.txt").Single();
  var d=Dir(root,"replay-"+lag+"-"+label);var logs=Dir(d,"logs");var outdir=Dir(d,"report");
  var dst=Path.Combine(logs,Path.GetFileName(src));
  var rows=File.ReadAllLines(src);
  var date=DateTime.ParseExact(Path.GetFileName(src).Substring(7,10),"yyyy-MM-dd",Csv.Inv).Date;
  var inputs=File.ReadLines(Path.Combine(folder,"inputs.csv")).Skip(1).Select(x=>x.Split(',')).Where(c=>c[6]=="down"||c[6]=="up").Select(c=>new {time=DateTimeOffset.Parse(c[0],Csv.Inv).LocalDateTime,down=c[6]=="down",code=48+int.Parse(c[4],Csv.Inv),ability=c[3]}).ToArray();
  var log=rows.Select(x=>new{t=date+TimeSpan.ParseExact(x.Substring(1,12),@"hh\:mm\:ss\.fff",Csv.Inv),text=x}).ToArray();
  int j=1,k=0;var pressed=new HashSet<int>();
  File.WriteAllText(dst,rows[0]+"\r\n",new UTF8Encoding(false));
  var truth=inputs.GroupBy(x=>x.code).ToDictionary(g=>g.Key,g=>g.Select(x=>x.ability).Distinct().Single());
  var m=Input(truth.Select(kv=>new Bind(kv.Key*8,label?kv.Value:"")).ToArray());m.Change(1,"1000");
  var growth=lag>=0?null:File.ReadLines(Path.Combine(folder,"logs.csv")).Skip(1).Select(x=>x.Split(',')).Where(c=>c[2]==Path.GetFileName(src)).Select(c=>new{time=DateTimeOffset.Parse(c[0],Csv.Inv).LocalDateTime,end=int.Parse(c[3],Csv.Inv)}).ToArray();
  int nextBatch=1,offset=0;var bytes=File.ReadAllBytes(src);
  if(lag<0){
   offset=growth.First().end;File.WriteAllBytes(dst,bytes.Take(offset).ToArray());
   Test(growth.Last().end==bytes.Length,"historical file byte offsets");
  }
  var begin=inputs.First().time.AddSeconds(-1);int total=(int)(inputs.Last().time.AddSeconds(12+lag/1000)-begin).TotalMilliseconds;
  using(var read=new RaidLogs(logs,outdir)){
   read.buttons=m;
   for(int ms=0;ms<=total;ms+=4){
    var time=begin.AddMilliseconds(ms);var c=Fake(time.ToUniversalTime());
    if(lag<0){
     while(nextBatch<growth.Length&&growth[nextBatch].time<=time){
      int end=growth[nextBatch++].end;
      using(var s=new FileStream(dst,FileMode.Append,FileAccess.Write,FileShare.ReadWrite))s.Write(bytes,offset,end-offset);
      offset=end;read.Poll(new Clock{utc=c.utc},false);
     }
    }else if(ms%200==0){
     int a=j;while(j<log.Length&&log[j].t.AddMilliseconds(lag)<=time)j++;
     if(a<j){
      File.AppendAllLines(dst,rows.Skip(a).Take(j-a));
      // The tail reader checks real QPC inside Poll. Anchor its local clock at this replay tick.
      var observation=new Clock{utc=c.utc};read.Poll(observation,false);
     }
    }
    while(k<inputs.Length&&inputs[k].time<=time){var tap=inputs[k++];if(tap.down)pressed.Add(tap.code);else pressed.Remove(tap.code);}
    m.Step(c,id=>true,key=>pressed.Contains(key));
   }
  }
  m.Export(outdir);
  Test(m.fights.Count>0&&m.Saved>0,"private replay capture");
  var rowsOut=File.ReadAllLines(Path.Combine(outdir,"press_evidence.csv")).Skip(1).ToArray();
  foreach(string l in File.ReadAllLines(Path.Combine(outdir,"ability_matches.csv")).Skip(1)){
   var c=l.Split(',');if(c[6]=="")continue;
   int index=int.Parse(c[6].Substring(1),Csv.Inv)-1;
   bool correct=truth[m.buttons[index].Key]==c[4].Trim('"');
   Console.WriteLine(c[4]+" / "+c[5]+" matched via "+c[7]+"   correct="+correct);
   Test(correct,"known physical button");
  }
  Console.WriteLine((lag<0?"Historical log snapshots":"Delay "+lag+"ms")+", label "+label+" | fights "+m.fights.Count+" | saved "+m.Saved+" / "+inputs.Count(x=>x.down)+" | activations "+rowsOut.Length+" | matched "+m.Matched+" | partial "+rowsOut.Count(x=>x.Contains("partial_coverage"))+" | inferred "+m.Inferred);
 }
}
