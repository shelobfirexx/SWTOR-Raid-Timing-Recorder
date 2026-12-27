using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

// State transitions contain no key codes, coordinates, text or window names.
// All fields other than the worker heartbeat are protected by CombatInput.gate.
sealed partial class CombatInput {
 internal readonly InputClock alignment=new InputClock();
 readonly List<string> changes=new List<string>();
 string lastState="",lastAlert="";
 bool stale;
 long beat;
 DateTime lastOwner,firstQuiet,lastReceipt;
 int quietActions;
 internal int PausedActions,PauseCount,Warnings;
 void State(DateTime t,string value){
  if(value==lastState)return;
  if(value=="stale_log")stale=true;
  else if(!value.StartsWith("warning_"))stale=false;
  lastState=value;
  changes.Add(t.ToString("yyyy-MM-ddTHH:mm:ss.ffffffZ",Csv.Inv)+","+plan+","+(current==null?"":current.number.ToString(Csv.Inv))+","+value);
 }
 void QuietReset(){quietActions=0;firstQuiet=DateTime.MinValue;}
 void OwnerAction(DateTime seen){
  if(pause){PausedActions++;return;}
  if(quietActions==0||(seen-lastOwner).TotalSeconds>12){firstQuiet=seen;quietActions=0;}
  lastOwner=seen;quietActions++;
 }
 void SetPause(bool value,DateTime now,string cause){
  if(pause==value)return;
  pause=value;active=null;QuietReset();
  if(pause)PauseCount++;
  status=pause?"Paused • resume after typing":"Waiting for combat";
  State(now,value?cause:"resumed");
 }
 internal string Health(DateTime now,long q){
  if(finish||stopped())return "";
  long tick=Interlocked.Read(ref beat);
  if(failed)return "sampler_failed";
  if(worker!=null&&(!worker.IsAlive||(tick!=0&&q-tick>3*Stopwatch.Frequency)))return "sampler_stalled";
  if(!Monitor.TryEnter(gate,10))return lastAlert;
  try{
   string next="";
   if(pause)next="paused";
   else if(quietActions>=4&&(now-firstQuiet).TotalSeconds>=15&&(now-lastOwner).TotalSeconds<=12){
    next=current==null?"no_combat_gate":active==null?"no_coverage":"no_presses";
   }else if(current!=null&&stale&&(now-lastReceipt).TotalSeconds>12)next="stale_log";
   if(next!=lastAlert){
    if(next!=""){Warnings++;State(now,"warning_"+next);}
    else State(now,"warning_cleared");
    lastAlert=next;
   }
   return next;
  }finally{Monitor.Exit(gate);}
 }
 internal static string Advice(string alert,bool hotkey){
  switch(alert){
   case "paused":return hotkey?"After chat closes press Ctrl+Alt+F10 or use Resume shortcuts.":"After chat closes choose Resume shortcuts in the tray or recorder.";
   case "sampler_failed":case "sampler_stalled":return "Save this recording and start a new one. Check your shortcut selection.";
   case "no_combat_gate":return "Owner actions detected outside capture. Check the log and the next pull.";
   case "no_presses":return "Actions continue without approved presses. Check your selected shortcuts.";
   case "no_coverage":return "Check game focus, combat logging and your shortcut selection.";
   case "stale_log":return "No recent combat rows. Check the game log if you are still fighting.";
   default:return "";
  }
 }
 internal static bool Notify(string alert,string previous,long now,long due){
  return alert!=""&&(alert!=previous||now>=due);
 }
 void SaveStatus(string path){
  if(failed)State(DateTime.UtcNow,"sampler_failed");
  State(DateTime.UtcNow,pause?"ended_paused":"ended");
  using(var w=Csv.Open(path,"shortcut_status.csv","utc,setup,fight,state"))
   foreach(string line in changes)w.WriteLine(line);
 }
}
