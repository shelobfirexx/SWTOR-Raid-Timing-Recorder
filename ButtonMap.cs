using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Windows.Forms;
using System.Text.RegularExpressions;
using System.Security.Cryptography;

// A snapshot of the approved list in this run's random order. No activations,
// press history, letter timings, player inputs or automatic persistence.
sealed class ButtonMap {
 public readonly string SessionName;
 readonly Bind[] keys;
 public int Count {get{return keys.Length;}}
 public ButtonMap(string name,Bind[] ordered){
  if(!ValidName(name))throw new InvalidDataException("Unexpected session name.");
  if(ordered.Length==0||ordered.Select(b=>b.code).Distinct().Count()!=ordered.Length)throw new InvalidDataException("Check keybind list.");
  SessionName=name;keys=ordered.Select(b=>new Bind(b.code)).ToArray();
 }
 public string Shortcut(int i){return keys[i].Shortcut;}
 public static string PrivateRoot {get{return Path.Combine(Archive.Base,"Private button IDs");}}
 static bool ValidName(string name){return Regex.IsMatch(name,@"\ARaid-[0-9]{8}-[0-9]{6}-[A-Za-z0-9_-]{1,32}-[a-f0-9]{6}\z");}
 internal static string Location(string dir,string name){
  if(!ValidName(name))throw new InvalidDataException("Unexpected session name.");
  return Path.Combine(dir,name+".idmap");
 }
 public static string[] Saved(string dir){
  if(!Directory.Exists(dir))return new string[0];
  return Directory.GetFiles(dir,"Raid-*.idmap").Select(p=>Path.GetFileNameWithoutExtension(p))
    .Where(ValidName).OrderByDescending(s=>s,StringComparer.Ordinal).ToArray();
 }
 static byte[] Salt(string name){return Encoding.UTF8.GetBytes("SWTOR Raid Timing - keybind list v1 - "+name);}
 // Either the entire protected file is installed, or no new map is visible.
 public void Save(string dir){
  Directory.CreateDirectory(dir);
  var path=Location(dir,SessionName);
  var codes=keys.SelectMany(b=>BitConverter.GetBytes(b.code)).ToArray();
  var blob=ProtectedData.Protect(codes,Salt(SessionName),DataProtectionScope.CurrentUser);
  string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{
   using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))f.Write(blob,0,blob.Length);
   File.Move(tmp,path);
  }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 public static ButtonMap Load(string dir,string name){
  string path=Location(dir,name);
  var file=new FileInfo(path);
  if(!file.Exists||file.Length>32768||(file.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Invalid keybind list.");
  byte[] data=ProtectedData.Unprotect(File.ReadAllBytes(path),Salt(name),DataProtectionScope.CurrentUser);
  if(data.Length==0||data.Length%4!=0||data.Length>Bind.Allowed.Length*8*4)throw new InvalidDataException("Invalid keybind data.");
  return new ButtonMap(name,Enumerable.Range(0,data.Length/4).Select(i=>new Bind(BitConverter.ToInt32(data,4*i))).ToArray());
 }
}

sealed class ButtonMapView:Form {
 readonly Color dark=Color.FromArgb(14,24,38),card=Color.FromArgb(26,41,60),mint=Color.FromArgb(96,227,199),light=Color.FromArgb(232,240,250);
 readonly Button picker=new Button();
 readonly System.Collections.Generic.List<string> sessions=new System.Collections.Generic.List<string>();
 readonly Label note=new Label(),tally=new Label();
 readonly Button store=new Button();
 readonly TextBox search=new TextBox();
 readonly ListView table=new ListView();
 readonly ButtonMap recent;
 readonly string root;
 ButtonMap showing;
 string NameSelected;
 T Place<T>(T c,int x,int y,int w,int h) where T:Control {
  c.SetBounds(x,y,w,h);Controls.Add(c);return c;
 }
 Label Tagline(string value,int x,int y,int width){
  return Place(new Label{Text=value,ForeColor=mint,UseMnemonic=false,Font=new Font("Segoe UI",9,FontStyle.Bold)},x,y,width,22);
 }
 public ButtonMapView(ButtonMap last,string folder){
  recent=last;root=folder;StartPosition=FormStartPosition.CenterParent;
  Text="My button IDs   /   Private";FormBorderStyle=FormBorderStyle.FixedDialog;
  AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
  ClientSize=new Size(562,574);MaximizeBox=MinimizeBox=false;AutoScroll=true;
  Font=new Font("Segoe UI",10);BackColor=dark;ForeColor=light;
  Tagline("SESSION   /   MATCH THE ZIP NAME",20,16,500);
  picker.BackColor=card;picker.ForeColor=light;picker.FlatStyle=FlatStyle.Flat;
  picker.TextAlign=ContentAlignment.MiddleLeft;picker.Font=new Font("Segoe UI",9);
  picker.FlatAppearance.BorderSize=0;picker.UseMnemonic=false;picker.AutoEllipsis=true;
  Place(picker,20,38,522,32);
  picker.Click+=(sender,e)=>{
   var menu=new ContextMenuStrip();
   foreach(string item in sessions){
    var choice=(ToolStripMenuItem)menu.Items.Add(item,null,(s,args)=>{NameSelected=item;Choose();});
    choice.Checked=item==NameSelected;
   }
   menu.Closed+=(s,args)=>menu.Dispose();
   menu.Show(picker,0,picker.Height);
  };
  Tagline("FIND ID OR KEY",20,84,125);
  search.BackColor=card;search.ForeColor=light;search.BorderStyle=BorderStyle.FixedSingle;
  Place(search,145,80,239,28);
  tally.TextAlign=ContentAlignment.MiddleRight;Place(tally,389,79,153,27);
  table.View=View.Details;table.FullRowSelect=true;table.MultiSelect=false;
  table.HeaderStyle=ColumnHeaderStyle.Nonclickable;table.BorderStyle=BorderStyle.None;
  table.BackColor=card;table.ForeColor=light;table.HideSelection=false;
  table.Columns.Add("Button ID",145);table.Columns.Add("Approved keybind",342);
  Place(table,20,116,522,322);
  Place(note,20,452,520,51);note.UseMnemonic=false;
  store.FlatStyle=FlatStyle.Flat;store.BackColor=mint;store.ForeColor=dark;store.FlatAppearance.BorderSize=0;
  Place(store,20,513,233,39);
  var close=Place(new Button{Text="Close",BackColor=card,FlatStyle=FlatStyle.Flat,DialogResult=DialogResult.Cancel},398,513,144,39);
  close.FlatAppearance.BorderSize=0;CancelButton=close;
  search.TextChanged+=(s,e)=>Populate();store.Click+=(s,e)=>Manage();
  if(recent!=null)sessions.Add(recent.SessionName);
  foreach(string n in ButtonMap.Saved(root))if(!sessions.Contains(n))sessions.Add(n);
  NameSelected=sessions.FirstOrDefault();Choose();
  Shown+=(s,e)=>{Height=Math.Min(Height,Screen.FromControl(this).WorkingArea.Height-8);search.Focus();};
 }
 void Choose(){
  showing=null;search.Clear();string n=NameSelected;
  picker.Text=(n??"No private lists yet")+(sessions.Count>1?"    ▾":"");
  picker.Visible=n!=null;
  try{
   if(n!=null)showing=recent!=null&&n==recent.SessionName?recent:ButtonMap.Load(root,n);
  }catch(Exception){showing=null;}
  Populate();RefreshNote();
 }
 void RefreshNote(){
  bool saved=NameSelected!=null&&File.Exists(ButtonMap.Location(root,NameSelected));
  store.Visible=saved||showing!=null;
  store.Text=saved?"Delete saved copy…":"Save on this PC";
  store.BackColor=saved?card:mint;store.ForeColor=saved?light:dark;
  if(showing==null)note.Text=NameSelected==null?"No saved lists. Opt into combat keybinds for your next recording.":"Unable to open this list. Use the original Windows account on the recording PC.";
  else note.Text=saved?"Saved privately under your Windows account. Only this session uses these IDs. The list stays out of the ZIP.":"These IDs change every recording. Save before closing or starting again to keep this list privately. It stays out of the ZIP.";
 }
 void Populate(){
  string term=search.Text.Trim();
  table.BeginUpdate();
  try{
   table.Items.Clear();
   if(showing!=null)for(int i=0;i<showing.Count;i++){
    string id=Evidence.Slot(i),key=showing.Shortcut(i);
    if(id.IndexOf(term,StringComparison.OrdinalIgnoreCase)<0&&key.IndexOf(term,StringComparison.OrdinalIgnoreCase)<0)continue;
    var item=new ListViewItem(new[]{id,key});
    if(table.Items.Count%2!=0)item.BackColor=Color.FromArgb(31,50,71);
    table.Items.Add(item);
   }
   tally.Text=showing==null?"":table.Items.Count+" of "+showing.Count+" keybinds";
  }finally{table.EndUpdate();}
 }
 void Manage(){
  string n=NameSelected;if(n==null)return;
  try{
   string path=ButtonMap.Location(root,n);
   if(File.Exists(path)){
    if(MessageBox.Show(this,"Delete the saved keybind list for "+n+"?\n\nYour session and ZIP will stay in place.","Delete private copy",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
    File.Delete(path);
    if(recent==null||n!=recent.SessionName){
     sessions.Remove(n);
     NameSelected=sessions.FirstOrDefault();Choose();
    }
   }else if(showing!=null)showing.Save(root);
  }catch(Exception ex){MessageBox.Show(this,ex.Message,"Private button list",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
  RefreshNote();
 }
}
