using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Threading;
using System.Text;
using System.Security.Cryptography;

class Clock {
    [DllImport("kernel32.dll")] static extern void GetSystemTimePreciseAsFileTime(out long ft);
    public static long Now {get{return Stopwatch.GetTimestamp();}}
    public long q;public DateTime utc;
    public Clock(){
        long f;long before=Now;GetSystemTimePreciseAsFileTime(out f);q=before+(Now-before)/2;utc=DateTime.FromFileTimeUtc(f);
    }
    public DateTime At(long t){return utc.AddTicks((long)((t-q)*(10000000.0/Stopwatch.Frequency)));}
    public string Mark(long t){
        return At(t).ToLocalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.ffffffzzz",CultureInfo.InvariantCulture)+","+t;
    }
}
class Frames {
    Dictionary<string,int> chains=new Dictionary<string,int>();
    int q=-1,ms=-1,id=-1,chain=-1;
    public string error="";
    public string Parse(string line,Clock clock,int pid,out double interval){
        interval=0;
        string[] c=line.Trim().Split(',');
        if(c.Length<3)return null;
        if(line.IndexOf("msBetweenPresents",StringComparison.OrdinalIgnoreCase)>=0){
            q=Array.IndexOf(c,"TimeInQPC");if(q<0)q=Array.IndexOf(c,"QPCTime");ms=Array.FindIndex(c,x=>x.Equals("MsBetweenPresents",StringComparison.OrdinalIgnoreCase));id=Array.IndexOf(c,"ProcessID");chain=Array.IndexOf(c,"SwapChainAddress");
            error=q<0||id<0||ms<0?"Unrecognized PresentMon header":"";
            return null;
        }
        if(q<0||id<0||ms<0||c.Length<=Math.Max(Math.Max(q,id),Math.Max(ms,chain))||c[id]!=pid.ToString())return null;
        long tick;
        if(!long.TryParse(c[q],out tick)||Math.Abs((tick-(double)clock.q)/Stopwatch.Frequency)>120){error="Frame clock outside expected range";return null;}
        if(!double.TryParse(c[ms],NumberStyles.Float,CultureInfo.InvariantCulture,out interval)||interval<=0||double.IsInfinity(interval)||double.IsNaN(interval))return null;
        error="";
        string key=chain<0?"":c[chain];if(!chains.ContainsKey(key))chains[key]=chains.Count+1;
        return clock.Mark(tick)+","+chains[key]+","+interval.ToString("F4",CultureInfo.InvariantCulture);
    }
}
class Capture:IDisposable {
    public string dir;
    readonly int pid; readonly bool useFrames;
    Dictionary<string,PathStats> sockets=new Dictionary<string,PathStats>();
    int serial; int cycles;
    readonly string name="SWTOR_Timing_"+Guid.NewGuid().ToString("N");
    string tool;Process pm;DateTime retry;FileStream guard;
    StreamWriter net,frames,state,diag;
    object gate=new object();
    volatile Clock clock=new Clock();
    Frames decoder=new Frames();
    long count;long prevCount;long lastFrame;double duration;
    string err="";public string frameText="Waiting for frames",netText="Waiting for TCP samples";
    public long FrameCount{get{return Interlocked.Read(ref count);}}
    public int Samples; public volatile string tcpError="";
    public string failure="";
    public Capture(int process,string output,bool wantFrames){
        pid=process;useFrames=wantFrames;
        dir=output;
        if(dir!=null)Directory.CreateDirectory(dir);
        try {
            net=Open("network.csv","local_time,qpc,connection,ip_version,status,rtt_count,new_rtts,sample_ms,smoothed_ms,windows_rttvar_ms,jitter_ms,interval_mean_ms,retransmitted_packets_delta");
            frames=Open("frames.csv","local_time,qpc,swap_chain,ms_between_presents");

            state=Open("clock.csv","local_time,qpc,frequency_hz,connections,frame_rows");
            diag=Open("diagnostics.txt","SWTOR Raid Timing 1.6.4  |  PresentMon 2.6.1  |  PID "+pid);
            diag.AutoFlush=true;
        }catch{Dispose();throw;}
    }
    StreamWriter Open(string file,string head){
        if(dir==null)return new StreamWriter(Stream.Null);
        var w=new StreamWriter(new FileStream(Path.Combine(dir,file),FileMode.CreateNew,FileAccess.Write,FileShare.Read),new UTF8Encoding(false));w.WriteLine(head);w.Flush();return w;
    }
    void Note(string s){lock(gate){if(diag!=null)diag.WriteLine(DateTime.Now.ToString("O")+" "+s);}}
    public static string Extract(){
        string path=Path.Combine(Path.GetTempPath(),"SWTOR-PresentMon-"+Guid.NewGuid().ToString("N")+".exe");
        using(var res=typeof(Capture).Assembly.GetManifestResourceStream("pm"))
        using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){res.CopyTo(f);}
        return path;
    }
    public static FileStream Check(string path){
        var file=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        using(var sha=SHA256.Create()){
            if(BitConverter.ToString(sha.ComputeHash(file)).Replace("-","")!="809C339627136CB618B1C702A330045614D90BED42A9A4C74F0D817D8142845A"){file.Dispose();throw new IOException("PresentMon integrity check failed");}
        }
        return file;
    }
    ProcessStartInfo StartInfo(string args){
        return new ProcessStartInfo(tool,args){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Environment.SystemDirectory,RedirectStandardOutput=true,RedirectStandardError=true};
    }
    void Monitor(){
        if(pm!=null&&!pm.HasExited)return;
        if(pm!=null){pm.WaitForExit();err="PresentMon exited ("+pm.ExitCode+")";Note(err);pm.Dispose();pm=null;retry=DateTime.UtcNow.AddSeconds(20);}
        if(DateTime.UtcNow<retry)return;
        try{
            if(tool==null)tool=Extract();
            if(guard==null)guard=Check(tool);
            decoder=new Frames();err="";
            var process= new Process{StartInfo=StartInfo("--session_name "+name+" --process_id "+pid+" --v1_metrics --qpc_time --output_stdout --no_console_stats --no_track_gpu --no_track_display --no_track_input --terminate_on_proc_exit")};
            process.ErrorDataReceived+=(s,e)=>{if(e.Data!=null)try{Note("Frame helper reported a diagnostic");}catch(Exception ex){failure=ex.Message;}};
            process.OutputDataReceived+=(s,e)=>{
                if(e.Data==null)return;
                try{
                    double ms;string line=decoder.Parse(e.Data,clock,pid,out ms);
                    if(line!=null)lock(gate){if(frames!=null){frames.WriteLine(line);count++;duration+=ms;lastFrame=Clock.Now;}}
                }catch(Exception ex){failure=ex.Message;}
            };
            process.Start();pm=process;pm.BeginOutputReadLine();pm.BeginErrorReadLine();Note("PresentMon started");
        }catch(Exception e){err="Frame helper unavailable";Note(e.GetType().Name);retry=DateTime.UtcNow.AddSeconds(30);}
    }
    public void Tick(){
        if(failure!="")throw new IOException(failure);
        if(cycles%5==0){
            clock=new Clock();
            if(useFrames)Monitor();
            try{
            var rows=PathStats.Rows(pid);tcpError="";
            foreach(string key in sockets.Keys.ToArray())if(!rows.ContainsKey(key))sockets.Remove(key);
            foreach(var pair in rows)if(!sockets.ContainsKey(pair.Key))sockets.Add(pair.Key,new PathStats(++serial,pair.Value));
            }catch(Exception e){tcpError="TCP unavailable";Note(e.GetType().Name);}

        }
        foreach(var s in sockets.Values){
            string data=s.Read();if(s.status=="ok")Samples++;
            net.WriteLine(clock.Mark(Clock.Now)+","+s.id+","+(s.row.Length==20?4:6)+","+data);
            s.rate=(uint)Math.Min(100000,s.rate*0.85+s.recent*100);
        }
        var active=sockets.Values.Where(x=>x.stamp!=0&&Clock.Now-x.stamp<3*Stopwatch.Frequency).OrderByDescending(x=>x.rate).FirstOrDefault();
        netText=tcpError!=""?tcpError:active!=null?"Flow "+active.id+"   ·   "+active.reading:sockets.Count==0?"Waiting for game TCP":"No fresh RTT  ·  "+sockets.Values.First().status;
        if(cycles++%5==0){
            lock(gate){
                state.WriteLine(clock.Mark(clock.q)+","+Stopwatch.Frequency+","+sockets.Count+","+count);
                frameText=!useFrames?"Disabled":err!=""?err:decoder.error!=""?decoder.error:(lastFrame==0||Clock.Now-lastFrame>Stopwatch.Frequency*4)?"No recent frames":(count>prevCount?(duration/(count-prevCount)).ToString("F2")+" ms avg":"Buffering")+"   ·   "+count.ToString("N0")+" recorded";
                prevCount=count;duration=0;frames.Flush();
            }
            net.Flush();state.Flush();
            if(dir!=null&&new DriveInfo(Path.GetPathRoot(dir)).AvailableFreeSpace<512L*1024*1024)throw new IOException("Less than 512 MB free. Capture stopped.");
        }
    }
    public void Dispose(){
        foreach(var s in sockets.Values)try{s.Close();}catch{}
        if(pm!=null)try{
            if(!pm.HasExited){
                using(var stop=Process.Start(StartInfo("--session_name "+name+" --terminate_existing_session"))){stop.WaitForExit(2000);}
                if(!pm.WaitForExit(2500))pm.Kill();
            }
            pm.WaitForExit();pm.Dispose();
        }catch{try{pm.Kill();}catch{}}
        if(guard!=null)guard.Dispose();
        if(tool!=null)try{File.Delete(tool);}catch{}
        lock(gate){
            foreach(var w in new[]{net,frames,state,diag})if(w!=null)try{w.Dispose();}catch{}
            frames=null;diag=null;
        }
    }
}

