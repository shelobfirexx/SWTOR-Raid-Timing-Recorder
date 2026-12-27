using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Xml;

// This small vocabulary is also enforced at the sampling boundary. No arbitrary keycodes.
sealed class Bind {
 public readonly int code;
 public readonly string ability;
 public int Key {get{return code>>3;}}
 public int Mask {get{return code&7;}}
 public static readonly string[] Mod={"Plain","Shift","Alt","Shift + Alt","Ctrl","Shift + Ctrl","Alt + Ctrl","Shift + Alt + Ctrl"};
 public static readonly int[] Row=Enumerable.Range(49,9).Concat(new[]{48,189,187}).ToArray();
 public static readonly int[] Allowed=Row.Concat(Enumerable.Range(96,10)).Concat(Enumerable.Range(112,12)).Concat(new[]{4,5,6}).Concat(Enumerable.Range(65,26)).ToArray();
 public static readonly string[] LetterGroups={"QERF","ZXCV","TGB","YUHJN","IOPKLM","WASD"};
 public const int FirstLetters=6;
 public static readonly string[] Groups=new string[]{"1–0 • plain, Shift, Ctrl, Alt","1–0","1–0 and - =","F1–F12","Numpad 0–9","Middle + mouse 4, 5"}.Concat(LetterGroups.Select(row=>"Letters   "+string.Join(" ",row.ToCharArray()))).ToArray();
 public static Bind[] Preset(int group,int modifier){
  if(group<0||group>=Groups.Length||modifier<0||modifier>=Mod.Length)throw new ArgumentOutOfRangeException();
  if(group>=FirstLetters)return LetterGroups[group-FirstLetters].Select(k=>new Bind(k*8+modifier)).ToArray();
  var keys=group==5?new[]{4,5,6}:group==4?Enumerable.Range(96,10):group==3?Enumerable.Range(112,12):Row.Take(group==2?12:10);
  var masks=group==0?new[]{0,1,4,2}:new[]{modifier};
  return masks.SelectMany(m=>keys.Select(k=>new Bind(k*8+m))).ToArray();
 }
 public bool Letter {get{return Key>=65&&Key<=90;}}
 public static bool Valid(int c){return c>0 && Allowed.Contains(c>>3);}
 public Bind(int c,string name=""){
  if(!Valid(c))throw new ArgumentException("Unsupported shortcut.");
  code=c;ability=name.Trim();
 }
 public static string Label(int k){
  if(k==189)return "-";if(k==187)return "=";
  if(k==4)return "Middle mouse";if(k==5||k==6)return "Mouse "+(k-1);
  if(k>=112)return "F"+(k-111);
  if(k>=96)return "Num "+(k-96);
  return ((char)k).ToString();
 }
 public string Shortcut {get{return (Mask==0?"":Mod[Mask]+" + ")+Label(Key);}}
 public override string ToString(){return Shortcut+(ability==""?"":"    /    "+ability);}
 public static Bind[] Parse(Stream xml,out int skipped){
  skipped=0;var set=new SortedSet<int>();
  var cfg=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=512000};
  var d=new XmlDocument{XmlResolver=null};
  using(var r=XmlReader.Create(xml,cfg))d.Load(r);
  if(d.DocumentElement.Name!="Keybindings"||d.DocumentElement.GetAttribute("Version")!="1")throw new InvalidDataException("Expected a version 1 SWTOR keybinding export.");
  foreach(XmlElement b in d.SelectNodes("/Keybindings/KeybindingGroup/Keybinding")){
   if(!Regex.IsMatch(b.GetAttribute("Name"),@"^(?:Left|Right|BottomCenter|TopCenter|BottomLeft|BottomRight|TopLeft|TopRight|Extra|Additional)?Quickslot(?:[1-9]|1[0-2])$"))continue;
   foreach(XmlElement k in b.SelectNodes("Key")){
    int c;if(!int.TryParse(k.InnerText,out c)||c==0)continue;
    if(Valid(c))set.Add(c);else skipped++;
   }
  }
  return set.Select(c=>new Bind(c)).ToArray();
 }
}
sealed class Quickbars : Form {
 readonly ListBox chosen=new ListBox();
 readonly ComboBox mods=new ComboBox();

 readonly Label note=new Label();
 readonly CheckBox agree=new CheckBox();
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
  agree.Enabled=chosen.Items.Count>0;
  agree.Text="I agree to record all listed shortcuts this session. ZIP includes IDs, press times and matches. Letters share matched timing only. Pause before typing.";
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
    int skip;Bind[] found;
    using(var s=File.OpenRead(f.FileName))found=Bind.Parse(s,out skip);
    lastFolder=Path.GetDirectoryName(f.FileName);
    Merge(found);
    if(skip>0||found.Length==0)MessageBox.Show(this,found.Length+" supported shortcuts found. "+skip+" unsupported entries skipped. Check the list against your bars.","Import summary");
   }catch(Exception ex){MessageBox.Show(this,"Could not import these bindings. Check the export or use a preset.\n"+ex.Message);}
  }
 }
 public Quickbars(Bind[] previous){
  Text="Choose combat shortcuts";StartPosition=FormStartPosition.CenterParent;FormBorderStyle=FormBorderStyle.FixedDialog;
  BackColor=dark;ForeColor=Color.White;Font=new Font("Segoe UI",10);MinimizeBox=MaximizeBox=false;
  AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;AutoScroll=true;ClientSize=new Size(684,584);
  L("Combat shortcuts",22,14,635,38).Font=new Font("Segoe UI",16,FontStyle.Bold);
  L("Review the list and remove non-combat buttons. Sampling requires foreground SWTOR and combat events. Enter or / pauses. Resume in the recorder.",24,57,632,51);
  var groups=new ComboBox();
  foreach(var c in new[]{groups,mods}){c.DropDownStyle=ComboBoxStyle.DropDownList;c.FlatStyle=FlatStyle.Flat;c.ForeColor=dark;c.BackColor=Color.White;}
  L("Infer abilities from combat logs",24,108,270,24).ForeColor=mint;
  groups.MaxDropDownItems=12;groups.IntegralHeight=false;groups.DropDownHeight=290;
  Place(groups,24,134,247,29);groups.Items.AddRange(Bind.Groups);groups.SelectedIndex=0;
  Place(mods,24,171,247,29);mods.Items.AddRange(Bind.Mod);mods.SelectedIndex=0;
  Style(new Button(),"Add preset",24,208,247,()=>{foreach(var b in Bind.Preset(groups.SelectedIndex,mods.SelectedIndex))Add(b);});
  var info=L("40 shortcuts across 4 rows",24,173,251,26);
  Action sync=()=>{mods.Enabled=groups.SelectedIndex!=0;mods.Visible=mods.Enabled;info.Visible=!mods.Enabled;};

  groups.SelectedIndexChanged+=(o,e)=>sync();sync();
  L("SWTOR keybindings (optional)",24,257,250,25).ForeColor=mint;
  L("Find an export or browse to it. Check the list before approving.",24,284,250,50);
  Style(new Button(),"Find XML",24,337,247,Import);
  Style(new Button(),"Open folder",24,379,247,OpenExports);
  Style(new Button(),"Clear list",24,423,247,()=>{chosen.Items.Clear();UpdateCount();});
  Place(note,298,120,228,29);note.ForeColor=mint;
  Style(new Button(),"Remove",535,113,125,()=>{if(chosen.SelectedIndex>=0)chosen.Items.RemoveAt(chosen.SelectedIndex);UpdateCount();});
  chosen.BackColor=panel;chosen.ForeColor=Color.White;chosen.BorderStyle=BorderStyle.None;chosen.HorizontalScrollbar=true;
  Place(chosen,298,158,362,300);  Place(agree,24,465,634,51);agree.Text="I agree for this session. ZIP includes button IDs, press times and matches. Letters share matched timing only. Pause before typing or chat may affect matches.";
  agree.CheckedChanged+=(s,e)=>confirm.Enabled=agree.Checked&&chosen.Items.Count>0;
  Style(new Button(),"Turn off",24,533,128,()=>{DialogResult=DialogResult.OK;});
  Style(new Button(),"Cancel",335,533,118,()=>DialogResult=DialogResult.Cancel);
  Style(confirm,"Use these shortcuts",462,533,198,()=>{Result=chosen.Items.Cast<Bind>().ToArray();DialogResult=DialogResult.OK;});
  confirm.BackColor=mint;confirm.ForeColor=dark;
  foreach(var b in previous)Add(b);UpdateCount();
 }
}

