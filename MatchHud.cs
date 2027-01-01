using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.IO.MemoryMappedFiles;
using System.Text;
using System.Diagnostics;
using System.Threading;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Next {
internal sealed partial class Shell {
    internal static byte[] HudFlag(string code) {
        var flag=new byte[16*10*4];
        if(!Countries.Valid(code))return flag;
        var source=Countries.Load(code);
        var scaled=new TransformedBitmap(source,new ScaleTransform(16.0/source.PixelWidth,10.0/source.PixelHeight));
        var image=new FormatConvertedBitmap(scaled,PixelFormats.Bgra32,null,0);
        image.CopyPixels(flag,16*4,0);
        return flag;
    }
    void SetupMatchHud(Session session,int side){
        string name=nickname??"P"+side, country=profileCountry;
        string opponent=FromHall?offer.name:null;
        var peer=FromHall?hall?.players?.FirstOrDefault(p=>p.id==offer.peer):null;
        string own=hall?.meStats==null?"":Tier(hall.meStats.elo);
        string other=peer==null?"":Tier(peer.elo);
        if(Testing&&File.Exists(Path.Combine(runDir,"hud"))){
            if(!FromHall){name=side==1?"Аркада_1":"Ken_2";country=side==1?"JP":"BR";own=Tier(side==1?5200:10500);}
            if(File.Exists(Path.Combine(runDir,"hud-off")))File.WriteAllText(Path.Combine(lab,"hud.options"),HudOptions.DisabledMask);
        }
        session.Hud=new MatchHud(HudOptions.LoadMask(lab),side,name,country,opponent,peer?.country,lab,own,other);
        if(FromHall&&offer.matched)session.Hud.RankedSet();
        if(FromHall&&!string.IsNullOrEmpty(offer.tournament)){
            playingTour=offer.tournament;
            session.Hud.TournamentSet(offer.target,offer.baseLeft,offer.baseRight);
        }
    }
    void SetupViewerHud(Session session,ArcadeTable table,string dir){
        // Some older table lists do not have side. They already come in P1/P2 order.
        var left=table.seats.FirstOrDefault(x=>x.side==1)??table.seats.First();
        var right=table.seats.FirstOrDefault(x=>x.side==2)??table.seats.Last();
        var a=hall.players.FirstOrDefault(p=>p.id==left.id);
        var b=hall.players.FirstOrDefault(p=>p.id==right.id);
        if(session.Hud==null)
            session.Hud=new MatchHud(HudOptions.LoadMask(lab),1,left.name,a?.country,right.name,b?.country,dir,
                a==null?"":Tier(a.elo),b==null?"":Tier(b.elo),true);
        else{
            session.Hud.SetPlayer(1,left.name,a?.country);
            session.Hud.SetPlayer(2,right.name,b?.country);
            session.Hud.SetGrade(1,a==null?"":Tier(a.elo));
            session.Hud.SetGrade(2,b==null?"":Tier(b.elo));
        }
    }
}

// One anonymous-to-the-network, pagefile-backed map per local game process.
// Only the launcher writes metadata and the RX slot. The emulator owns TX.
// The sender publishes a sequence after the text; the receiver acknowledges
// only after copying it. No game chat is written to profiles, replays or stats.
internal sealed class MatchHud:IDisposable {
    const int Rx=1488,Tx=1824,Chat=64;
    internal readonly string MapName=@"Local\SF3NextHud_"+Guid.NewGuid().ToString("N");
    readonly MemoryMappedFile map;
    readonly MemoryMappedViewAccessor view;
    readonly int mask,local;
    readonly bool hall;
    readonly string lab;
    internal readonly string Name,Country,Grade;
    internal int PeerLeave;
    // The viewer's video cursor may lag far behind the file while seeking.
    internal void WatchEdge(int frame){
        if(viewer&&frame>=0&&frame<=432000)view.Write(3208,frame);
    }
    internal void TournamentSet(int ft,int left,int right){
        if((ft!=1&&ft!=2&&ft!=3&&ft!=5&&ft!=10)||left<0||left>=ft||right<0||right>=ft)
            throw new InvalidDataException("Invalid tournament score");
        view.Write(3580,ft);view.Write(3584,left);view.Write(3588,right);
        Put(3420,Lang.Get("Победа в серии"),80);
        Put(2200,"FT"+ft+"  ·  "+Lang.Get("Победитель"),80);
    }
    internal void RankedSet(){
        view.Write(3416,2);
        Put(3420,Lang.Get("Победа в серии"),80);
        Put(2200,"FT2  ·  "+Lang.Get("Победитель"),80);
    }
    // FBNeo builds the checkpoint locally. Only the origin and score are sent.
    internal void BeginWatch(BroadcastState state,bool verifyScreen=false){
        if(!viewer)throw new InvalidOperationException();
        if(!string.IsNullOrEmpty(state.tournament))TournamentSet(state.target,state.baseLeft,state.baseRight);
        WatchEdge(state.frames);
        view.Write(3376,state.startFrame);
        view.Write(3380,state.gameNumber);
        view.Write(3384,state.leftWins);
        view.Write(3388,state.rightWins);
        if(SeriesTest||verifyScreen)view.Write(3392,1);
    }
    internal long WatchFirstTick=>view.ReadInt64(3408);
    internal int TourGeneration=>viewer?view.ReadInt32(3620):0;
    internal int TourResumedFrame=>viewer?view.ReadInt32(3624):0;
    internal int WatchSampleFrame=>view.ReadInt32(3396);
    internal uint WatchSampleHash=>view.ReadUInt32(3400);
    internal int WatchFrame=>view.ReadInt32(3212);
    internal int WatchGame=>view.ReadInt32(3204);
    internal int? WatchedWins(int side)=>viewer&&(view.ReadInt32(3196)&HudOptions.Score)!=0?
        (int?)view.ReadInt32(side==1?2700:2704):null;
    internal bool ChoosingExit=>view.ReadInt32(3200)!=0;
    internal bool ExitTest {get;private set;}
    internal bool SeriesTest {get;private set;}
    readonly bool viewer;
    readonly Queue<string> messages=new Queue<string>();
    internal int PeerVote,PeerWinner;
    internal string PeerName;
    internal bool PeerReady=>PeerName!=null;
    internal bool Exercise {get;private set;}
    internal bool VoteTest {get;private set;}
    internal MatchHud(int options,int side,string name,string country,string opponent,string peerCountry,string labDir,string grade,string peerGrade,bool watch=false){
        viewer=watch;
        mask=watch?options&(HudOptions.Bar|HudOptions.Names|HudOptions.Flags|HudOptions.Ranks|HudOptions.Score|HudOptions.Rematch):options;
        Grade=grade;local=side;hall=opponent!=null;lab=labDir;
        Name=name;Country=country??"";
        map=MemoryMappedFile.CreateNew(MapName,4096);
        view=map.CreateViewAccessor();
        view.Write(4,mask&~Chat);view.Write(8,-1);
        view.Write(3592,-1);view.Write(3616,-1);
        view.Write(2688,hall?0:1);
        SetPlayer(local,Name,Country);
        SetPlayer(3-local,opponent??"P"+(3-local),peerCountry);
        SetGrade(local,grade);
        SetGrade(3-local,peerGrade);
        Put(2200,Lang.Get("Победитель"),80);
        if(viewer)Put(3216,Lang.Get("Загружаем ход боя…"),80);
        view.Write(0,0x53463348);
        if(lab!=null){
            string root=Path.GetDirectoryName(lab);
            Exercise=File.Exists(Path.Combine(root,"hud"));
            ExitTest=File.Exists(Path.Combine(root,"hud-exit"));
            VoteTest=ExitTest||File.Exists(Path.Combine(root,"hud-vote"));
            SeriesTest=File.Exists(Path.Combine(viewer?Path.GetDirectoryName(root):root,"spectator"))||File.Exists(Path.Combine(root,"lobby-exit"));
        }
    }
    void Put(int at,string value,int capacity){
        var bytes=Encoding.Unicode.GetBytes(value);
        int count=Math.Min(bytes.Length,2*(capacity-1));
        view.WriteArray(at,bytes,0,count);
        view.Write(at+count,(short)0);
    }
    string Read(int at,int limit){
        var bytes=new byte[limit*2];
        view.ReadArray(at,bytes,0,bytes.Length);
        return Encoding.Unicode.GetString(bytes).Split('\0')[0];
    }
    internal void SetGrade(int side,string grade){
        int value=grade!=null&&grade.Length==1&&"DCBAS".IndexOf(grade[0])>=0?grade[0]:0;
        view.Write(side==1?2692:2696,value);
    }
    internal void SetPlayer(int side,string name,string code){
        var flag=Shell.HudFlag(code);
        view.WriteArray(side==1?208:848,flag,0,flag.Length);
        Put(side==1?16:112,name,48);
    }
    internal int Peak=>Math.Max(0,view.ReadInt32(2160));
    // Publish RTT, jitter and QUIC loss together. An unknown value is never zero.
    internal void RecordSample(ConnectionSamples samples){
        view.Write(3592,samples.JitterUs);
        view.Write(3616,samples.LossPermille);
        Thread.MemoryBarrier();
        view.Write(3596,samples.Count);
    }
    internal bool ReadCheckpoint(MatchCheckpoints sync,out int frame,out uint digest){
        view.Write(3612,sync.Mismatches>=2?1:0);
        frame=0;digest=0;
        int stamp=view.ReadInt32(3608);
        if(stamp==0||(stamp&1)!=0)return false;
        Thread.MemoryBarrier();
        frame=view.ReadInt32(3600);
        digest=view.ReadUInt32(3604);
        Thread.MemoryBarrier();
        return stamp==view.ReadInt32(3608)&&sync.Add(true,frame,digest);
    }
    internal void UpdateRoute(string route,int ms){
        view.Write(8,ms);view.Write(12,route=="P2P"?1:route=="Relay"?2:0);
    }
    internal void Votes(int count,bool own=false){view.Write(2684,own?1:0);view.Write(2680,count);}
    static bool Clean(string value,int length){
        if(string.IsNullOrWhiteSpace(value)||value.Length>length)return false;
        foreach(char c in value)if(char.IsControl(c)||c=='\u2028'||c=='\u2029'||(c>='\u202a'&&c<='\u202e')||(c>='\u2066'&&c<='\u2069'))return false;
        return true;
    }
    internal void Receive(string status,Dictionary<string,object> payload){
        if(viewer)return;
        // Only a private invite lacks an authoritative master roster.
        if(!hall&&status=="grade"&&payload.TryGetValue("grade",out var grade))SetGrade(3-local,grade as string);
        if(!hall&&status=="leave"&&payload.TryGetValue("round",out var ended)&&ended is int stop&&stop>=1&&stop<=1000)PeerLeave=stop;
        if(status=="player"&&!PeerReady&&payload.TryGetValue("name",out var name)&&Clean(name as string,40)){
            PeerName=TextPolicy.Blocked((string)name)?"P"+(3-local):(string)name;
            view.Write(2688,0);
            view.Write(4,mask);
            if(!hall){
                payload.TryGetValue("country",out var code);
                SetPlayer(3-local,PeerName,code as string);
            }
        }
        if(status=="rematch"&&!hall&&payload.TryGetValue("round",out var r)&&r is int round&&round>PeerVote&&round<=1000&&
            payload.TryGetValue("winner",out var w)&&w is int winner&&(winner==1||winner==2)){
            PeerVote=round;PeerWinner=winner;
        }
        if(status=="chat"&&(mask&Chat)!=0&&messages.Count<8&&payload.TryGetValue("text",out var message)&&Clean(message as string,160)&&!TextPolicy.Blocked((string)message))
            messages.Enqueue((string)message);
    }
    internal string Pump(Process game){
        int seq=view.ReadInt32(Rx);
        if(messages.Count!=0&&seq==view.ReadInt32(Rx+4)){
            Put(Rx+8,messages.Dequeue(),161);
            Thread.MemoryBarrier();
            view.Write(Rx,seq+1);
        }
        string line=null;
        seq=view.ReadInt32(Tx);
        if(seq!=view.ReadInt32(Tx+4)){
            Thread.MemoryBarrier();
            string text=Read(Tx+8,160);
            if((mask&Chat)!=0&&Clean(text,160)&&!TextPolicy.Blocked(text))line=text;
            else Put(Tx+8,Lang.Get("Сообщение не отправлено. Уберите запрещённые слова."),161);
            Thread.MemoryBarrier();
            view.Write(Tx+4,seq);
        }
        if(Exercise)ExerciseHud(game);
        return line;
    }
    string lastDisplay;
    internal void CheckDisplay(){
        if(!(Exercise||SeriesTest)||view.ReadInt32(2164)<1)return;
        var left=(char)view.ReadInt32(3188);
        var right=(char)view.ReadInt32(3192);
        if(left==0||right==0)return;
        string info=view.ReadInt32(3204)+" "+view.ReadInt32(2700)+"-"+view.ReadInt32(2704)+" "+left+right+
            " fields="+view.ReadInt32(3196)+" "+Read(16,48)+"/"+Read(112,48);
        if(viewer)info+=" viewer="+(view.ReadInt32(2172)==-1&&view.ReadInt32(2176)==0&&view.ReadInt32(2168)==0);
        if(lastDisplay==info)return;
        File.AppendAllText(Path.Combine(lab,"score-ui.txt"),info+Environment.NewLine);
        lastDisplay=info;
    }
    // Only the isolated runner creates a hud marker. Drive the real Win32
    // message handler on the process we launched and validate its replies.
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern bool PostMessage(IntPtr hwnd,int message,IntPtr key,IntPtr data);
    int step,ticks;
    static string Sample(int side)=>side==1?"Ещё бой?":"Да! GG 2";
    static void Key(IntPtr hwnd,int vk){
        PostMessage(hwnd,0x100,(IntPtr)vk,(IntPtr)1);
        PostMessage(hwnd,0x101,(IntPtr)vk,(IntPtr)0xC0000001L);
    }
    bool FlagPresent(int offset){
        for(int i=0;i<160;i++)if(view.ReadByte(offset+4*i+3)>0)return true;
        return false;
    }
    void ExerciseHud(Process game){
        if(!PeerReady||game==null||game.HasExited)return;
        game.Refresh();
        var hwnd=game.MainWindowHandle;
        int frames=view.ReadInt32(2164),opened=view.ReadInt32(2168);
        if(hwnd==IntPtr.Zero||(++ticks<12)||((mask&1)!=0&&frames<(VoteTest?850:345)))return;
        if(step==0){Key(hwnd,0x77);step=1;}
        else if(mask==0){
            if(opened!=0||frames!=0||view.ReadInt32(Tx)!=0)step=-1;
            else if(ticks>22&&File.Exists(Path.Combine(lab,"hud-off.bmp")))step=5;
        }else if(step==1&&opened!=0){Key(hwnd,0x1B);step=2;}
        else if(step==2&&opened==0){Key(hwnd,0x77);step=3;}
        else if(step==3&&opened!=0){
            foreach(char c in Sample(local))PostMessage(hwnd,0x102,(IntPtr)(int)c,(IntPtr)1);
            Key(hwnd,13);step=4;
        }else if(step==4&&opened==0&&view.ReadInt32(Tx+4)==1&&view.ReadInt32(Rx+4)==1&&
            Read(Rx+8,160)==Sample(3-local)&&File.Exists(Path.Combine(lab,"hud.bmp")))step=5;
        if(step==5){
            bool players=Read(16,48)=="Аркада_1"&&Read(112,48)=="Ken_2"&&FlagPresent(208)&&FlagPresent(848);
            int ms=view.ReadInt32(2172),route=view.ReadInt32(2176);
            if(players&&(mask==0||(ms>=0&&route>0))){
                File.WriteAllText(Path.Combine(lab,"hud-ok"),"mask="+mask+" players="+players+" tx="+view.ReadInt32(Tx+4)+
                    " rx="+view.ReadInt32(Rx+4)+" frames="+frames+" RTT="+ms+" route="+route);
                step=6;
            }
        }
        if(ticks%5==0)File.WriteAllText(Path.Combine(lab,"hud-test.txt"),"step="+step+" mask="+mask+" open="+opened+
            " rendered="+frames+" tx="+view.ReadInt32(Tx)+" rx="+view.ReadInt32(Rx+4)+" maxRB="+view.ReadInt32(2160));
    }
    public void Dispose(){
        view.Dispose();map.Dispose();
    }
}
}
