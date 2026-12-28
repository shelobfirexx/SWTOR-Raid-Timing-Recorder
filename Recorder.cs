using System;
using System.Linq;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;

[assembly: AssemblyTitle("SWTOR Raid Timing")]
[assembly: AssemblyProduct("SWTOR Raid Timing")]
[assembly: AssemblyVersion("1.6.4.0")]
[assembly: AssemblyFileVersion("1.6.4.0")]

// A failure to open the folder is independent of the export result.
internal static class FolderViewer {
 public static void Launch(ProcessStartInfo request){
  using(var process=Process.Start(request)){}
 }
 public static string Show(string dir,string selected,Action<ProcessStartInfo> launch){
  bool saved=!String.IsNullOrEmpty(selected)&&File.Exists(selected);
  if(!Directory.Exists(dir))return "Folder unavailable\n\n"+dir;
  try{
   var windows=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
   if(!String.IsNullOrEmpty(windows)){
    var explorer=Path.Combine(windows,"explorer.exe");
    if(File.Exists(explorer)){
     string args=saved?"/select,\""+selected+"\"":"\""+dir+"\"";
     launch(new ProcessStartInfo(explorer,args){UseShellExecute=false,WorkingDirectory=windows});
     return "";
    }
   }
  }catch(Exception){ /* Some Windows policies only allow opening the directory through the shell. */ }
  try{
   launch(new ProcessStartInfo(dir){UseShellExecute=true,Verb="open"});
   return "";
  }catch(Exception){
   return saved?"Your ZIP was saved successfully. File Explorer could not open the folder.\n\n"+selected+
    "\n\nPress Win + R and enter\n%LOCALAPPDATA%\\SWTOR Raid Timing\\To share":
    "File Explorer could not open the folder. Press Win + R and enter\n\n"+dir;
  }
 }
}

// No input handling and no activation. Fullscreen games may suppress
// desktop windows, so keep the tray warning and audio cue independent.
sealed class ShortcutNotice:Form {
 readonly Label text=new Label();
 protected override bool ShowWithoutActivation{get{return true;}}
 protected override CreateParams CreateParams {
  get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x00000080|0x00080000|0x00000020;return p;}
 }
 public ShortcutNotice(){
  ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
  FormBorderStyle=FormBorderStyle.None;TopMost=true;Opacity=.95;
  BackColor=Color.FromArgb(255,205,121);Padding=new Padding(3);
  ClientSize=new Size(400,86);
  text.TextAlign=ContentAlignment.MiddleLeft;text.Padding=new Padding(10,2,10,2);
  text.Dock=DockStyle.Fill;text.BackColor=Color.FromArgb(20,32,51);text.ForeColor=BackColor;
  text.Font=new Font("Segoe UI",10,FontStyle.Bold);Controls.Add(text);
 }
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 public void Display(string subject,string advice){
  text.Text=subject+Environment.NewLine+advice;
  var bounds=Screen.FromHandle(GetForegroundWindow()).WorkingArea;
  Location=new Point(bounds.Right-Width-15,bounds.Top+15);
  Show();
 }
 internal bool IsPassive {get{return ShowWithoutActivation&&(CreateParams.ExStyle&0x08080020)==0x08080020;}}
}

sealed partial class Recorder : Form {
 Color bg=Color.FromArgb(14,24,38),card=Color.FromArgb(26,41,60),light=Color.FromArgb(232,240,250),muted=Color.FromArgb(176,195,211),mint=Color.FromArgb(96,227,199),amber=Color.FromArgb(255,202,123);
 Label title,elapsed,help,net,fps,log,saved,detail;
 TextBox nick,rating,disc,tag,level;
 Button queue;int queueIndex;
 CheckBox raw,frame,zeal;
 Button action,save,folder,recover,choose;
 string logFolder="";
 Button shortcuts,reviewButton,ids;
 ButtonMap lastMap;
 void ShowButtonIds(){
  if(run!=null||busy)return;
  try{
   using(var view=new ButtonMapView(lastMap,ButtonMap.PrivateRoot))view.ShowDialog(this);
  }catch(Exception e){Msg("Couldn't open the private button list.\n\n"+e.Message);}
 }
 Label shortcutStatus;
 ToolStripMenuItem pauseItem;
 Bind[] selected=new Bind[0];bool captureLeft;
 string[] review=new string[0];
 const int ResumeId=0x52A;
 [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr h,int id,uint modifiers,uint key);
 [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr h,int id);
 bool resumeRegistered,alertInGame;
 string lastAlert="";
 long nextAlert,hideNotice;
 ShortcutNotice notice;
 void ResumeKey(bool enable){
  if(enable==resumeRegistered)return;
  if(enable)resumeRegistered=RegisterHotKey(Handle,ResumeId,0x4003,(uint)Keys.F10);
  else{UnregisterHotKey(Handle,ResumeId);resumeRegistered=false;}
 }
 protected override void WndProc(ref Message m){
  if(m.Msg==0x0312&&m.WParam==new IntPtr(ResumeId)){
   if(resumeRegistered&&run!=null&&!run.stop&&!run.done&&run.inputs!=null&&run.inputs.Paused&&run.inputs.InGame){
    run.inputs.Pause(false);RefreshSession();
   }
   return;
  }
  base.WndProc(ref m);
 }
 void RefreshAlert(Session session){
  var c=session.inputs;
  long now=Clock.Now;
  string alert=c==null||session.stop||session.done?"":c.Health(DateTime.UtcNow,now);
  bool paused=alert=="paused";
  bool inGame=alert!=""&&c.InGame;
  if(inGame&&!alertInGame)nextAlert=now;
  alertInGame=inGame;
  ResumeKey(paused&&inGame);
  if(notice!=null&&notice.Visible&&(!inGame||alert!=lastAlert||now>=hideNotice))notice.Hide();
  if(alert!=""){
   string subject=paused?"Keybinds paused":alert=="sampler_failed"||alert=="sampler_stalled"?"Keybind capture stopped":"Check keybind capture";
   string advice=CombatInput.Advice(alert,resumeRegistered);
   title.Text=subject;title.ForeColor=amber;help.Text=advice;help.ForeColor=amber;
   shortcutStatus.ForeColor=amber;
   Text=subject+"   /   SWTOR Raid Timing";
   tray.Text=subject+"   /   Raid Timing";
   if(CombatInput.Notify(alert,lastAlert,now,nextAlert)){
    nextAlert=now+45*Stopwatch.Frequency;
    try{tray.ShowBalloonTip(10000,subject,advice,ToolTipIcon.Warning);}catch{}
    try{System.Media.SystemSounds.Exclamation.Play();}catch{}
    if(inGame)try{
     if(notice==null||notice.IsDisposed)notice=new ShortcutNotice();
     notice.Display(subject,advice);hideNotice=now+7*Stopwatch.Frequency;
    }catch{}
   }
  }else if(lastAlert!=""){title.ForeColor=light;Text="SWTOR Raid Timing   /   1.6.4";}
  if(lastAlert!=alert)tray.Icon=alert==""?Icon:SystemIcons.Warning;
  lastAlert=alert;
 }
 void Review(){
  if(review.Length==0)return;
  using(var view=new Form{Text="Private binding review",StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(670,500),BackColor=bg,ForeColor=light,Font=Font}){
   view.Controls.Add(new TextBox{Multiline=true,ReadOnly=true,WordWrap=false,ScrollBars=ScrollBars.Both,Dock=DockStyle.Fill,BackColor=card,ForeColor=light,Lines=review});
   view.Controls.Add(new Label{Text="Only you can see the keybinds here. The ZIP uses button IDs. Check both halves and tell the organiser which ability matches to ignore. No corrections are sent automatically.",Padding=new Padding(12,8,12,6),ForeColor=mint,Dock=DockStyle.Top,Height=72});
   view.ShowDialog(this);
  }
 }
 void Configure(){
  if(run!=null){TogglePause();return;}
  using(var dlg=new Quickbars(selected,captureLeft)){
   if(dlg.ShowDialog(this)!=DialogResult.OK)return;
   selected=dlg.Result;captureLeft=dlg.CaptureLeft;
   ShowChoice();
  }
 }
 void ShowChoice(){
  shortcuts.Text="Combat keybinds…";shortcuts.Enabled=raw.Checked;
  shortcutStatus.Text=selected.Length==0?"Off   /   Optional, requires combat log":selected.Length+(captureLeft?" + left clicks":" approved")+"   /   Pause before typing";
  shortcutStatus.ForeColor=selected.Length==0?muted:mint;
 }
 void TogglePause(){
  if(run==null||run.inputs==null||run.stop||run.done)return;
  run.inputs.Pause(!run.inputs.Paused);RefreshSession();
 }
 void UpdateInputs(Session s){
  var c=s.inputs;
  pauseItem.Enabled=c!=null&&!s.stop&&!s.done;
  if(c==null){shortcuts.Enabled=false;return;}
  shortcuts.Enabled=pauseItem.Enabled&&!c.failed;
  bool paused=c.Paused;
  shortcuts.Text=pauseItem.Text=paused?"Resume keybinds":"Pause keybinds";
  shortcutStatus.Text=c.status+"   /   "+c.Count+" seen";
  if(c.status.StartsWith("Sampling"))shortcutStatus.Text=c.status;
  shortcutStatus.ForeColor=paused||c.failed?amber:mint;
  if(c.failed){pauseItem.Enabled=false;shortcutStatus.Text="Keybind sampler stopped";}
 }

 bool manualFolder;
 readonly ToolTip tips=new ToolTip();
 NotifyIcon tray;
 Session run;
 bool closing,busy;
 string ready="";
 System.Windows.Forms.Timer clock=new System.Windows.Forms.Timer();
 T Put<T>(T c,int x,int y,int w,int h)where T:Control{
  c.Bounds=new Rectangle(x,y,w,h);Controls.Add(c);return c;
 }
 Label L(string s,int x,int y,int w,int h,float size,Color color,bool bold=false){
  return Put(new Label{Text=s,UseMnemonic=false,AutoEllipsis=true,ForeColor=color,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular)},x,y,w,h);
 }
 TextBox Field(string s,int x,int y,int w,int n){
  L(s,x,y,w,21,9,muted,true);
  return Put(new TextBox{MaxLength=n,BackColor=card,BorderStyle=BorderStyle.FixedSingle,ForeColor=light,Font=new Font("Segoe UI",12)},x,y+23,w,31);
 }
 Button B(string text,int x,int y,int w,EventHandler fn){
  var b=Put(new Button{Text=text,BackColor=card,ForeColor=light,FlatStyle=FlatStyle.Flat,UseVisualStyleBackColor=false,Font=new Font("Segoe UI",10,FontStyle.Bold)},x,y,w,39);
  b.FlatAppearance.BorderSize=0;b.Click+=fn;return b;
 }
 Label Value(int y,string s){
  L(s,24,y,151,23,9,muted,true);
  return L("—",179,y-2,414,25,10,light);
 }
 CheckBox Box(string s,int y){
  return Put(new CheckBox{Text=s,Checked=true,AutoSize=false,ForeColor=light,UseMnemonic=false,Font=new Font("Segoe UI",10)},24,y,566,24);
 }
 public Recorder(bool previewOnly=false){
  Text="SWTOR Raid Timing   /   1.6.4";StartPosition=FormStartPosition.CenterScreen;FormBorderStyle=FormBorderStyle.FixedSingle;
  Font=new Font("Segoe UI",10);BackColor=bg;ForeColor=light;MaximizeBox=false;AutoScroll=true;
  AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;ClientSize=new Size(614,751);
  Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath)??SystemIcons.Application;
  L("SWTOR    /    RAID TIMING     •     1.6.4",24,17,370,22,9,mint,true);
  elapsed=L("00:00:00",445,34,145,38,16,light,true);elapsed.TextAlign=ContentAlignment.TopRight;
  title=L("Recording setup",22,39,418,39,20,light,true);
  help=L(Session.Admin?"Administrator mode. Use Check setup to verify available signals.":"Standard mode. Combat logs and keybinds work without elevation. Windows may limit TCP and frame data.",24,82,582,40,10,Session.Admin?muted:amber);
  nick=Field("Character or alias",24,124,192,32);rating=Field("Alacrity rating",230,124,145,8);
  level=Field("Level",389,124,65,3);level.Text="85";
  L("Queue (sec)",468,124,120,22,9,muted,true);
  var choices=new ContextMenuStrip();
  queue=B("Unknown   ▾",468,147,121,(s,e)=>choices.Show(queue,0,queue.Height));queue.Height=29;
  string[] windows={"Unknown","0.00","0.25","0.50","0.75","1.00"};
  for(int i=0;i<windows.Length;i++){
   int option=i;
   choices.Items.Add(windows[i],null,(s,e)=>{queueIndex=option;queue.Text=windows[option]+"   ▾";});
  }
  disc=Field("Discipline (optional)",24,188,265,50);tag=Field("Raid label (optional)",302,188,287,32);
  zeal=Box("Zeal guild perk (+5% Alacrity)",248);zeal.Checked=false;zeal.Width=263;
  tips.SetToolTip(zeal,"Tick only when the passive bonus applies. Leave off for PvP and Master Mode operations. Click Update setup after changes.");
  L("Enter rating from Details, e.g. 2157.",302,251,288,24,9,muted);
  tips.SetToolTip(rating,"Enter the whole rating, without adding Zeal. Use 0 only if Details shows 0.");
  raw=Box("Include combat log from Start to Stop, with player names and IDs",283);
  frame=Box("Capture SWTOR frame times with bundled PresentMon",311);
  shortcuts=B("Combat keybinds…",24,343,187,(s,e)=>Configure());
  shortcutStatus=L("",224,350,373,30,10,muted);ShowChoice();
  L("LIVE SIGNALS",24,401,146,23,9,mint,true);
  detail=L(Session.Admin?"Administrator access":"Standard mode",173,400,229,23,9,muted);
  ids=B("My button IDs",411,392,178,(s,e)=>ShowButtonIds());
  ids.Height=32;ids.ForeColor=mint;
  tips.SetToolTip(ids,"View all approved keybinds for the last run or a saved private list, even with no ability matches.");
  net=Value(430,"TCP RTT / jitter");fps=Value(458,"Frame time");log=Value(486,"Combat log");saved=Value(514,"Saved rating");
  L("Local ZIP only. No uploads or game automation. Update setup after gear changes.",24,545,569,31,9,muted);
  action=B("Start recording",24,582,187,Action);action.BackColor=mint;action.ForeColor=bg;
  save=B("Update setup",222,582,159,UpdatePlan);save.Enabled=false;
  folder=B("Show ZIPs",392,582,197,(s,e)=>OpenDir(ready));
  recover=B("Recover ZIP",222,582,159,Recover);recover.BringToFront();recover.Visible=Archive.LatestPending()!=null;
  save.Visible=!recover.Visible;
  choose=B("Choose log folder",24,632,187,(s,e)=>ChooseLogs());
  B("Open log folder",222,632,159,(s,e)=>OpenLogs());B("Hide to tray",392,632,197,(s,e)=>Hide());
  reviewButton=B("Review matches",392,632,197,(s,e)=>Review());reviewButton.Visible=false;
  tips.SetToolTip(choose,"Optional. Choose the folder that contains the current SWTOR combat files.");
  raw.CheckedChanged+=(s,e)=>{if(run==null){if(!raw.Checked){selected=new Bind[0];captureLeft=false;}ShowChoice();DisplayFolder();}};
  setupCheck=B("Check setup",24,678,187,(s,e)=>Readiness());
  practiceButton=B("30-second test",222,678,159,(s,e)=>StartRun(true));
  preferences=B("Preferences",392,678,197,(s,e)=>Options());
  if(!previewOnly)LoadOptions();
  DisplayFolder();
  if(previewOnly)return;
  Shown+=(s,e)=>{if(autoCheck)CheckRelease();};
  Height=Math.Min(Height,Screen.FromControl(this).WorkingArea.Height-8);
  var menu=new ContextMenuStrip();
  menu.Items.Add("Show recorder",null,(s,e)=>RestoreWindow());menu.Items.Add("Show ZIPs",null,(s,e)=>OpenDir(ready));
  pauseItem=new ToolStripMenuItem("Pause keybinds"){Enabled=false};
  pauseItem.Click+=(s,e)=>TogglePause();menu.Items.Add(pauseItem);
  menu.Items.Add("Exit",null,(s,e)=>Close());
  tray=new NotifyIcon{Icon=Icon,Text="SWTOR Raid Timing",ContextMenuStrip=menu,Visible=true};
  tray.DoubleClick+=(s,e)=>RestoreWindow();Resize+=(s,e)=>{if(WindowState==FormWindowState.Minimized)Hide();};
  clock.Interval=450;clock.Tick+=(s,e)=>RefreshSession();clock.Start();
 }
 Setup Plan(){
  var p=new Setup{zeal=zeal.Checked,player=nick.Text.Trim(),rating=Setup.ParseRating(rating.Text),tag=tag.Text.Trim(),disc=disc.Text.Trim()};
  int l;if(!int.TryParse(level.Text,out l)||l<1||l>100)throw new ArgumentException("Check the character level.");
  p.level=l.ToString(Csv.Inv);p.queue=queueIndex==0?"":((queueIndex-1)*250).ToString(Csv.Inv);
  if(p.player.Length==0)throw new ArgumentException("Enter your character name or a unique raid alias.");
  return p;
 }
 void RestoreWindow(){Show();WindowState=FormWindowState.Normal;Activate();}
 void Msg(string s){MessageBox.Show(this,s,"SWTOR Raid Timing",MessageBoxButtons.OK,MessageBoxIcon.Information);}
 void DisplayFolder(){
  if(!manualFolder)logFolder=LogLocation.Auto();
  choose.Enabled=raw.Checked;
  tips.SetToolTip(log,logFolder);
  bool found=LogLocation.HasLog(logFolder);
  log.ForeColor=found||!raw.Checked?light:amber;
  string shown=logFolder;
  if(logFolder.Length>44&&logFolder.EndsWith(@"\Star Wars - The Old Republic\CombatLogs",StringComparison.OrdinalIgnoreCase)){
   var docs=Directory.GetParent(Directory.GetParent(logFolder).FullName);
   shown=(docs.Parent==null?"":docs.Parent.Name+"\\")+docs.Name+@"\…\CombatLogs";
  }
  log.Text=!raw.Checked?"Log capture disabled":found?(manualFolder?"Chosen":"Found")+"   /   "+shown:
    Directory.Exists(logFolder)?"Folder found   /   waiting for first log":"Missing   /   use Choose log folder";
 }
 bool ChooseLogs(){
  if(run!=null)return false;
  using(var picker=new FolderBrowserDialog()){
   picker.Description="Choose the SWTOR CombatLogs folder. The selection lasts until you close this app.";
   picker.ShowNewFolderButton=false;
   if(Directory.Exists(logFolder))picker.SelectedPath=logFolder;
   if(picker.ShowDialog(this)!=DialogResult.OK)return false;
   string error=LogLocation.Validate(picker.SelectedPath);
   if(error!=""){Msg(error);return false;}
   logFolder=picker.SelectedPath;manualFolder=true;DisplayFolder();return true;
  }
 }
 void OpenLogs(){
  if(run==null)DisplayFolder();
  if(!Directory.Exists(logFolder)){Msg("Enable combat logging in SWTOR or use Choose log folder.\nExpected folder\n"+logFolder);return;}
  Open(logFolder,"");
 }
 void Open(string dir,string selected){
  string result=FolderViewer.Show(dir,selected,FolderViewer.Launch);
  if(result!="")Msg(result);
 }
 void OpenDir(string selected){
  try{Directory.CreateDirectory(Archive.Zips);}
  catch(Exception ex){Msg("Unable to access the sharing folder.\n\n"+Archive.Zips+"\n\n"+ex.Message);return;}
  Open(Archive.Zips,selected);
 }
 void UpdatePlan(object s,EventArgs e){
  try{if(run!=null&&!run.stop&&!run.done){run.Change(Plan());help.Text="Saving setup…";}}catch(Exception ex){Msg(ex.Message);}
 }
 void ControlsFor(bool active){
  setupCheck.Enabled=practiceButton.Enabled=preferences.Enabled=!active;
  ids.Visible=!active;detail.Width=active?416:229;
  raw.Enabled=frame.Enabled=!active;save.Enabled=active;action.Enabled=true;
  action.Text=active?"Stop && create ZIP":"Start recording";action.BackColor=active?amber:mint;
  recover.Enabled=true;recover.Visible=!active&&Archive.LatestPending()!=null;
  save.Visible=!recover.Visible;choose.Enabled=!active&&raw.Checked;
 }
 void Action(object s,EventArgs e){
  if(run!=null){StopRecording();return;}
  StartRun(false);
 }
 void StartRun(bool test){
  if(busy||run!=null)return;
  try{
   var p=test?new Setup{player="Practice",level="85",rating="0",queue="",disc="",tag=""}:Plan();
   if(raw.Checked){
    DisplayFolder();
    if(LogLocation.Validate(logFolder)!="" && !ChooseLogs())return;
   }
   if(!ConfirmRun(test,p))return;
   if(!test)ready="";
   var next=new Session(p,raw.Checked,frame.Checked,logFolder){practice=test};
   if(raw.Checked&&selected.Length>0)next.inputs=new CombatInput(selected,next.StopRequested,()=>next.StopUtc,captureLeft);
   if(!test){lastMap=null;review=new string[0];}
   reviewButton.Visible=false;run=next;lastAlert="";ControlsFor(true);help.ForeColor=muted;
   if(test){action.Text="End test";save.Enabled=false;}
   new Thread(run.Run){IsBackground=true,Name="Raid recorder"}.Start();RefreshSession();
  }catch(Exception ex){Msg(ex.Message);}
 }
 void StopRecording(){if(run==null)return;run.stop=true;action.Enabled=save.Enabled=false;action.Text=run.practice?"Ending test…":"Saving…";}
 // .NET Framework NotifyIcon.Text throws above 63 UTF-16 code units.
 // Do not let the status balloon interrupt completion of a saved session.
 internal static string TrayText(Session s){
  string suffix=s.inputs==null||s.stop||s.done?"":s.inputs.Paused?" • keys paused":" • keybinds on";
  string text="SWTOR Raid Timing / "+s.status+suffix;
  return text.Length<=63?text:text.Substring(0,62)+"…";
 }
 void RefreshSession(){
  if(run==null)return;
  var s=run;UpdateInputs(s);
  if(!s.stop)elapsed.Text=TimeSpan.FromSeconds((Clock.Now-s.started)/(double)Stopwatch.Frequency).ToString(@"hh\:mm\:ss");
  net.Text=s.net;fps.Text=s.frames;log.Text=s.log;saved.Text=s.savedRating+(s.applied>0?(s.savedZeal?"   /   Zeal +5%":"   /   Zeal off"):"")+
   (s.include?"   /   +25% procs: "+s.zealProcs:"   /   Proc detection off");
  if(s.practice)saved.Text="Test only • setup will not be saved";
  if(!s.done)detail.Text=s.info;
  if(s.done){title.Text=s.status;detail.Text="Check the ZIP before sending it.";}
  else title.Text=s.stop&&s.status!="Finishing combat log"?"Saving recording…":s.status;
  help.Text=s.problem!=""?s.problem:s.done?s.info:s.stop&&s.status=="Finishing combat log"?"Waiting up to 5 seconds for delayed log entries from before Stop.":s.stop?"Keep the recorder open while it creates the ZIP.":s.include&&s.log.Contains("Waiting")?"No new combat rows yet. Use an ability and check combat logging.":"Setup "+s.applied+"   /   Recording locally. Check for fresh RTT, frames and log rows.";
  help.ForeColor=(s.problem!=""||s.log.Contains("Waiting")||s.status.Contains("check"))?amber:muted;
  net.ForeColor=s.net.StartsWith("Flow")?light:amber;log.ForeColor=s.log.StartsWith("Idle")||s.log.Contains("Waiting")?amber:light;
  tray.Text=TrayText(s);RefreshAlert(s);
  if(s.practice){
   if(lastAlert=="")title.Text=s.done?s.status:s.stop?"Ending test…":"Testing • "+Math.Max(0,30-(Clock.Now-s.started)/Stopwatch.Frequency)+"s left";
   if(!s.stop&&!s.done&&lastAlert=="")help.Text="Start a fresh dummy fight in SWTOR. Pause before typing. No ZIP will be created.";
   if(!s.done)return;
   run=null;ControlsFor(false);ShowChoice();detail.Text="Test ended";help.Text=s.info;
   reviewButton.Visible=review.Length>0;if(reviewButton.Visible)reviewButton.BringToFront();
   if(closing){Close();return;}
   if(!Visible)RestoreWindow();
   ShowReport("Private test",s.report==""?s.problem:s.report,false);return;
  }
  if(!s.done)return;
  ready=s.zip;run=null;ControlsFor(false);selected=new Bind[0];captureLeft=false;ShowChoice();
  if(s.inputs!=null){
   // Preserve the approved button list in export order even if no ability met
   // the match threshold. Never retain the sampler or the session record here.
   lastMap=new ButtonMap(Path.GetFileName(s.path),s.inputs.buttons);
   detail.Text="Check IDs before closing →";
   shortcutStatus.Text=s.inputs.Saved+" presses   /   "+s.inputs.Matched+" matches"+(s.inputs.clicksEnabled?"   /   "+s.inputs.ClickSaved+" clicks":"");
   review=s.inputs.review.ToArray();reviewButton.Visible=review.Length>0;if(reviewButton.Visible)reviewButton.BringToFront();
  }
  if(closing){Close();return;}
  if(!Visible)RestoreWindow();
  if(s.problem!="")Msg(s.problem+"\n\n"+s.info);
  if(ready!="")ShowReport("Recording report",s.report,true);
 }
 void Recover(object sender,EventArgs e){
  if(run!=null||busy)return;
  string src=Archive.LatestPending();
  if(src==null){Msg("No unfinished sessions found.");return;}
  if(MessageBox.Show(this,"Package saved files from "+Path.GetFileName(src)+"?\nThe ZIP may contain partial logs, keybind timings and character IDs.","Recover session",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
  busy=true;recover.Enabled=action.Enabled=false;title.Text="Recovering…";
  ThreadPool.QueueUserWorkItem(x=>{
   string err="";try{ready=Archive.Save(src,Archive.Zips);}catch(Exception ex){err=ex.Message;}
   BeginInvoke(new Action(()=>{busy=false;ControlsFor(false);title.Text=err==""?"Recovered ZIP":"Recovery failed";if(err=="")OpenDir(ready);else Msg(err);}));
  });
 }
 protected override void OnFormClosing(FormClosingEventArgs e){
  if(e.CloseReason!=CloseReason.WindowsShutDown){
   if(busy){e.Cancel=true;return;}
   if(run!=null){
    e.Cancel=true;
    if(closing)return;
    if(!run.stop&&MessageBox.Show(this,run.practice?"End the test and exit?":"Stop recording, save a ZIP and exit?","SWTOR Raid Timing",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
    closing=true;StopRecording();return;
   }
  }
  ResumeKey(false);if(notice!=null)notice.Dispose();clock.Stop();tips.Dispose();if(tray!=null){tray.Visible=false;tray.Dispose();}base.OnFormClosing(e);
 }
 [STAThread]static void Main(){
  Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
  bool first;
  using(var m=new Mutex(true,@"Local\SWTOR_RaidTiming_1",out first)){
   if(!first){MessageBox.Show("Raid Timing is already open. Double-click the tray icon.");return;}
   try{Application.Run(new Recorder());}catch(Exception e){MessageBox.Show("Recorder error. Any saved data stays in Local AppData.\n"+e.Message);}
  }
 }
}
