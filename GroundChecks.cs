using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Diagnostics;
using System.Windows.Forms;

static class GroundChecks {
 static int n;
 static void Check(bool ok,string label){if(!ok)throw new Exception("Ground test "+label);n++;}
 static DateTime t=new DateTime(2026,12,26,18,0,0,DateTimeKind.Utc);
 static Clock Time(int ms){return new Clock{utc=t.AddMilliseconds(ms),q=(long)ms*Stopwatch.Frequency/1000};}
 const string ability="808703687131136";
 static CombatInput New(bool click,bool letter=false){
  var c=new CombatInput(new[]{new Bind((letter?69:52)*8,"Revivification")},()=>false,()=>DateTime.MaxValue,click);
  c.Change(1,"500");c.ProcessId(1);c.Observe("test","234",t,1,"enter","","");return c;
 }
 static void Run(string root,string test,bool opt,bool letter,int[] keys,int[] clicks,string status,string kind=""){
  var c=New(opt,letter);
  var dir=Directory.CreateDirectory(Path.Combine(root,"test-"+test)).FullName;
  for(int ms=0;ms<=3400;ms+=5){
   if(test=="partial"&&ms==2100)continue;
   if(ms==2650&&test=="overlap")c.Observe("test","234",t.AddMilliseconds(2600),2,"ability",ability,"Revivification");
   if(ms==3200)c.Observe("test","234",t.AddMilliseconds(3000),3,"ability",ability,"Revivification",t.AddMilliseconds(3200));
   int when=ms;c.Step(Time(ms),id=>test!="partial"||when!=2105,k=>{
    if(k==1&&!opt)throw new Exception("clicks disabled but sampled");
    return k==1?clicks.Any(x=>when>=x&&when<x+35):k==(letter?69:52)&&keys.Any(x=>when>=x&&when<x+35);
   });
  }
  if(test=="conflict")c.clockConflict.Add("test");
  c.Observe("test","234",t.AddMilliseconds(3400),4,"exit","","");
  c.Export(dir);
  var records=File.ReadAllLines(Path.Combine(dir,"ground_targets.csv"));
  string[] a=records.Last().Split(',');
  Check(a.Length==Ground.Header.Split(',').Length,"shape");
  Check(a[17]==status&&a[16]==kind,test+" status "+a[17]+" "+a[16]);
  if(kind=="")Check(a[14]==""&&a[15]=="","no confirmation for "+test);
  if(kind!=""&&test!="post")Check(a[15]=="400","difference");
  if(letter&&kind=="")Check(a[13]=="","unmatched letter");
  if(letter)Check(File.ReadAllLines(Path.Combine(dir,"presses.csv")).Length==1,"no raw letters");
  Check(c.Matched==0&&File.ReadAllLines(Path.Combine(dir,"press_evidence.csv")).Last().Contains(",ground_target,"),"not plain match");
  Check(File.Exists(Path.Combine(dir,"left_clicks.csv"))==opt,"off");
  if(opt&&test!="partial")Check(c.ClickSaved==clicks.Length,"edges "+test);
  using(var z=ZipFile.OpenRead(Archive.Save(dir,Path.Combine(root,"z-ground")))){
   Check((z.GetEntry("left_clicks.csv")!=null)==opt&&z.GetEntry("ground_targets.csv")!=null,"archive");
  }
 }
 public static void Test(string root){
  Check(Ground.Is(ability)&&Ground.Is("4085454496333824")&&Ground.Is("869606323388416")&&Ground.Is("2296252725198848"),"four abilities");
  Check(Ground.Is("3991184259153922")&&!Ground.Is("3987765465186304"),"ranged vs self");
  Check(!Ground.Is("814282849648640")&&!Ground.Is("3387479361060864")&&!Ground.Is("814278554681344"),"AP");
  Check(!Bind.Allowed.Contains(1),"not a bind");
  var k=new[]{2400};var l=new[]{2800};var empty=new int[0];
  Run(root,"single",true,false,k,empty,"confirmation_unknown");
  Run(root,"ok",true,false,k,l,"candidate","left_click");
  Run(root,"letter",true,true,k,l,"candidate","left_click");
  Run(root,"key",true,false,new[]{2400,2800},empty,"candidate","repeat_key");
  Run(root,"off",false,false,k,l,"clicks_off");
  Run(root,"offKey",false,false,new[]{2400,2800},l,"candidate","repeat_key");
  Run(root,"earlier",true,false,k,new[]{2150},"confirmation_unknown");
  Run(root,"unclear",true,true,k,new[]{2600,2800},"ambiguous");
  Run(root,"both",true,false,new[]{2400,2800},new[]{2700},"ambiguous");
  Run(root,"post",true,false,k,new[]{3100},"candidate_clock_review","left_click");
  Run(root,"partial",true,false,k,l,"partial_coverage");
  Run(root,"conflict",true,false,k,l,"clock_conflict");
  Run(root,"unknown",true,false,empty,l,"selection_unknown");
  Run(root,"same",true,false,k,k,"order_uncertain");
  Run(root,"overlap",true,false,k,l,"overlapping_targets");
  var x=New(true);
  x.Step(Time(0),id=>true,b=>false);
  x.Step(Time(5),id=>false,b=>{throw new Exception("unfocused sample");});
  x.Step(Time(10),id=>true,b=>b==1);
  x.Step(Time(15),id=>true,b=>b==1);
  x.Pause(true);x.Step(Time(20),id=>true,b=>{throw new Exception("paused sample");});x.Pause(false);
  x.Step(Time(25),id=>true,b=>b==1);
  x.Step(Time(30),id=>true,b=>false);
  x.Step(Time(70),id=>true,b=>b==1);
  x.Step(Time(75),id=>true,b=>b==1);
  x.Step(Time(80),id=>true,b=>false);
  Check(x.ClickCount==0,"no down on focus resume or hole");
  x.Step(Time(85),id=>true,b=>b==1);
  x.Observe("test","234",t.AddMilliseconds(81),4,"exit","","");
  x.Export(Directory.CreateDirectory(Path.Combine(root,"lateClick")).FullName);
  Check(x.ClickCount==1&&x.ClickSaved==0,"late trim");
  var raw=Directory.CreateDirectory(Path.Combine(root,"ground-raw")).FullName;
  var output=Directory.CreateDirectory(Path.Combine(root,"ground-parsed")).FullName;
  string file=Path.Combine(raw,"combat_2026-12-26_18_00_00_123456.txt");
  string owner=" [@Test#123|(1,2,3)] ";
  File.WriteAllText(file,"[17:59:59.500]"+owner+"[] [] [AreaEntered {836045448953664}: Area]\r\n");
  var source=new CombatInput(new[]{new Bind(52*8,"Revivification")},()=>false,()=>DateTime.MaxValue,true);
  source.Change(1,"500");source.ProcessId(1);
  var epoch=DateTime.SpecifyKind(t,DateTimeKind.Local).ToUniversalTime();
  using(var logs=new RaidLogs(raw,output)){
   logs.buttons=source;
   File.AppendAllText(file,"[18:00:00.000]"+owner+"[] [] [Event {836045448945472}: EnterCombat {836045448945489}]\r\n");
   logs.Poll(new Clock{utc=epoch},true);
   for(int ms=5;ms<=3400;ms+=5){
    var tick=Time(ms);tick.utc=epoch.AddMilliseconds(ms);
    if(ms==3200){
     File.AppendAllText(file,"[18:00:03.000]"+owner+"[=] [Revivification {808703687131136}] [Event {836045448945472}: AbilityActivate {836045448945479}]\r\n");
     logs.Poll(new Clock{utc=tick.utc},false);
    }
    source.Step(tick,id=>true,vk=>(vk==52&&ms>=2400&&ms<2460)||(vk==1&&ms>=2800&&ms<2820));
   }
   File.AppendAllText(file,"[18:00:03.400]"+owner+"[] [] [Event {836045448945472}: ExitCombat {836045448945490}]\r\n");
   logs.Poll(new Clock{utc=epoch.AddMilliseconds(3400)},false);
  }
  source.Export(output);
  Check(source.ClickSaved==1&&source.GroundLeft==1&&source.Matched==0,"raw log pipeline");
  Check(File.ReadAllLines(Path.Combine(output,"ground_targets.csv")).Last().Contains(",400,left_click,candidate,"),"logged interval");
  Infer(root);
  Console.WriteLine("Ground checks passed "+n);
 }
 static void Infer(string root){
   var c=new CombatInput(new int[]{52,53,54}.Select(k=>new Bind(k*8)).ToArray(),()=>false,()=>DateTime.MaxValue,true);
   c.Change(1,"500");c.ProcessId(22);c.Observe("sim","123",t,1,"enter","","");
   string[] abilities={"808703687131136","814278554681344","814282849648640"};
   string[] names={"Revivification","Rail Shot","Rapid Shots"};
   for(int ms=0;ms<181000;ms+=5){
    int i=ms/3000,j=ms%3000;
    c.Step(Time(ms),id=>true,k=>(k==52+i%3&&j>=(i%3==0?2210:2590)&&j<(i%3==0?2250:2630))||(i%3==0&&k==(i%2==0?1:52)&&j>=2750&&j<2780));
    if(j==100&&i>0)c.Observe("sim","123",Time(ms-100).utc,i+1,"ability",abilities[(i-1)%3],names[(i-1)%3],Time(ms).utc);
   }
   c.Observe("sim","123",Time(181000).utc,62,"exit","","");c.Export(Directory.CreateDirectory(Path.Combine(root,"ground-inference")).FullName);

   Check(c.GroundCount==20&&c.GroundLeft==10&&c.GroundKey==10&&c.Matched==40,"wider ground learning without counting selection");
 }
 public static void UI(){
  using(var form=new Quickbars(new[]{new Bind(52*8)})){
   var box=form.Controls.OfType<CheckBox>().Single(b=>b.Name=="groundClicks");
   var agree=form.Controls.OfType<CheckBox>().Single(b=>b.Name!="groundClicks");
   Check(!box.Checked&&!agree.Checked,"no auto opt in");agree.Checked=true;box.Checked=true;
   Check(!agree.Checked,"consent refreshed");
   Check(form.Controls.OfType<ComboBox>().Any(b=>b.Items.Contains("Revivification")),"selector");
  }
 }
}
