using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace Next {
// The peer is untrusted. A disagreement is diagnostic information only. It
// never changes the confirmed result, disconnect state, input, rating or score.
internal sealed class MatchCheckpoints {
    const int Capacity=48;
    readonly int[] ours=new int[Capacity], theirs=new int[Capacity];
    readonly uint[] local=new uint[Capacity], remote=new uint[Capacity];
    internal int LocalFrame,PeerFrame,Compared,Mismatches,FirstMismatch,LastComparison;
    // Allow delayed or skipped intervals. Missing samples are not disagreements.
    internal bool Interrupted=>Compared>0&&LocalFrame-LastComparison>=600;
    internal bool Add(bool mine,int frame,uint value) {
        if(frame<=0||frame>432000||frame%60!=0||frame<=(mine?LocalFrame:PeerFrame))return false;
        int slot=frame/60%Capacity;
        if(mine){LocalFrame=ours[slot]=frame;local[slot]=value;}
        else{PeerFrame=theirs[slot]=frame;remote[slot]=value;}
        if(ours[slot]==frame&&theirs[slot]==frame){
            Compared++;LastComparison=frame;
            if(local[slot]!=remote[slot]){
                Mismatches++;
                if(FirstMismatch==0)FirstMismatch=frame;
            }
        }
        return true;
    }
    internal void Receive(Dictionary<string,object> payload){
        if(!payload.TryGetValue("frame",out var f)||!(f is int frame)||!payload.TryGetValue("hash",out var h))return;
        if(h is int small&&small>=0)Add(false,frame,(uint)small);
        else if(h is long big&&big>=0&&big<=uint.MaxValue)Add(false,frame,(uint)big);
    }
}

// Explicit allow list only. No raw logs, identifiers, address, path, text
// from the other player, ROM, input history or state digests are serialized.
internal sealed class MatchHealth {
    internal readonly MatchCheckpoints Sync=new MatchCheckpoints();
    internal readonly ConnectionSamples Samples=new ConnectionSamples();
    internal int PeakRollback,Delay;
    internal bool Failed,RematchTimeout;
    internal string Summary {
        get{
            var s=Samples;
            string ms=Lang.Get(" мс");
            string route=s.Direct>0&&s.Relay>0?"P2P + Relay":s.Direct>0?"P2P":s.Relay>0?"Relay":"—";
            string rtt=s.Count>0?s.AverageMs.ToString("0.0")+ms:"—";
            string jitter=s.Deltas>0?s.MeanJitterMs.ToString("0.0")+ms:"—";
            string status=Sync.Mismatches>0?Lang.Get("Расхождения")+" "+Sync.Mismatches:
                Sync.Compared>0?Lang.Get("Совпадения")+" "+Sync.Compared:Lang.Get("Нет данных для сверки");
            if(Sync.Interrupted)status+="  ·  "+Lang.Get("Сверка прервалась");
            return route+"   ·   "+Lang.Get("Средний пинг")+" "+rtt+"\n"+
                Lang.Get("Джиттер")+" "+jitter+"   ·   RB max "+PeakRollback+"\n"+status;
        }
    }
    internal string Json(){
        var s=Samples;
        return new JavaScriptSerializer().Serialize(new {
            format=1,client=typeof(MatchHealth).Assembly.GetName().Version.ToString(3),
            directSamples=s.Direct,relaySamples=s.Relay,pathChanges=s.Switches,
            meanRttMs=s.Count>0?(double?)Math.Round(s.AverageMs,3):null,
            peakRttMs=s.Count>0?(double?)(s.PeakUs/1000.0):null,
            meanAbsRttDeltaMs=s.Deltas>0?(double?)Math.Round(s.MeanJitterMs,3):null,
            peakRollbackFrames=PeakRollback,delayFrames=Delay,
            compared=Sync.Compared,mismatches=Sync.Mismatches,comparisonInterrupted=Sync.Interrupted,
            firstMismatchFrame=Sync.FirstMismatch>0?(int?)Sync.FirstMismatch:null,
            rematchTimeout=RematchTimeout,sessionError=Failed
        })+Environment.NewLine;
    }
    internal void RecordMismatch(int account){
        if(Sync.Mismatches==0||account<1||account>9)return;
        // Keep only the most recent report for each local slot.
        try{
            var dir=Path.Combine(Session.Local,"client","diagnostics");
            if((Directory.CreateDirectory(dir).Attributes&FileAttributes.ReparsePoint)!=0)return;
            var dest=Path.Combine(dir,"last-desync-"+account+".json");
            if(File.Exists(dest)&&(File.GetAttributes(dest)&FileAttributes.ReparsePoint)!=0)return;
            var tmp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".tmp");
            try{
                using(var fs=File.Open(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var writer=new StreamWriter(fs,new UTF8Encoding(false)))writer.Write(Json());
                if(File.Exists(dest))File.Replace(tmp,dest,null);else File.Move(tmp,dest);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }catch(Exception e)when(e is IOException||e is UnauthorizedAccessException||e is System.Security.SecurityException){}
    }
}
internal sealed partial class Shell {
    MatchHealth lastHealth;
    bool healthDismissed;
    void InitHealth(){
        On("HealthClose",()=>{healthDismissed=true;See("MatchHealth",false);});
        On("SaveHealth",SaveHealthReport);
        On("SaveLastHealth",SaveHealthReport);
    }
    void ShowHealth(){
        bool have=lastHealth!=null;
        See("MatchHealth",have&&!healthDismissed&&current==null&&offer==null&&hall?.watch==null);
        See("LastHealth",have);
        if(!have)return;
        var summary=lastHealth.Summary;
        foreach(var name in new[]{"LastQuality","MatchQuality"}){
            var field=T(name);
            field.Text=summary;
            field.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty,
                lastHealth.Sync.Mismatches>0?"PaletteMenu":"PaletteText");
        }
    }
    void CompleteHealth(Session ended){
        if(!ended.Online||(ended.Health.Samples.Count==0&&ended.Health.Sync.Compared==0))return;
        lastHealth=ended.Health;
        lastHealth.Failed=ended.Failed;
        if(Normal)lastHealth.RecordMismatch(account);
        healthDismissed=false;
        ShowHealth();
    }
    void SaveHealthReport(){
        var summary=lastHealth;
        if(summary==null||!Normal)return;
        try{
            var picker=new Microsoft.Win32.SaveFileDialog{
                Title=Lang.Get("Сохранить отчёт без личных данных"),DefaultExt=".json",AddExtension=true,
                Filter="JSON (*.json)|*.json",FileName="SF3-Next-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".json",
                OverwritePrompt=true};
            if(picker.ShowDialog(this)!=true)return;
            if(!string.Equals(Path.GetExtension(picker.FileName),".json",StringComparison.OrdinalIgnoreCase))
                throw new IOException();
            using(var output=picker.OpenFile())
            using(var writer=new StreamWriter(output,new UTF8Encoding(false)))writer.Write(summary.Json());
            MessageBox.Show(this,Lang.Get("Отчёт сохранён. Отправьте его разработчику, если хотите сообщить о проблеме."),"SF3 Next");
        }catch(Exception e)when(e is IOException||e is UnauthorizedAccessException||e is ArgumentException||e is InvalidOperationException||e is System.Security.SecurityException||e is System.Runtime.InteropServices.COMException){
            MessageBox.Show(this,Lang.Get("Не удалось сохранить отчёт."),"SF3 Next");
        }
    }
    void CheckHealth(){
        // Hold one write while newer samples and control commands arrive.
        var started=new System.Threading.ManualResetEventSlim();
        var resume=new System.Threading.ManualResetEventSlim();
        var done=new System.Threading.ManualResetEventSlim();
        var sequence=new List<byte>();
        var writer=new PeerWriter(bytes=>{
            if(bytes[0]==1){started.Set();resume.Wait(5000);}
            sequence.Add(bytes[0]);if(bytes[0]==3)done.Set();
        });
        writer.Post(new byte[]{1});
        if(!started.Wait(3000))throw new InvalidDataException("Peer writer not scheduled");
        writer.Post(new byte[]{2},sample:true);
        writer.Post(new byte[]{3},sample:true);
        writer.Post(new byte[]{4});
        resume.Set();
        if(!done.Wait(3000)||string.Join(",",sequence)!="1,4,3")
            throw new InvalidDataException("Peer control priority");
        var snapshot=new MatchHealth();
        var sync=snapshot.Sync;
        sync.Add(true,60,1);sync.Add(false,60,1);
        sync.Add(true,120,2);sync.Add(true,180,3);
        sync.Add(false,180,4);sync.Add(false,180,3);
        sync.Add(true,240,uint.MaxValue);
        sync.Receive(new Dictionary<string,object>{{"frame",240},{"hash",4294967295L}});
        sync.Add(false,300,0);sync.Add(true,300,10);
        sync.Receive(new Dictionary<string,object>{{"frame",360},{"hash","secret"}});
        if(sync.Compared!=4||sync.Mismatches!=2||sync.FirstMismatch!=180||sync.PeerFrame!=300||
           sync.Add(true,5,0)||sync.Add(false,60,0)||sync.Add(true,432060,0))
            throw new InvalidDataException("Checkpoint order or duplicate");
        var missing=new MatchCheckpoints();
        missing.Add(true,60,10);missing.Add(true,2940,10);missing.Add(false,60,123);
        if(missing.Compared!=0||missing.Mismatches!=0)throw new InvalidDataException("Missing checkpoint");
        snapshot.Samples.Observe("relay",62000);snapshot.Samples.Observe("relay",69000);
        snapshot.Samples.Observe("direct",35200);snapshot.Samples.Observe("direct",33300);
        var data=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(snapshot.Json());
        var fields=new HashSet<string>(new[]{"format","client","directSamples","relaySamples","pathChanges",
            "meanRttMs","peakRttMs","meanAbsRttDeltaMs","peakRollbackFrames","delayFrames","compared",
            "mismatches","comparisonInterrupted","firstMismatchFrame","rematchTimeout","sessionError"});
        if(!fields.SetEquals(data.Keys)||(int)data["mismatches"]!=2||
           (int)data["pathChanges"]!=1||(int)data["firstMismatchFrame"]!=180)
            throw new InvalidDataException("Report fields");
        sync.Add(true,900,20);
        if(!sync.Interrupted)throw new InvalidDataException("Interrupted comparison");
        sync.Add(false,900,20);
        if(sync.Interrupted||sync.Compared!=5||sync.Mismatches!=2)
            throw new InvalidDataException("Recovered comparison");
    }
}
}
