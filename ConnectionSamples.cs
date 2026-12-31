using System;
using System.Collections.Generic;

namespace Next {
// Samples are the RTT of the path selected by Iroh. The lobby estimate and the
// standby route are not observations. Never bridge two paths in a jitter delta.
internal sealed class ConnectionSamples {
    internal int Count,Direct,Relay,Switches,PeakUs,LastUs=-1,JitterUs=-1;
    internal long SumUs,SumDelta;
    internal int Deltas;
    internal string LastPath;
    internal double AverageMs=>Count==0?0:SumUs/(1000.0*Count);
    internal double MeanJitterMs=>Deltas==0?0:SumDelta/(1000.0*Deltas);
    // QUIC reports cumulative packet counts, including transport traffic.
    // Keep at most five seconds. Never divide by the number of game inputs.
    struct Counters {
        internal long Ms,Sent,Lost,Changes;
        internal static long Number(Dictionary<string,object> ev,string key,long missing=-1){
            if(ev==null||!ev.TryGetValue(key,out var v))return missing;
            return v is long n?n:v is int i?i:-1;
        }
    }
    readonly Counters[] window=new Counters[132]; // fastest reporter runs every 40 ms
    int head,length;
    internal int LossPermille=-1;
    void ObserveLoss(Dictionary<string,object> ev,bool restart){
        LossPermille=-1;
        var now=new Counters {
            Ms=Counters.Number(ev,"elapsed_ms"),Sent=Counters.Number(ev,"quic_sent"),
            Lost=Counters.Number(ev,"quic_lost"),Changes=Counters.Number(ev,"changes",0)
        };
        if(now.Ms<0||now.Lost<0||now.Sent<now.Lost||now.Changes<0){length=0;return;}
        if(length>0){
            var prev=window[(head+length-1)%window.Length];
            if(restart||prev.Changes!=now.Changes||prev.Ms>now.Ms||now.Ms-prev.Ms>2500||
               prev.Sent>now.Sent||prev.Lost>now.Lost)length=0;
        }
        while(length>0&&(length==window.Length||now.Ms-window[head].Ms>5000)){
            head=(head+1)%window.Length;length--;
        }
        window[(head+length++)%window.Length]=now;
        var first=window[head];
        long sent=now.Sent-first.Sent,lost=now.Lost-first.Lost;
        // A loss can be reported late, including packets from before the window.
        // Leave an impossible or undersampled ratio unknown instead of clamping.
        if(now.Ms-first.Ms<1000||sent<32||lost>sent)return;
        LossPermille=(int)Math.Round(1000.0*lost/sent,MidpointRounding.AwayFromZero);
        if(lost>0&&LossPermille==0)LossPermille=1;
    }
    internal void Observe(string path,int us,Dictionary<string,object> ev=null){
        if(us<0||us>60000000||(path!="direct"&&path!="relay")){
            LastUs=JitterUs=LossPermille=-1;length=0;
            return;
        }
        bool changed=LastPath!=null&&LastPath!=path;
        ObserveLoss(ev,changed||LastUs<0);
        if(changed)Switches++;
        if(LastUs>=0&&!changed){
            int d=Math.Abs(LastUs-us);
            Deltas++;SumDelta+=d;
            // Smooth the live graph only. Keep the report's arithmetic mean.
            JitterUs=JitterUs<0?d:JitterUs+(d-JitterUs)/8;
        }else JitterUs=-1;
        LastPath=path;LastUs=us;Count++;
        if(path=="direct")Direct++;else Relay++;
        PeakUs=Math.Max(PeakUs,us);SumUs+=us;
    }
}
}
