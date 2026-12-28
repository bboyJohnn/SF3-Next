using System;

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
    internal void Observe(string path,int us){
        if(us<0||us>60000000||(path!="direct"&&path!="relay")){
            LastUs=JitterUs=-1;
            return;
        }
        bool changed=LastPath!=null&&LastPath!=path;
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
