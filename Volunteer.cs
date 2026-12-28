using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Drawing;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;
using System.Text.RegularExpressions;
using System.Collections.Generic;

static class Volunteer {
 public const string Latest="https://github.com/shelobfirexx/SWTOR-Raid-Timing-Recorder/releases/latest";
 public static Version Release(Uri location){
  if(location==null)return null;
  Uri u;
  if(!Uri.TryCreate(new Uri(Latest),location,out u))return null;
  const string prefix="https://github.com/shelobfirexx/SWTOR-Raid-Timing-Recorder/releases/tag/v";
  if(!u.AbsoluteUri.StartsWith(prefix,StringComparison.Ordinal))return null;
  var tag=u.AbsoluteUri.Substring(prefix.Length);
  Version v;
  return Regex.IsMatch(tag,@"^[0-9]+\.[0-9]+\.[0-9]+$")&&Version.TryParse(tag,out v)?v:null;
 }
 public static Version Query(){
  // Legacy framework executables may otherwise negotiate only obsolete TLS protocols.
  ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
  var r=(HttpWebRequest)WebRequest.Create(Latest);
  r.Method="HEAD";r.AllowAutoRedirect=false;r.Timeout=6000;r.ReadWriteTimeout=6000;
  r.UserAgent="SWTOR-Raid-Timing";r.UseDefaultCredentials=false;
  using(var response=(HttpWebResponse)r.GetResponse()){
   Uri link;
   return Uri.TryCreate(response.Headers["Location"],UriKind.RelativeOrAbsolute,out link)?Release(link):null;
  }
 }
 public static string Mode(bool admin){
  return admin?"Administrator mode. Windows may still restrict some measurements.":
   "Standard mode. Log and keybind timing do not require elevation. Windows may limit TCP or frame data. Administrator access is optional.";
 }
 public static string Consent(bool test,Setup p,bool log,bool frames,Bind[] keys,bool left,bool admin){
  var s=new StringBuilder();
  if(test)s.AppendLine("Switch to SWTOR and start a new fight on a training dummy. Use approved abilities for 30 seconds. No recording folder or ZIP is created.").AppendLine();
  else s.AppendLine(p.player+"   /   Level "+p.level+"   /   Alacrity "+p.rating)
   .AppendLine("Queue "+(p.queue==""?"unknown":p.queue+" ms")+"   /   Zeal "+(p.zeal?"on":"off"))
   .AppendLine("Discipline: "+(p.disc==""?"unset":p.disc)+"   /   Raid: "+(p.tag==""?"unset":p.tag)).AppendLine();
  s.AppendLine("Timing, game focus and available TCP statistics")
   .AppendLine("Combat log: "+(log?"on, including other players’ names, IDs, positions and actions":"off"))
   .AppendLine("Frame times: "+(frames?"on, via PresentMon":"off"))
   .AppendLine("Keybinds: "+(!log||keys.Length==0?"off":keys.Length+" approved"))
   .AppendLine("Left clicks: "+(log&&keys.Length>0&&left?"on, including unrelated combat clicks":"off"));
  if(log&&keys.Length>0){
   s.AppendLine().AppendLine("Only selected controls in foreground SWTOR with recent combat events. Pause before typing. Close chat before resuming.");
   if(!test)s.AppendLine("The ZIP includes anonymous timing and pause reasons. Letters, OEM keys and modified Space share matched timing only. Other presses can include unrelated actions.");
  }
  return s.AppendLine().AppendLine(Mode(admin)).AppendLine().Append(test?"Start private test?":"Save locally? Nothing is sent to the organiser automatically.").ToString();
 }
 static string StreamStatus(bool enabled,long n){
  return !enabled?"off":n==0?"no samples":n.ToString("N0",Csv.Inv);
 }
 public static string Report(bool test,long seconds,bool log,bool frames,int games,int tcp,long count,RaidLogs logs,CombatInput c,string warning){
  var b=new StringBuilder();
  long events=logs==null?0:logs.OwnerEvents;
  b.AppendLine(test?"Private test   /   No ZIP saved":"Local recording   /   Review before sharing");
  if(!test)b.AppendLine(String.IsNullOrWhiteSpace(warning)?"Requested streams present. Check timing below.":"Check coverage before sharing. See warnings below.");
  b.AppendLine("Duration   "+TimeSpan.FromSeconds(seconds).ToString(@"hh\:mm\:ss")+"     •     SWTOR   "+(games>0?"detected":"not detected"));
  b.AppendLine("Combat rows   "+StreamStatus(log,logs==null?0:logs.Lines)+"     •     Your activations   "+(log?events.ToString():"off"));
  b.AppendLine("TCP samples   "+StreamStatus(true,tcp)+"     •     Frames   "+StreamStatus(frames,count));
  if(log&&events==0)b.AppendLine("No local activations identified. Check combat logging, folder and character.");
  if(tcp==0||(frames&&count==0))b.AppendLine("Missing telemetry? Check permissions and game activity. Other streams can still be useful.");
  if(c==null)b.AppendLine("\r\nKeybinds   off");
  else{
   b.AppendLine().AppendLine("Combat entries   "+c.fights.Count+"     •     Pauses   "+c.PauseCount+"     •     Warnings   "+c.Warnings);
   if(c.failed)b.AppendLine("Keybind capture failed. Restart before your next pull.");
   if(c.Paused)b.AppendLine("Keybind timing ended paused.");
   if(test){
    var detected=new HashSet<int>(c.fights.SelectMany(f=>f.taps).Select(t=>t.slot));
    b.AppendLine("Presses   "+c.Count+"     •     Detected   "+detected.Count+" of "+c.buttons.Length+" approved keybinds");
    if(c.clicksEnabled)b.AppendLine("Left clicks   "+c.ClickCount);
    if(c.Count==0)b.AppendLine("Start a fresh fight after the test begins. Check focus, pause and selected keys.");
    b.AppendLine().AppendLine("Private results   /   Detection only, no ability inference");
    foreach(int i in Enumerable.Range(0,c.buttons.Length).OrderBy(i=>c.buttons[i].code))
     b.AppendLine((detected.Contains(i)?"Seen     ":"Not seen     ")+c.buttons[i].Shortcut);
   }else{
    if(c.clicksEnabled)b.AppendLine("Saved left clicks   "+c.ClickSaved);
    b.AppendLine("Saved presses   "+c.Saved+"     •     Activations with matching presses   "+c.Matched);
    b.AppendLine("Full timing coverage   "+(c.Eligible==0?"unavailable":c.Covered+" / "+c.Eligible+" ("+(100.0*c.Covered/c.Eligible).ToString("0.0",Csv.Inv)+"%)"));
    b.AppendLine("Coverage counts ordinary activations with a complete lookback and no blocked clock. Ground targets are separate. This is not matching accuracy.");
    b.AppendLine("Clock   "+c.alignment.aligned+" aligned, "+c.alignment.uncheckedCount+" unverified, "+c.alignment.blocked+" blocked");
    b.AppendLine("Ground targets   "+c.GroundCount+"     •     Actions while paused   "+c.PausedActions);
   }
  }
  if(!String.IsNullOrWhiteSpace(warning))b.AppendLine().AppendLine("Review needed").AppendLine(warning.Trim());
  if(test)b.AppendLine().AppendLine("The test stops automatically. Return to setup and select Start recording before the raid.");
  else b.AppendLine().AppendLine("Open SUMMARY.txt in the ZIP. Share only the session ZIP privately if you choose to participate.");
  return b.ToString();
 }
 public static bool Writable(string dir){
  try{
   Directory.CreateDirectory(dir);
   using(var f=new FileStream(Path.Combine(dir,Guid.NewGuid().ToString("N")+".tmp"),FileMode.CreateNew,FileAccess.Write,FileShare.None,4096,FileOptions.DeleteOnClose)){f.WriteByte(1);}
   return new DriveInfo(Path.GetPathRoot(dir)).AvailableFreeSpace>=536870912;
  }catch{return false;}
 }
}

// Numeric setup only. Capture permissions, aliases, log paths and keybinds are never restored.
sealed class PlayerOptions {
 public bool remember,updates,zeal;
 public NoticeMode mode;
 public int queue;
 public string rating="",level="85";
 public static PlayerOptions Read(string path){
  try{
   if(!File.Exists(path)||new FileInfo(path).Length>256)return new PlayerOptions();
   string[] a=File.ReadAllText(path).Split('|');
   if((a.Length!=6&&a.Length!=7)||a.Any(x=>!Regex.IsMatch(x,@"\A[0-9]{0,5}\z"))||a[0]!="1"||a[1].Length>1)return new PlayerOptions();
   var p=new PlayerOptions{updates=a[1]=="1"};
   if(a.Length==7){
    if(a[6]!="0"&&a[6]!="1"&&a[6]!="2")return new PlayerOptions();
    p.mode=(NoticeMode)(a[6][0]-'0');
   }
   if(a[2]=="")return p;
   int q,l;
   if(!int.TryParse(a[3],out l)||l<1||l>100||!int.TryParse(a[4],out q)||q<0||q>5)return new PlayerOptions();
   p.rating=Setup.ParseRating(a[2]);p.level=l.ToString(Csv.Inv);p.queue=q;p.zeal=a[5]=="1";p.remember=true;return p;
  }catch{return new PlayerOptions();}
 }
 public void Save(string file){
  Directory.CreateDirectory(Path.GetDirectoryName(file));
  if(File.Exists(file)&&(File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked settings files are unsupported.");
  if(!updates&&!remember&&mode==NoticeMode.Quiet){if(File.Exists(file))File.Delete(file);return;}
  var data="1|"+(updates?"1":"0")+"|"+(remember?Setup.ParseRating(rating)+"|"+level+"|"+queue+"|"+(zeal?"1":"0"):"|||");
  data+="|"+(int)mode;
  string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{File.WriteAllText(tmp,data);if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);}
  finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
}

sealed partial class Recorder {
 Button setupCheck,practiceButton,preferences;
 bool autoCheck,remember;
 NoticeMode noticeMode;
 static string SettingsPath {get{return Path.Combine(Archive.Base,"preferences-v1.txt");}}
 void LoadOptions(){
  var p=PlayerOptions.Read(SettingsPath);
  autoCheck=p.updates;remember=p.remember;noticeMode=p.mode;
  if(!remember)return;
  rating.Text=p.rating;level.Text=p.level;queueIndex=p.queue;zeal.Checked=p.zeal;
  queue.Text=(queueIndex==0?"Unknown":((queueIndex-1)*.25).ToString("0.00",Csv.Inv))+"   ▾";
  help.Text="Saved setup loaded. Check level, rating, queue and Zeal before recording.";
 }
 void CheckRelease(){
  ThreadPool.QueueUserWorkItem(delegate{
   try{
    Version latest=Volunteer.Query();
    if(latest==null||latest<=typeof(Recorder).Assembly.GetName().Version)return;
    BeginInvoke(new Action(delegate{
     if(!autoCheck||run!=null||busy||!Visible||!Enabled||IsDisposed)return;
     if(MessageBox.Show(this,"Version "+latest+" is available. Open the GitHub release page?","Recorder update",MessageBoxButtons.YesNo)==DialogResult.Yes)
      try{Process.Start(new ProcessStartInfo(Volunteer.Latest){UseShellExecute=true});}catch{Msg(Volunteer.Latest);}
    }));
   }catch{ /* An optional offline check never blocks a recording. */ }
  });
 }
 Form Sheet(string caption,int height){
  var f=new Form{Text=caption,StartPosition=FormStartPosition.CenterParent,BackColor=bg,ForeColor=light,Font=Font,
   AutoScaleDimensions=new SizeF(96,96),AutoScaleMode=AutoScaleMode.Dpi,ClientSize=new Size(568,height),MinimizeBox=false,MaximizeBox=false,Padding=new Padding(17)};
  f.Shown+=(s,e)=>{var a=Screen.FromControl(this).WorkingArea;f.Height=Math.Min(f.Height,a.Height-10);f.Top=Math.Max(a.Top,Math.Min(f.Top,a.Bottom-f.Height));};
  return f;
 }
 Button SheetButton(string name,DialogResult result,bool primary){
  var b=new Button{Text=name,AutoSize=true,Padding=new Padding(12,5,12,5),FlatStyle=FlatStyle.Flat,
   BackColor=primary?mint:card,ForeColor=primary?bg:light,DialogResult=result};
  b.FlatAppearance.BorderSize=0;return b;
 }
 bool PanelText(string subject,string body,string accept,string dismiss,int height){
  using(var f=Sheet(subject,height)){
   var footer=new FlowLayoutPanel{Dock=DockStyle.Bottom,FlowDirection=FlowDirection.RightToLeft,AutoSize=true,Padding=new Padding(0,12,0,0)};
   if(accept!="")footer.Controls.Add(SheetButton(accept,DialogResult.OK,true));
   var back=SheetButton(dismiss,DialogResult.Cancel,accept=="");footer.Controls.Add(back);f.CancelButton=back;
   var txt=new TextBox{Multiline=true,ReadOnly=true,BorderStyle=BorderStyle.None,BackColor=bg,ForeColor=light,
    Font=new Font("Segoe UI",11),ScrollBars=ScrollBars.Vertical,Text=body,Dock=DockStyle.Fill};
   f.Controls.Add(txt);f.Controls.Add(footer);f.Shown+=(s,e)=>txt.Select(0,0);
   return f.ShowDialog(this)==DialogResult.OK;
  }
 }
 bool ConfirmRun(bool test,Setup p){
  return PanelText(test?"Review private test":"Review recording settings",Volunteer.Consent(test,p,raw.Checked,frame.Checked,selected,captureLeft,Session.Admin),
    test?"Start 30-second test":"Start recording","Back",536);
 }
 void ShowReport(string caption,string report,bool savedZip){
  if(PanelText(caption,report,savedZip?"Show ZIPs":"","Close",546)&&savedZip)OpenDir(ready);
 }
 void Options(){
  if(busy||run!=null)return;
  using(var f=Sheet("Preferences",480)){
   var saveSetup=new CheckBox{Dock=DockStyle.Top,Text="Remember current level, rating, queue and Zeal",Checked=remember,Height=42,ForeColor=mint};
   var updates=new CheckBox{Dock=DockStyle.Top,Text="Check GitHub for new releases at startup",Checked=autoCheck,Height=42,ForeColor=mint};
   var actions=new FlowLayoutPanel{Dock=DockStyle.Bottom,FlowDirection=FlowDirection.RightToLeft,AutoSize=true};
   actions.Controls.Add(SheetButton("Save",DialogResult.OK,true));actions.Controls.Add(SheetButton("Cancel",DialogResult.Cancel,false));
   f.Controls.Add(new Label{Dock=DockStyle.Fill,Text="Sends a version request to GitHub now if newly enabled, then once per launch. GitHub sees your IP address. No player data is sent. No automatic download or install.",ForeColor=muted});
   f.Controls.Add(updates);
   f.Controls.Add(new Label{Dock=DockStyle.Top,Height=63,Text="Save a snapshot on this PC. Untick and save to forget it. Your name, keybinds and consent are never saved here.",ForeColor=muted});
   f.Controls.Add(saveSetup);
   var modes=new ComboBox{Dock=DockStyle.Top,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Keybind notifications"};
   modes.Items.AddRange(new object[]{"Quiet","Normal","Silent"});modes.SelectedIndex=(int)noticeMode;
   f.Controls.Add(new Label{Dock=DockStyle.Top,Height=98,ForeColor=muted,Text="Quiet warns once for capture failures or stale logs. Normal also flags missing presses and gives one chat reminder after 15 seconds of combat. Silent keeps status in the app and tray only."});
   f.Controls.Add(modes);
   f.Controls.Add(new Label{Dock=DockStyle.Top,Height=26,Text="Keybind notifications",ForeColor=mint});
   f.Controls.Add(actions);
   if(f.ShowDialog(this)!=DialogResult.OK)return;
   try{
    var p=new PlayerOptions{mode=(NoticeMode)modes.SelectedIndex,remember=saveSetup.Checked,updates=updates.Checked,queue=queueIndex,zeal=zeal.Checked};
    if(p.remember){
     int n;if(!int.TryParse(level.Text,out n)||n<1||n>100)throw new ArgumentException("Enter your level before saving.");
     p.level=n.ToString(Csv.Inv);p.rating=Setup.ParseRating(rating.Text);
    }
    p.Save(SettingsPath);bool check=p.updates&&!autoCheck;autoCheck=p.updates;remember=p.remember;noticeMode=p.mode;
    if(check)CheckRelease();
   }catch(Exception error){Msg("Settings were not saved.\n"+error.Message);}
  }
 }
 void Readiness(){
  if(run!=null||busy)return;
  DisplayFolder();var b=new StringBuilder();bool readyNow=true;
  try{using(var game=Session.Game()){
   readyNow=game!=null;b.AppendLine(readyNow?"SWTOR   running":"SWTOR   start the game before testing.");
  }}catch{readyNow=false;b.AppendLine("SWTOR   unable to confirm game process.");}
  try{var p=Plan();b.AppendLine("Level "+p.level+"   /   Rating "+p.rating+"   /   Queue "+(p.queue==""?"unknown":p.queue+" ms"));}
  catch(Exception ex){b.AppendLine("Setup   "+ex.Message);readyNow=false;}
  if(!Volunteer.Writable(Archive.Runs)||!Volunteer.Writable(Archive.Zips)){b.AppendLine("Storage   check permissions and free disk space.");readyNow=false;}
  else b.AppendLine("Storage   both output folders writable. Allow several GB.");
  if(raw.Checked){
   try{
    var recent=LogLocation.Files(logFolder).Select(File.GetLastWriteTimeUtc).DefaultIfEmpty(DateTime.MinValue).Max();
    var age=(DateTime.UtcNow-recent).TotalSeconds;
    if(age>=0&&age<=60)b.AppendLine("Combat log   modified in the past minute.");
    else{b.AppendLine("Combat log   no recent writes. Use an ability and check the folder.");readyNow=false;}
   }catch{readyNow=false;b.AppendLine("Combat log   check the selected folder.");}
  }else b.AppendLine("Combat log   off by choice");
  b.AppendLine("Keybinds   "+(selected.Length==0?"off by choice":selected.Length+" selected"+(captureLeft?", with left clicks":"")));
  b.AppendLine("Frame timing   "+(frame.Checked?"enabled, test to verify":"off by choice"));
  b.AppendLine("TCP timing   test to verify").AppendLine().AppendLine(Volunteer.Mode(Session.Admin));
  b.AppendLine().Append("The private test checks actual samples. Start a new training dummy fight after the countdown begins. A test never starts raid recording.");
  if(PanelText(readyNow?"Setup checks passed • live signals unverified":"Check setup before the raid",b.ToString(),"30-second test","Back",480))StartRun(true);
 }
}


