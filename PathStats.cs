using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Diagnostics;
using System.IO;
using System.Linq;

class PathStats {
    [DllImport("iphlpapi.dll")] static extern uint GetExtendedTcpTable(IntPtr buffer, ref int size, bool sort, int family, int kind, int reserved);
    [DllImport("iphlpapi.dll")] static extern uint GetPerTcpConnectionEStats(byte[] row,int type,[Out]byte[] rw,int ver,int size,IntPtr ros,int v2,int s2,[Out]uint[] rod,int v3,int s3);
    [DllImport("iphlpapi.dll")] static extern uint GetPerTcp6ConnectionEStats(byte[] row,int type,[Out]byte[] rw,int ver,int size,IntPtr ros,int v2,int s2,[Out]uint[] rod,int v3,int s3);
    [DllImport("iphlpapi.dll")] static extern uint SetPerTcpConnectionEStats(byte[] row,int type,byte[] rw,int v,int size,int off);
    [DllImport("iphlpapi.dll")] static extern uint SetPerTcp6ConnectionEStats(byte[] row,int type,byte[] rw,int v,int size,int off);
    public static Dictionary<string,byte[]> Rows(int pid) {
        var dict=new Dictionary<string,byte[]>();
        foreach(int af in new int[]{2,23}) {
            int size=0;uint err=GetExtendedTcpTable(IntPtr.Zero,ref size,false,af,5,0);
            if(err==50||size==0)continue;
            for(int tries=0;tries<3;tries++){
                IntPtr buf=Marshal.AllocHGlobal(size);
                try{
                    err=GetExtendedTcpTable(buf,ref size,false,af,5,0);
                    if(err==122)continue;
                    if(err!=0)throw new IOException("TCP table error "+err);
                    int step=af==2?24:56, count=Marshal.ReadInt32(buf);
                    for(int i=0;i<count;i++){
                        int s=4+i*step;
                        if(Marshal.ReadInt32(buf,s+step-4)!=pid||Marshal.ReadInt32(buf,s+(af==2?0:48))!=5)continue;
                        byte[] b=new byte[step-4];
                        if(af==2)Marshal.Copy(IntPtr.Add(buf,s),b,0,20);
                        else {b[0]=5;Marshal.Copy(IntPtr.Add(buf,s),b,4,48);}
                        dict[Convert.ToBase64String(b)]=b;
                    }
                    break;
                }finally{Marshal.FreeHGlobal(buf);}
            }
        }
        return dict;
    }
    public readonly byte[] row;public readonly int id;
    bool own=false,init=false;uint lastN,lastSum,lastRetrans,prev;
    public uint recent;public string status="waiting";public long stamp;public string reading="";public uint rate;
    public PathStats(int n,byte[] r){row=r;id=n;}
    uint Set(byte val){return row.Length==20?SetPerTcpConnectionEStats(row,3,new byte[]{val},0,1,0):SetPerTcp6ConnectionEStats(row,3,new byte[]{val},0,1,0);}
    uint Get(byte[] rw,uint[] rod){
        int n=rod==null?0:160;
        return row.Length==20?GetPerTcpConnectionEStats(row,3,rw,0,1,IntPtr.Zero,0,0,rod,0,n):GetPerTcp6ConnectionEStats(row,3,rw,0,1,IntPtr.Zero,0,0,rod,0,n);
    }
    public void Close(){if(own)Set(0);}
    public string Read(){
        recent=0;byte[] rw=new byte[1];uint[] v=new uint[40];uint err=Get(rw,null);
        if(err==0&&rw[0]==0) {
            err=Set(1);if(err==0){own=true;init=false;}
        }
        if(err==0)err=Get(rw,v);
        if(err!=0||rw[0]==0){
            status=err==5?"access_denied":"estats_error_"+err;
            return status+",,,,,,,,";
        }
        return Format(v);
    }
    public string Format(uint[] v){
        uint n=v[32],rtt=v[26],sm=v[27],varMs=v[28],sum=v[31],re=v[5];
        bool first=!init||n<lastN;
        if(first){stamp=0;reading="";rate=0;}
        uint d=first?0:n-lastN;
        bool fresh=d>0&&rtt!=uint.MaxValue&&rtt<60000;
        status=first?"baseline":d==0?"no_update":fresh?"ok":"invalid";
        string delta="",avg="",ret=first?"":unchecked(re-lastRetrans).ToString();
        if(fresh){
            if(stamp!=0 && Clock.Now-stamp<=Stopwatch.Frequency*3)delta=Math.Abs((long)rtt-prev).ToString();
            stamp=Stopwatch.GetTimestamp();prev=rtt;avg=(unchecked(sum-lastSum)/(double)d).ToString("F3",CultureInfo.InvariantCulture);
            reading=rtt+" ms  /  "+(delta==""?"—":delta+" ms");
        }
        init=true;lastN=n;lastSum=sum;lastRetrans=re;recent=d;
        return string.Join(",",status,n,d,fresh?rtt.ToString():"",fresh?sm.ToString():"",fresh?varMs.ToString():"",delta,avg,ret);
    }
}
