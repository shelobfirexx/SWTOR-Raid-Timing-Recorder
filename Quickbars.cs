using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Xml;
using System.Runtime.InteropServices;
using System.Text;

// This small vocabulary is also enforced at the sampling boundary. No arbitrary keycodes.
sealed class Bind {
 public readonly int code;
 public readonly string ability;
 public int Key {get{return code>>3;}}
 public int Mask {get{return code&7;}}
 public static readonly string[] Mod={"Plain","Shift","Alt","Shift + Alt","Ctrl","Shift + Ctrl","Alt + Ctrl","Shift + Alt + Ctrl"};
 public static readonly int[] Row=Enumerable.Range(49,9).Concat(new[]{48,189,187}).ToArray();
 // The slash/chat guard (191) remains reserved on every layout.
 // SWTOR encodes wheel directions in the key field. They are not virtual keys.
 public const int WheelUp=14,WheelDown=15;
 public bool Wheel {get{return Key==WheelUp||Key==WheelDown;}}
 static readonly int[] Oem={186,187,188,189,190,192,219,220,221,222,223,226};
 static readonly int[] Navigation={33,34,35,36,37,38,39,40,45,46};
 static readonly int[] Operators={106,107,108,109,110,111};
 public static readonly int[] Allowed=Row.Concat(Enumerable.Range(96,10)).Concat(Enumerable.Range(112,24)).Concat(Navigation).Concat(Operators).Concat(Oem).Concat(new[]{4,5,6,WheelUp,WheelDown,32}).Concat(Enumerable.Range(65,26)).Distinct().ToArray();
 public static readonly string[] LetterGroups={"QERF","ZXCV","TGB","YUHJN","IOPKLM","WASD"};
 public const int FirstLetters=6;
 public static readonly string[] Groups=new string[]{"1–0 • plain, Shift, Ctrl, Alt","1–0","1–0 and OEM minus/plus","F1–F12","Numpad 0–9","Middle + mouse 4, 5"}.Concat(LetterGroups.Select(row=>"Letters   "+string.Join(" ",row.ToCharArray()))).Concat(new[]{"Arrows","Home, End, PgUp, PgDn","Insert, Delete","Numpad operators","F13–F24","Wheel Up","Wheel Down","Space (modifier required)"}).ToArray();
 public static Bind[] Preset(int group,int modifier){
  if(group<0||group>=Groups.Length||modifier<0||modifier>=Mod.Length)throw new ArgumentOutOfRangeException();
  int extra=group-FirstLetters-LetterGroups.Length;
  if(extra>=0){
   var more=new[]{new[]{37,38,39,40},new[]{36,35,33,34},new[]{45,46},Operators,Enumerable.Range(124,12).ToArray(),new[]{WheelUp},new[]{WheelDown},new[]{32}};
   return more[extra].Where(k=>Valid(k*8+modifier)).Select(k=>new Bind(k*8+modifier)).ToArray();
  }
  if(group>=FirstLetters)return LetterGroups[group-FirstLetters].Select(k=>new Bind(k*8+modifier)).ToArray();
  var keys=group==5?new[]{4,5,6}:group==4?Enumerable.Range(96,10):group==3?Enumerable.Range(112,12):Row.Take(group==2?12:10);
  var masks=group==0?new[]{0,1,4,2}:new[]{modifier};
  return masks.SelectMany(m=>keys.Select(k=>new Bind(k*8+m))).ToArray();
 }
 public Bind ReverseWheel(){return Wheel?new Bind(code^8,ability):this;}
 public bool Letter {get{return Key>=65&&Key<=90;}}
 public bool MatchedOnly {get{return Letter||Key==32||Oem.Contains(Key);}}
 public static bool Valid(int c){return c>0 && c!=32*8 && Allowed.Contains(c>>3);}
 public Bind(int c,string name=""){
  if(!Valid(c))throw new ArgumentException("Unsupported shortcut.");
  code=c;ability=name.Trim();
 }
 // Translate a synthetic unmodified key only. No live keyboard state or typed text.
 [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint thread);
 [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
 static extern int ToUnicodeEx(uint key,uint scan,byte[] state,StringBuilder text,int size,uint flags,IntPtr layout);
 static string Legend(int k){
  var text=new StringBuilder(8);
  int n=ToUnicodeEx((uint)k,0,new byte[256],text,8,4,GetKeyboardLayout(0));
  return n!=0&&text.Length>0&&!char.IsControl(text[0])?text[0].ToString():"";
 }
 internal static string LayoutLabel(int k,string face){
  if(k>=48&&k<=57)return ((char)k).ToString()+(face==""||face==((char)k).ToString()?"":" · "+face);
  return face==""?"OEM "+k:face+" (OEM "+k+")";
 }
 public static string Label(int k){
  if((k>=48&&k<=57)||Oem.Contains(k)||k==191)return LayoutLabel(k,Legend(k));
  if(k==WheelUp)return "Wheel Up";if(k==WheelDown)return "Wheel Down";
  if(k==4)return "Middle mouse";if(k==5||k==6)return "Mouse "+(k-1);
  if(k>=112&&k<=135)return "F"+(k-111);
  if(k>=96&&k<=105)return "Num "+(k-96);
  if(k>=106&&k<=111)return "Num "+new[]{"*","+","separator","-","decimal","/"}[k-106];
  if(k>=65&&k<=90)return ((char)k).ToString();
  switch(k){
   case 1:return "Left mouse";case 2:return "Right mouse";case 8:return "Backspace";case 9:return "Tab";
   case 13:return "Enter";case 16:return "Shift";case 17:return "Ctrl";case 18:return "Alt";
   case 20:return "Caps Lock";case 27:return "Escape";case 32:return "Space";
   case 33:return "Page Up";case 34:return "Page Down";case 35:return "End";case 36:return "Home";
   case 37:return "Left arrow";case 38:return "Up arrow";case 39:return "Right arrow";case 40:return "Down arrow";
   case 45:return "Insert";case 46:return "Delete";
  }
  return k>0&&k<256&&Enum.IsDefined(typeof(Keys),k)?((Keys)k).ToString():"Unknown key";
 }
 static string Explain(int c){
  if(c<0)return "Unknown encoding";
  int k=c>>3,m=c&7;
  string reason=k==13||k==191?"reserved for chat pause":
   k==1?"left-click timing requires separate consent":
   k==2?"right mouse is reserved for camera controls":
   k==16||k==17||k==18?"modifier alone is not a combat keybind":
   k==32?"plain Space is excluded. Choose a modified combat binding":
   k==9||k==27||k==8?"movement, targeting or editing key outside the supported list":
   k<=0||k>255?"unrecognized key code":"outside the supported combat key list";
  return (m==0?"":Mod[m]+" + ")+Label(k)+" (VK "+k+") — "+reason;
 }
 public string Shortcut {get{return (Mask==0?"":Mod[Mask]+" + ")+Label(Key);}}
 public override string ToString(){return Shortcut+(ability==""?"":"    /    "+ability);}
 public static Bind[] Parse(Stream xml,out int skipped){
  var issues=new List<string>();var result=ParseDetailed(xml,issues);skipped=issues.Count;return result;
 }
 internal static Bind[] ParseDetailed(Stream xml,List<string> issues,List<string> wheelSlots=null){
  var set=new SortedSet<int>();
  var cfg=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=512000};
  var d=new XmlDocument{XmlResolver=null};
  using(var r=XmlReader.Create(xml,cfg))d.Load(r);
  if(d.DocumentElement.Name!="Keybindings"||d.DocumentElement.GetAttribute("Version")!="1")throw new InvalidDataException("Expected a version 1 SWTOR keybinding export.");
  foreach(XmlElement b in d.SelectNodes("/Keybindings/KeybindingGroup/Keybinding")){
   if(!Regex.IsMatch(b.GetAttribute("Name"),@"^(?:Left|Right|BottomCenter|TopCenter|BottomLeft|BottomRight|TopLeft|TopRight|Extra|Additional)?Quickslot(?:[1-9]|1[0-2])$"))continue;
   foreach(XmlElement k in b.SelectNodes("Key")){
    string slot=b.GetAttribute("Name");
    int c;if(!int.TryParse(k.InnerText,out c)){issues.Add(slot+" — invalid numeric XML key value");continue;}
    if(c==0)continue;
    if(Valid(c)){
     set.Add(c);
     if(wheelSlots!=null&&(c>>3==WheelUp||c>>3==WheelDown))
      wheelSlots.Add(slot+"    "+new Bind(c).Shortcut);
    }else issues.Add(slot+" [XML "+c+"]  "+Explain(c));
   }
  }
  return set.Select(c=>new Bind(c)).ToArray();
 }
}
sealed class Quickbars : Form {
 readonly ListBox chosen=new ListBox();
 readonly ComboBox mods=new ComboBox();

 readonly Label note=new Label();
 readonly CheckBox agree=new CheckBox(),left=new CheckBox();
 public bool CaptureLeft;
 readonly ComboBox ground=new ComboBox();
 readonly Button confirm=new Button();
 readonly Color dark=Color.FromArgb(14,24,38),panel=Color.FromArgb(33,52,73),mint=Color.FromArgb(96,227,199);
 public Bind[] Result=new Bind[0];
 T Place<T>(T x,int a,int b,int w,int h)where T:Control{x.SetBounds(a,b,w,h);Controls.Add(x);return x;}
 Label L(string t,int x,int y,int w,int h){return Place(new Label{Text=t,UseMnemonic=false},x,y,w,h);}
 void Style(Button b,string s,int x,int y,int w,Action fn){
  Place(b,x,y,w,34);b.Text=s;b.FlatStyle=FlatStyle.Flat;b.BackColor=panel;b.FlatAppearance.BorderSize=0;b.Click+=(o,e)=>fn();
 }
 void Add(Bind b){
  if(!chosen.Items.Cast<Bind>().Any(x=>x.code==b.code))chosen.Items.Add(b);UpdateCount();}
 void UpdateCount(){
  var list=chosen.Items.Cast<Bind>();
  var letters=list.Where(b=>b.Letter).Select(b=>b.Key).Distinct().Count();
  note.Text=chosen.Items.Count+" shortcuts / "+letters+" letters";
  note.ForeColor=mint;
  agree.Checked=false;confirm.Enabled=false;
  agree.Enabled=left.Enabled=chosen.Items.Count>0;
  if(!left.Enabled)left.Checked=false;
  agree.Text="I agree to record listed keybinds this session. ZIP includes anonymous press times, even unrelated scrolls if selected. Letters, OEM and Space share matches only. Pause before typing.";
 }
 internal void Merge(Bind[] found){
  foreach(var b in found)Add(b);
  UpdateCount();
 }
 static string lastFolder;
 internal static string ExportDirectory(string local,string previous){
  if(!String.IsNullOrWhiteSpace(previous)&&Directory.Exists(previous))return previous;
  return String.IsNullOrWhiteSpace(local)?"":Path.Combine(local,@"SWTOR\swtor\settings\Keybindings");
 }
 static string CurrentFolder(){
  return ExportDirectory(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),lastFolder);
 }
 internal static string SingleXml(string folder){
  if(!Directory.Exists(folder))return "";
  try{
   var files=Directory.EnumerateFiles(folder,"*.xml",SearchOption.TopDirectoryOnly)
    .Where(x=>String.Equals(Path.GetExtension(x),".xml",StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
   return files.Length==1?Path.GetFileName(files[0]):"";
  }catch(IOException){return "";}catch(UnauthorizedAccessException){return "";}
 }
 void OpenExports(){
  string dir=CurrentFolder();
  if(!Directory.Exists(dir)){
   MessageBox.Show(this,"No SWTOR keybindings folder found. Export a layout in SWTOR Preferences, or use Find XML to browse for an existing file.\n\nExpected folder\n"+dir,"Keybinding exports");return;
  }
  string error=FolderViewer.Show(dir,"",FolderViewer.Launch);
  if(error!="")MessageBox.Show(this,error,"Keybinding exports");
 }
 void ShowIssues(int count,List<string> issues){
  using(var box=new Form{Text="Keybind import",StartPosition=FormStartPosition.CenterParent,
    ClientSize=new Size(690,355),MinimumSize=new Size(440,260),Font=Font,BackColor=dark,ForeColor=Color.White,
    Padding=new Padding(16),MinimizeBox=false}){
   var close=new Button{Text="OK",Dock=DockStyle.Bottom,Height=36,DialogResult=DialogResult.OK,BackColor=panel,FlatStyle=FlatStyle.Flat};
   var title=new Label{Text=count+" distinct keybinds found. "+issues.Count+" entries skipped. Review your quickbars.",
     Dock=DockStyle.Top,Height=50,ForeColor=mint,UseMnemonic=false};
   var detail=new TextBox{Multiline=true,ReadOnly=true,Dock=DockStyle.Fill,ScrollBars=ScrollBars.Vertical,
     BackColor=panel,ForeColor=Color.White,BorderStyle=BorderStyle.None,WordWrap=true,
     Text=issues.Count==0?"No assigned quickbar keys found. Check your SWTOR export.":string.Join(Environment.NewLine+Environment.NewLine,issues)};
   box.Controls.Add(detail);box.Controls.Add(title);box.Controls.Add(close);
   box.AcceptButton=box.CancelButton=close;box.ShowDialog(this);
  }
 }
 void Import(){
  string p=CurrentFolder();
  using(var f=new OpenFileDialog{Title="Choose a SWTOR keybinding export",Filter="SWTOR keybindings|*.xml",RestoreDirectory=true,CheckFileExists=true}){
   if(Directory.Exists(p)){
    f.InitialDirectory=p;
    f.FileName=SingleXml(p);
   }else{
    MessageBox.Show(this,"No default export folder found. Browse for your XML, or cancel and save a layout in SWTOR Preferences under Keybinding Import/Export.","Find XML");
   }
   if(f.ShowDialog(this)!=DialogResult.OK)return;
   try{
    var issues=new List<string>();var wheelSlots=new List<string>();Bind[] found;
    using(var s=File.OpenRead(f.FileName))found=Bind.ParseDetailed(s,issues,wheelSlots);
    lastFolder=Path.GetDirectoryName(f.FileName);
    if(found.Any(b=>b.Wheel)){
     var answer=MessageBox.Show(this,"Check vertical wheel directions against your in-game quickbars.\n\n"+
      string.Join(Environment.NewLine,wheelSlots.Take(12))+(wheelSlots.Count>12?"\n… and "+(wheelSlots.Count-12)+" more":"")+
      "\n\nUse these directions? Yes keeps them. No swaps Up and Down for this import. Cancel leaves the list unchanged. Remove any wheel bindings used for zoom before approving.",
      "Check wheel keybinds",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question);
     if(answer==DialogResult.Cancel)return;
     if(answer==DialogResult.No)found=found.Select(b=>b.ReverseWheel()).ToArray();
    }
    Merge(found);
    if(issues.Count>0||found.Length==0)ShowIssues(found.Length,issues);
   }catch(Exception ex){MessageBox.Show(this,"Could not import these bindings. Check the export or use a preset.\n"+ex.Message);}
  }
 }
 public Quickbars(Bind[] previous,bool previousLeft=false){
  Text="Choose combat shortcuts";StartPosition=FormStartPosition.CenterParent;FormBorderStyle=FormBorderStyle.FixedDialog;
  BackColor=dark;ForeColor=Color.White;Font=new Font("Segoe UI",10);MinimizeBox=MaximizeBox=false;
  AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;AutoScroll=true;ClientSize=new Size(684,697);
  L("Combat shortcuts",22,14,635,38).Font=new Font("Segoe UI",16,FontStyle.Bold);
  L("Review the list and remove non-combat buttons. Sampling requires foreground SWTOR and combat events. Enter or / pauses. Resume after chat via tray or Ctrl+Alt+F10.",24,57,632,51);
  var groups=new ComboBox();
  foreach(var c in new[]{groups,mods}){c.DropDownStyle=ComboBoxStyle.DropDownList;c.FlatStyle=FlatStyle.Flat;c.ForeColor=dark;c.BackColor=Color.White;}
  L("Infer abilities from combat logs",24,108,270,24).ForeColor=mint;
  groups.MaxDropDownItems=12;groups.IntegralHeight=false;groups.DropDownHeight=290;
  Place(groups,24,134,247,29);groups.Items.AddRange(Bind.Groups);groups.SelectedIndex=0;
  Place(mods,24,171,247,29);mods.Items.AddRange(Bind.Mod);mods.SelectedIndex=0;
  Style(new Button(),"Add preset",24,208,247,()=>{
   var added=Bind.Preset(groups.SelectedIndex,mods.SelectedIndex);
   if(added.Length==0){MessageBox.Show(this,"Select Shift, Ctrl or Alt for Space. Plain Space is excluded.");return;}
   foreach(var b in added)Add(b);
  });
  var info=L("40 shortcuts across 4 rows",24,173,251,26);
  Action sync=()=>{mods.Enabled=groups.SelectedIndex!=0;mods.Visible=mods.Enabled;info.Visible=!mods.Enabled;};

  groups.SelectedIndexChanged+=(o,e)=>sync();sync();
  L("SWTOR keybindings (optional)",24,257,250,25).ForeColor=mint;
  L("Use your in-game Windows layout. Check the list before approving.",24,284,250,50);
  Style(new Button(),"Find XML",24,337,247,Import);
  Style(new Button(),"Open folder",24,379,247,OpenExports);
  Style(new Button(),"Clear list",24,423,247,()=>{chosen.Items.Clear();UpdateCount();});
  Place(note,298,120,228,29);note.ForeColor=mint;
  Style(new Button(),"Remove",535,113,125,()=>{if(chosen.SelectedIndex>=0)chosen.Items.RemoveAt(chosen.SelectedIndex);UpdateCount();});
  chosen.BackColor=panel;chosen.ForeColor=Color.White;chosen.BorderStyle=BorderStyle.None;chosen.HorizontalScrollbar=true;
  Place(chosen,298,158,362,300);
  L("Optional ground ability",24,471,200,25).ForeColor=mint;
  ground.DropDownStyle=ComboBoxStyle.DropDownList;
  Place(ground,222,467,270,30);ground.Items.Add("Infer from the log");
  ground.Items.AddRange(Ground.Labels);ground.SelectedIndex=0;
  Style(new Button(),"Set on selected",500,464,160,()=>{
   int pos=chosen.SelectedIndex;
   if(pos<0){MessageBox.Show(this,"Choose a shortcut in the list first.");return;}
   var old=(Bind)chosen.Items[pos];string label=ground.SelectedIndex==0?"":ground.Text;
   if(label!=""&&chosen.Items.Cast<Bind>().Any(b=>b.code!=old.code&&b.ability==label)){MessageBox.Show(this,"This ability is already assigned. Clear its other assignment first.");return;}
   chosen.Items[pos]=new Bind(old.code,label);UpdateCount();
  });
  chosen.SelectedIndexChanged+=(s,e)=>{var b=chosen.SelectedItem as Bind;
    ground.SelectedIndex=b==null?0:Math.Max(0,ground.Items.IndexOf(b.ability));};
  Place(left,24,504,636,54);left.Name="groundClicks";left.ForeColor=mint;
  left.Text="Include left-click times in the ZIP for ground targeting. Includes unrelated combat clicks while SWTOR is in front. No pointer positions.";
  left.CheckedChanged+=(s,e)=>{agree.Checked=false;};
  Place(agree,24,564,634,68);
  agree.CheckedChanged+=(s,e)=>confirm.Enabled=agree.Checked&&chosen.Items.Count>0;
  Style(new Button(),"Turn off",24,641,128,()=>{DialogResult=DialogResult.OK;});
  Style(new Button(),"Cancel",335,641,118,()=>DialogResult=DialogResult.Cancel);
  Style(confirm,"Use these shortcuts",462,641,198,()=>{Result=chosen.Items.Cast<Bind>().ToArray();CaptureLeft=left.Checked;DialogResult=DialogResult.OK;});
  confirm.BackColor=mint;confirm.ForeColor=dark;
  foreach(var b in previous)Add(b);UpdateCount();left.Checked=previousLeft&&left.Enabled;
  Shown+=(s,e)=>{var area=Screen.FromControl(this).WorkingArea;if(Height>area.Height){
    AutoScrollMinSize=ClientSize;Width+=SystemInformation.VerticalScrollBarWidth;Height=area.Height;Top=area.Top;}};
 }
}

