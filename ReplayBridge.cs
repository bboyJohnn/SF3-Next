using System;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Next {
// One local, private-by-name mailbox per replay. The Dispatcher is the only
// command writer. FBNeo keeps its state and owns the frame at byte 256.
// Even sequence numbers publish a complete snapshot; odd means busy.
internal sealed class ReplayBridge : IDisposable {
    const int Width=384,Height=224,Stride=Width*2,Pixels=256;
    internal const int HistoryRows=24;
    const int BaseRows=6, ExtraRows=HistoryRows-BaseRows, ExtraOffset=Pixels+Stride*Height;
    internal readonly string Name=@"Local\SF3Replay_"+Guid.NewGuid().ToString("N");
    internal readonly WriteableBitmap Image=new WriteableBitmap(Width,Height,96,96,PixelFormats.Bgr565,null);
    internal readonly int[] InputKeys=new int[2*HistoryRows],InputDurations=new int[2*HistoryRows],RoundStart={-1,-1,-1};
    // Same snapshot and sequence guard as the picture. The last 26 words
    // of the existing 256-byte header are reserved for the two move reports.
    internal readonly int[] FrameData=new int[26];
    readonly int[] analysis=new int[41];
    // Extra entries follow the original pixel buffer so a previous worker
    // can still publish its six entries per player, leaving the tail empty.
    readonly int[] extra=new int[2*ExtraRows];
    // Optional BOX1 extension, matching replay_player::SpectatorShared.
    // Read under the same sequence lock as the pixels. Only tournament
    // decoders pay for the extra storage. Older workers leave count zero.
    const int BoxOffset=ExtraOffset+2*ExtraRows*sizeof(int),BoxCapacity=480,BoxBytes=12;
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    internal struct SpectatorBox {
        internal short X,Y,Width,Height;
        internal int Color;
    }
    readonly SpectatorBox[] boxScratch;
    internal readonly SpectatorBox[] Boxes;
    internal int BoxCount {get; private set;}
    internal int Snapshot=>seen;
    readonly byte[] scratch=new byte[Stride*Height];
    readonly MemoryMappedFile map;
    readonly MemoryMappedViewAccessor view;
    readonly int count;
    int serial,ack,seen,target=-1,rate=100,flags,start=-1,end=-1,volume=65;
    bool stopped,disposed,run=true;
    // The worker advertises support in the last reserved word. Do not
    // silently play recorded inputs when paired with a legacy emulator.
    int requestedSide,liveMask,pressLow,pressHigh,baseline;
    internal bool TakeSupported {get; private set;}
    internal int TakeSide {get; private set;}
    internal void SelectSide(int side){
        if(side<0||side>2||!TakeSupported)throw new InvalidOperationException();
        SetLiveInput(0);
        requestedSide=side;
    }
    internal void SetLiveInput(int mask){
        int next=requestedSide==0?0:mask&0xffc;
        if(stopped||next==liveMask)return;
        // A single aligned word. Do not advance request/ack for pad samples.
        // Preserve short taps even at 0.25x. The upper 20 bits are two
        // counter planes for the ten controls. Only rising edges count.
        int pressed=next&~liveMask;
        pressHigh^=pressLow&pressed;
        pressLow^=pressed;
        view.Write(56,next|(pressLow<<10)|(pressHigh<<20));
        liveMask=next;
    }
    internal int Frame {get; private set;}=-1;
    internal double Fps {get; private set;}=59.59;
    internal bool Playing {get; private set;}=true;
    internal bool Seeking {get; private set;}=true;
    internal int Progress {get; private set;}
    internal bool Pending=>serial!=ack;
    // Bit 3 is local to the tournament decoder. Carry it across volume
    // and feed commands. Pending clears only with a matching image.
    bool cleanTour;
    internal void CleanTourFeed(bool enabled){
        if(stopped||disposed||cleanTour==enabled)return;
        cleanTour=enabled;
        Publish();
    }
    internal int Volume {
        get=>volume;
        set{
            int level=Math.Max(0,Math.Min(100,value));
            if(level==volume)return;
            volume=level;
            Send(-1,Pending?run:Playing,rate,flags,start,end);
        }
    }

    internal ReplayBridge(int frames):this(frames,false){}
    internal ReplayBridge(int frames,bool spectator){
        if(frames<1||frames>432000)throw new ArgumentOutOfRangeException(nameof(frames));
        count=frames;
        if(spectator){
            boxScratch=new SpectatorBox[BoxCapacity];
            Boxes=new SpectatorBox[BoxCapacity];
        }
        map=MemoryMappedFile.CreateNew(Name,BoxOffset+(spectator?8+BoxBytes*BoxCapacity:0));
        try{
            view=map.CreateViewAccessor();
            view.Write(0,0x39524653);
            using(var owner=Process.GetCurrentProcess())view.Write(4,owner.Id);
            view.Write(8,frames);
            view.Write(44,HistoryRows);
            if(spectator)view.Write(BoxOffset,0x31584f42);
            Send(-1,true,100,0,-1,-1);
        }catch{view?.Dispose();map.Dispose();throw;}
    }
    internal void Send(int frame,bool play,int rate100,int options,int loopA,int loopB){
        if(stopped)return;
        // A speed/overlay change may overtake an unread seek in this mailbox.
        if(frame>=0)target=Math.Min(frame,count-1);
        else if(!Pending||view.ReadInt32(68)==serial)target=-1;
        if(!play||requestedSide==0)baseline=(pressLow<<10)|(pressHigh<<20);
        run=play;rate=rate100;flags=options&7;
        start=loopA;end=loopB;
        Publish();
    }
    void Publish(){
        int next=serial>=int.MaxValue-2?2:serial+2;
        view.Write(12,next-1);
        Thread.MemoryBarrier();
        view.Write(16,target);
        view.Write(20,stopped?-1:run?1:0);
        view.Write(24,rate);
        view.Write(28,cleanTour?8:flags);
        view.Write(32,start);view.Write(36,end);
        view.Write(40,volume);
        view.Write(48,requestedSide);
        view.Write(52,baseline);
        Thread.MemoryBarrier();
        view.Write(12,next);
        serial=next;
    }
    internal bool Poll(){
        if(stopped)return false;
        int seq=view.ReadInt32(64);
        if(seq==seen||seq==0||(seq&1)!=0)return false;
        Thread.MemoryBarrier();
        int received=view.ReadInt32(68),frame=view.ReadInt32(72),fps=view.ReadInt32(76);
        bool play=view.ReadInt32(80)==1,seek=view.ReadInt32(84)==1;
        int progress=view.ReadInt32(88),take=view.ReadInt32(60);
        if(frame< -1||frame>=count)return false;
        if(view.ReadArray(92,analysis,0,analysis.Length)!=analysis.Length)return false;
        if(view.ReadArray(ExtraOffset,extra,0,extra.Length)!=extra.Length)return false;
        int boxes=0;
        if(Boxes!=null&&frame>=0&&!seek){
            boxes=view.ReadInt32(BoxOffset+4);
            if(boxes<0||boxes>BoxCapacity)boxes=0;
            if(boxes!=0&&view.ReadArray(BoxOffset+8,boxScratch,0,boxes)!=boxes)return false;
        }
        if(frame>=0&&view.ReadArray(Pixels,scratch,0,scratch.Length)!=scratch.Length)return false;
        Thread.MemoryBarrier();
        if(seq!=view.ReadInt32(64))return false;
        TakeSupported=take>=0x544B0000&&take<=0x544B0002;
        TakeSide=TakeSupported?take&3:0;
        seen=seq;ack=received;Frame=frame;Playing=play;Seeking=seek;
        // Round markers and button history belong to the same snapshot as
        // the picture. Never expose a partial update if the worker overtook us.
        for(int i=0;i<RoundStart.Length;i++)
            RoundStart[i]=analysis[i]>=0&&analysis[i]<count?analysis[i]:-1;
        for(int p=0;p<2;p++)for(int row=0;row<HistoryRows;row++){
            int i=p*HistoryRows+row;
            int packed=row<BaseRows?analysis[3+p*BaseRows+row]:extra[p*ExtraRows+row-BaseRows];
            InputKeys[i]=packed&0xfff;
            InputDurations[i]=Math.Max(0,packed>>12);
        }
        Array.Copy(analysis,15,FrameData,0,FrameData.Length);
        BoxCount=boxes;
        if(boxes!=0)Array.Copy(boxScratch,Boxes,boxes);
        Progress=Math.Max(0,Math.Min(100,progress));
        if(fps>=1000&&fps<=12000)Fps=fps/100.0;
        if(frame>=0)Image.WritePixels(new Int32Rect(0,0,Width,Height),scratch,Stride,0);
        return true;
    }
    internal void Stop(){
        if(stopped)return;
        SetLiveInput(0);
        stopped=true;
        Publish();
    }
    public void Dispose(){
        if(disposed)return;
        Stop();disposed=true;
        view.Dispose();map.Dispose();
    }
}
}
