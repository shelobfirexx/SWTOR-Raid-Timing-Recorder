using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

// State transitions contain no key codes, coordinates, text or window names.
// Worker heartbeat uses Interlocked. The UI owns workerNotified. Other state uses gate.
enum NoticeMode { Quiet, Normal, Silent }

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
  chatPause=value&&cause=="chat_guard_pause";pauseNotified=false;pauseFight=null;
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
   case "paused":return hotkey?"After chat closes press Ctrl+Alt+F10 or use Resume keybinds.":"After chat closes choose Resume keybinds in the tray or recorder.";
   case "sampler_failed":case "sampler_stalled":return "Save this recording and start a new one. Check your keybind selection.";
   case "no_combat_gate":return "Owner actions detected outside capture. Check the log and the next pull.";
   case "no_presses":return "Actions continue without approved presses. Check your selected keybinds.";
   case "no_coverage":return "Check game focus, combat logging and your keybind selection.";
   case "stale_log":return "No recent combat rows. Check the game log if you are still fighting.";
   default:return "";
  }
 }
 // Delivery never suppresses status or exported evidence.
 bool chatPause,pauseNotified,workerNotified,logNotified,pressNotified;
 Fight pauseFight,logFight,pressFight;
 long pauseStart,focusReturnedAt;
 bool away;
 internal bool Notify(NoticeMode mode,string alert,bool foreground,DateTime now,long q){
  if(mode==NoticeMode.Silent)return false;
  // A stalled worker can hold gate. Do not block the UI to report it.
  if(alert=="sampler_failed"||alert=="sampler_stalled"){
   if(!foreground||workerNotified)return false;
   workerNotified=true;return true;
  }
  workerNotified=false;
  if(!Monitor.TryEnter(gate,10))return false;
  try{
   if(current!=logFight||(now-lastReceipt).TotalSeconds<=8){logNotified=false;logFight=current;}
   if(current!=pressFight||quietActions==0){pressNotified=false;pressFight=current;}
   bool live=current!=null&&foreground&&(now-lastReceipt).TotalSeconds<=8;
   if(!live||!pause||!chatPause)pauseFight=null;
   if(!foreground){away=true;return false;}
   if(away){focusReturnedAt=q;away=false;}
   if(current==null)return false;
   if(alert=="stale_log"&&stale&&!logNotified){logNotified=true;return true;}
   if(mode!=NoticeMode.Normal||!live)return false;
   if(alert=="paused"&&pause&&chatPause&&!pauseNotified){
    if(current!=pauseFight){pauseFight=current;pauseStart=q;}
    if(q-pauseStart<15*Stopwatch.Frequency||current.acts.Count==0||
       (now-current.acts[current.acts.Count-1].seen).TotalSeconds>8)return false;
    pauseNotified=true;return true;
   }
   if(alert=="no_presses"&&active!=null&&!pressNotified&&
      (focusReturnedAt==0||q-focusReturnedAt>=15*Stopwatch.Frequency)){
    pressNotified=true;return true;
   }
   return false;
  }finally{Monitor.Exit(gate);}
 }
 void SaveStatus(string path){
  if(failed)State(DateTime.UtcNow,"sampler_failed");
  State(DateTime.UtcNow,pause?"ended_paused":"ended");
  using(var w=Csv.Open(path,"shortcut_status.csv","utc,setup,fight,state"))
   foreach(string line in changes)w.WriteLine(line);
 }
}
