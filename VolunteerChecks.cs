using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Windows.Forms;
static class VolunteerChecks {
 static int n;
 static void Verify(bool good,string name){if(!good)throw new Exception("Volunteer check failed: "+name);n++;}
 public static void Test(string root){
  var dir=Path.Combine(root,"private-test");
  Verify(Volunteer.Writable(dir)&&Directory.GetFiles(dir).Length==0,"writable folder leaves no probe");
  var file=Path.Combine(dir,"options.txt");
  Verify(!PlayerOptions.Read(file).updates&&!PlayerOptions.Read(file).remember,"default offline");
  File.WriteAllText(file,"1|0|2157|85|3|1");
  Verify(PlayerOptions.Read(file).mode==NoticeMode.Quiet&&PlayerOptions.Read(file).remember,"legacy defaults to quiet");
  foreach(NoticeMode mode in new[]{NoticeMode.Normal,NoticeMode.Silent}){
   new PlayerOptions{mode=mode}.Save(file);
   var v=PlayerOptions.Read(file);Verify(v.mode==mode&&!v.remember&&!v.updates,"independent notification choice");
  }
  File.WriteAllText(file,"1|1|||||3");
  Verify(PlayerOptions.Read(file).mode==NoticeMode.Quiet&&!PlayerOptions.Read(file).updates,"reject invalid mode");
  var opt=new PlayerOptions{remember=true,updates=true,rating="2,157",queue=3,level="85",zeal=true};
  opt.Save(file);var loaded=PlayerOptions.Read(file);
  Verify(loaded.rating=="2157"&&loaded.level=="85"&&loaded.queue==3&&loaded.zeal&&loaded.updates,"saved setup");
  opt.remember=false;opt.Save(file);loaded=PlayerOptions.Read(file);
  Verify(!loaded.remember&&!loaded.zeal&&loaded.rating==""&&loaded.updates&&!File.ReadAllText(file).Contains("2157"),"forget setup independently");
  opt.updates=false;opt.Save(file);Verify(!File.Exists(file),"forget settings");
  File.WriteAllText(file,"1|1|123|88|300|1");Verify(!PlayerOptions.Read(file).updates&&!PlayerOptions.Read(file).remember,"corrupt file");
  Verify(Volunteer.Release(new Uri(Volunteer.Latest.Replace("latest","tag/v1.7.0")))==new Version(1,7,0),"stable release redirect");
  Verify(Volunteer.Release(new Uri("https://example.org/releases/tag/v9.0.0"))==null&&Volunteer.Release(null)==null,"unexpected update URL");
  Verify(Volunteer.Release(new Uri(Volunteer.Latest.Replace("latest","tag/v1.7.0-rc1")))==null,"skip prerelease");
  var plan=new Setup{player="Example",level="85",rating="1500",queue="500",disc="",tag="",zeal=false};
  var keys=new[]{new Bind(392),new Bind(113)};
  var text=Volunteer.Consent(false,plan,true,true,keys,true,false);
  Verify(text.Contains("Example")&&text.Contains("2 approved")&&text.Contains("unrelated combat clicks")&&text.Contains("Standard mode"),"consent reflects choices");
  text=Volunteer.Consent(true,plan,false,false,keys,true,true);
  Verify(text.Contains("Keybinds: off")&&text.Contains("Left clicks: off")&&!text.Contains("Example")&&text.Contains("No recording folder"),"test consent");
  var logs=Path.Combine(dir,"logs");Directory.CreateDirectory(logs);
  var source=Path.Combine(logs,"combat_2026-12-23_13_58_00_919191.txt");
  File.WriteAllText(source,"[13:59:00.012] [@Owner#123|(1,2,3)] [] [] [AreaEntered {836045448953664}: Area]\r\n");
  using(var l=new RaidLogs(logs,null)){
   l.Poll(new Clock(),true);
   File.AppendAllText(source,"[14:00:00.001] [@Owner#123|(1,2,3)] [=] [Action {4096}] [Event {836045448945472}: AbilityActivate {836045448945479}] \r\n");
   l.Poll(new Clock(),true);
   Verify(l.Lines==1&&l.OwnerEvents==1,"practice reads only new local activations");
  }
  string sessions=Path.Combine(dir,"sessions"),exports=Path.Combine(dir,"exports");
  var s=new Session(plan,true,false,sessions,exports,logs,()=>null){practice=true};
  s.inputs=new CombatInput(keys,s.StopRequested,()=>s.StopUtc);
  Verify(!s.TestExpired(s.started+29L*Stopwatch.Frequency)&&s.TestExpired(s.started+30L*Stopwatch.Frequency),"30 second stop");
  s.started-=31L*Stopwatch.Frequency;s.Run();
  Verify(s.done&&s.stop&&s.problem==""&&s.zip==""&&s.report.Contains("No ZIP saved")&&s.report.Contains("Not seen"),"automatic test completion");
  Verify(!Directory.Exists(sessions)&&!Directory.Exists(exports),"test has no recovery or share folder");
  var c=s.inputs;c.Covered=3;c.Eligible=4;c.Matched=1;
  string quality=Volunteer.Report(false,600,true,false,1,12,0,null,c,"Check log");
  Verify(quality.Contains("75.0%")&&quality.Contains("matching presses   1")&&!quality.Contains("Shift + Wheel")&&quality.Contains("Check log"),"coverage and matching independent");
  Verify(Volunteer.Report(false,1,false,false,0,0,0,null,null,"").Contains("Keybinds   off"),"optional input disabled");
  var trial=new Session(plan,false,false,sessions,exports,logs,()=>null){practice=true};
  trial.stop=true;trial.Run();
  Verify(trial.done&&trial.problem==""&&trial.report.Contains("Keybinds   off")&&!Directory.Exists(sessions),"early test stop, telemetry only");
  using(var probe=new Capture(0,null,false))Verify(probe.FrameCount==0&&probe.Samples==0,"private telemetry sink");
  Verify(Volunteer.Release(new Uri("/shelobfirexx/SWTOR-Raid-Timing-Recorder/releases/tag/v1.6.5",UriKind.Relative))==new Version(1,6,5),"relative release redirect");
  var normal=new Session(plan,false,false,sessions,exports,logs,()=>null);
  normal.started-=31L*Stopwatch.Frequency;
  Verify(!normal.StopRequested(),"normal session not time limited");
  normal.stop=true;normal.Run();
  Verify(normal.done&&File.Exists(normal.zip)&&normal.report.Contains("Review before sharing"),"normal export with report");
  using(var r=new Recorder(true)){
   var buttons=r.Controls.OfType<Button>().Select(x=>x.Text).ToArray();
   Verify(new[]{"Check setup","30-second test","Preferences","Combat keybinds…"}.All(x=>buttons.Contains(x)),"volunteer controls");
  }
  Console.WriteLine("Volunteer workflow checks passed: "+n);
 }
}
