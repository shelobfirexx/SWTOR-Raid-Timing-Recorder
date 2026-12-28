// Optional offline replay of a single-owner, single-file pilot ZIP.
// The test log contains only an artificial owner and nonidentifying event IDs.
// No keyboard, process or focus API is used. Arrival groups come from batches.csv.
using System;
using System.IO;
using System.IO.Compression;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

static class ReplayPulls {
 static StreamReader Open(ZipArchive z,string name){
  return new StreamReader(z.GetEntry(name).Open(),Encoding.UTF8,true);
 }
 static string Clean(string line,string source){
  string[] row=line.Split(new[]{"] ["},5,StringSplitOptions.None);
  if(row.Length!=5||!row[1].StartsWith("@")||row[1].Split('|')[0].Split('#').Last()!=source)return "";
  string ev=row[4].Split(']')[0];
  if(!Regex.IsMatch(ev,@"\{836045448(945489|945490|953664|953665|945479)\}"))return "";
  if(!Regex.IsMatch(row[0],@"^\[\d\d:\d\d:\d\d\.\d\d\d$"))throw new InvalidDataException("timestamp");
  return row[0]+"] [@Owner#123|(1,2,3)] [] [Action {4096}] ["+Regex.Replace(ev,@"[^0-9 \{\}/:]","X")+"]\r\n";
 }
 public static void Run(string path,string root){
  var dir=Directory.CreateDirectory(Path.Combine(root,"fixtures")).FullName;
  var fake=Path.Combine(dir,"combat_2026-12-26_19_00_00_123456.txt");
  File.WriteAllText(fake,"[19:00:00.000] [@Owner#123|(1,2,3)] [] [] [AreaEntered {836045448953664}: Area {156}]\r\n");
  var input=new CombatInput(new[]{new Bind(392)},()=>false,()=>DateTime.MaxValue);
  input.Change(1,"500");input.ProcessId(123);
  int enters=0,exits=0,actions=0,index=0,windows=0;
  bool active=false;
  using(var z=ZipFile.OpenRead(path))
  using(var identities=Open(z,"characters.csv"))
  using(var batch=Open(z,"batches.csv"))
  using(var lines=Open(z,z.Entries.Single(e=>e.FullName.StartsWith("combat/")&&e.FullName.EndsWith(".txt")).FullName))
  using(var parser=new RaidLogs(dir,root)){
   parser.buttons=input;
   identities.ReadLine();string source=identities.ReadLine().Split(',')[3];
   if(!Regex.IsMatch(source,@"^\d+$"))throw new InvalidDataException("Owner ID required");
   batch.ReadLine();string b;
   while((b=batch.ReadLine())!=null){
    if(b.Trim()=="")continue;
    var cells=b.Split(',');
    int n=int.Parse(cells[6]);
    if(int.Parse(cells[5])!=index+1)throw new InvalidDataException("Discontinuous batch");
    var add=new StringBuilder();
    for(int j=0;j<n;j++){
     string row=Clean(lines.ReadLine(),source);index++;
     if(row=="")continue;
     if(row.Contains("{836045448945489}")){active=true;enters++;}
     if(row.Contains("{836045448945490}")){active=false;exits++;}
     if(active&&row.Contains("{836045448945479}"))actions++;
     add.Append(row);
    }
    if(add.Length==0)continue;
    File.AppendAllText(fake,add.ToString());
    // The source clock's local wall time should align with the local log.
    var seen=DateTime.SpecifyKind(DateTimeOffset.Parse(cells[0],Csv.Inv).DateTime,DateTimeKind.Local).ToUniversalTime();
    parser.Poll(new Clock{q=Clock.Now,utc=seen},false);
    if(input.Step(new Clock{q=Clock.Now,utc=seen},id=>true,k=>false)){
     if(!active)throw new Exception("Outside combat");
     windows++;
    }
   }
   if(active||lines.ReadLine()!=null||enters!=exits)throw new InvalidDataException("Expected complete closed combats");
  }
  int observed=input.fights.Sum(f=>f.acts.Count);
  Console.WriteLine("Entries {0}, exits {1}, owner actions {2}, parser associated {3}, batches eligible under simulated focus {4}",enters,exits,actions,observed,windows);
  if(enters==0||input.fights.Count!=enters||observed!=actions||windows==0||input.Count!=0)throw new Exception("Combat boundary regression");
 }
}
