using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Text;
using System.Diagnostics;
using System.Threading;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Collections.Concurrent;

namespace Next {
// One local command slot for a single FBNeo process. A burst of USB
// changes coalesces into the latest layout while FBNeo owns the slot.
internal sealed class LiveControlMap : IDisposable {
    internal readonly string Name=@"Local\SF3NextControls_"+Guid.NewGuid().ToString("N");
    readonly MemoryMappedFile map;
    readonly MemoryMappedViewAccessor view;
    EmulatorOptions pending;
    int serial;
    internal LiveControlMap(){
        map=MemoryMappedFile.CreateNew(Name,128);
        try{
            view=map.CreateViewAccessor();
            view.Write(0,0x5346334B);
        }catch{view?.Dispose();map.Dispose();throw;}
    }
    internal int Sequence=>serial;
    internal int Ack=>view.ReadInt32(8);
    internal int Status=>view.ReadInt32(112);
    internal void Enqueue(EmulatorOptions options){
        if(options==null||options.Conflict())return;
        pending=options;
        Pump();
    }
    internal void Pump(){
        if(pending==null||Ack!=serial)return;
        Thread.MemoryBarrier();
        view.Write(12,pending["nInputSelect"]);
        for(int p=1;p<=2;p++)
            for(int i=0;i<12;i++)
                view.Write(16+4*((p-1)*12+i),pending.Key(p,i));
        pending=null;
        serial=serial==int.MaxValue?1:serial+1;
        Thread.MemoryBarrier();
        view.Write(4,serial);
    }
    public void Dispose(){view.Dispose();map.Dispose();}
}

// Single writer to the helper's stdin. A stalled helper must not block
// the WPF dispatcher. Control traffic precedes the newest unsent sample.
internal sealed class PeerWriter {
    readonly Action<byte[]> send;
    readonly Queue<byte[]> commands=new Queue<byte[]>();
    byte[] checkpoint;
    bool running,failed;
    internal PeerWriter(Action<byte[]> send){this.send=send;}
    internal bool Post(byte[] line,bool sample=false,bool chat=false){
        lock(commands){
            if(failed)return false;
            if(sample)checkpoint=line;
            else{
                // Leave room for votes and leave requests during a chat burst.
                if(commands.Count>=(chat?24:32))return false;
                commands.Enqueue(line);
            }
            if(!running){
                running=true;
                ThreadPool.QueueUserWorkItem(Drain);
            }
            return true;
        }
    }
    void Drain(object state){
        while(true){
            byte[] line;
            lock(commands){
                if(commands.Count!=0)line=commands.Dequeue();
                else if(checkpoint!=null){line=checkpoint;checkpoint=null;}
                else{running=false;return;}
            }
            try{send(line);}
            catch(Exception e)when(e is IOException||e is InvalidOperationException||e is NotSupportedException){
                lock(commands){failed=true;running=false;commands.Clear();checkpoint=null;}
                return;
            }
        }
    }
}

internal sealed class Session : IDisposable {
    static readonly string Root=UpdateInstall.InstallRoot;
    internal static readonly string Local=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SF3Next");
    static string Roms=>GameSetup.Active;
    // 0.9.25 updaters can only replace the original three top-level EXEs.
    internal static string EmulatorPath {
        get {
            string nested=Path.Combine(Root,"emulator","sf3-fbneo.exe");
            string legacy=Path.Combine(Root,"sf3-fbneo.exe");
            return File.Exists(nested)||!File.Exists(legacy)?nested:legacy;
        }
    }
    static string Exe=>EmulatorPath;
    static readonly string Net=Path.Combine(UpdateInstall.SystemDir(Root),"sf3-net.exe");
    static string Key(int side)=>ProfileKeys.Key(Local,side);
    internal static bool Valid(string code)=>Regex.IsMatch(code,@"\A[A-Z0-9]{8}\z",RegexOptions.CultureInvariant);
    internal static string Check(int side) {
        foreach(string path in new[]{Exe,Path.Combine(Roms,"sfiii3.zip"),Path.Combine(Roms,"sfiii3nr1.zip")})
            if(!File.Exists(path))return Lang.Get("Не найден ")+Path.GetFileName(path)+Lang.Get(". Проверьте папку игры.");
        if(side>0) {
            if(!File.Exists(Net))return Lang.Get("Рядом с клиентом нужен sf3-net.exe.");
            if(!File.Exists(Path.Combine(UpdateInstall.SystemDir(Root),"server","relay","ca.der")))return Lang.Get("Нет сертификата server\\relay\\ca.der.");
            if(!File.Exists(Key(side)))return Lang.Get("Нет свободного локального профиля.");
        }
        return null;
    }
    readonly string profile,temp;
    internal bool Broadcast,InHall;
    internal bool Training,Standalone;
    internal readonly bool ControlTest;
    bool launchFullscreen;
    internal string TrainingConfig;
    internal bool IsReplay=>side==-2;
    internal ReplayInfo Replay;
    internal ReplayBridge Player {get; private set;}
    internal int GameId=>game?.Id??0;
    internal int BridgeId=>net?.Id??0;
    internal int Side=>side;
    int deskGeneration,deskFloor;
    string deskTournament;
    readonly System.Collections.Generic.Dictionary<string,int> deskKeys=new System.Collections.Generic.Dictionary<string,int>(StringComparer.Ordinal);
    string DeskFile(int n)=>In(n==0?"feed.bin":"feed.bin."+n.ToString(System.Globalization.CultureInfo.InvariantCulture));
    internal string FeedPath=>DeskFile(deskGeneration);
    internal bool FreshTourPicture=>!TournamentScreen||
        (Player!=null&&Player.Frame>=deskFloor-1&&
         (Player.RoundStart[0]==deskGeneration+1||
          (deskGeneration==0&&Player.RoundStart[0]<0&&!Player.Pending)));
    internal bool CanSwitchDesk(BroadcastState v)=>TournamentScreen&&Running&&Alive(game)&&
        !string.IsNullOrEmpty(deskTournament)&&deskTournament==v.tournament&&v.startFrame==0&&
        v.frames>0&&deskGeneration<4096&&Hud.TourGeneration==deskGeneration+1&&
        Player.Frame>=0&&FreshTourPicture;
    // The local key never leaves this process pair. Reassigned tables and
    // restarted sets get fresh keys, even when both names are unchanged.
    internal void SelectDesk(BroadcastState v,ArcadeTable table,bool reuse){
        string key=v.stream+"|"+v.tourMatch+"|"+table.seats[0].id+"|"+table.seats[1].id;
        if(!deskKeys.TryGetValue(key,out int id)){id=deskKeys.Count+1;deskKeys.Add(key,id);}
        deskFloor=v.frames;
        deskTournament=v.startFrame==0?v.tournament:null;
        if(!reuse)return;
        // Never truncate an input file still in use by the previous stream.
        // Set the new generation last so the worker sees complete metadata.
        using(File.Open(DeskFile(deskGeneration+1),FileMode.CreateNew,FileAccess.Write,FileShare.ReadWrite)){}
        ++deskGeneration;
        Player.Send(-1,true,100,0,deskGeneration,id);
        if(!test)try{File.Delete(DeskFile(deskGeneration-1));}
            catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal string ResultPath=>In("winner.txt");
    internal string DirectoryPath=>profile;
    internal bool Watching=>side==-1;
    internal bool TournamentScreen;
    EventWaitHandle tourGate;
    string tourGateName;
    internal void WarmDesk(){
        if(!Watching||game!=null||Hud==null||tourGate!=null)throw new InvalidOperationException();
        TournamentScreen=true;
        tourGateName=@"Local\SF3NextTour_"+Guid.NewGuid().ToString("N");
        tourGate=new EventWaitHandle(false,EventResetMode.ManualReset,tourGateName,out bool mine);
        if(!mine)throw new IOException();
        Start("");
    }
    internal bool DeskAvailable=>tourGate!=null&&Running&&Alive(game)&&clock.ElapsedMilliseconds<110000;
    internal void AttachDesk(){
        if(!DeskAvailable||!tourGate.Set())throw new IOException();
    }
    readonly int side,identity;
    int delay;
    internal bool AutomaticGameDelay;
    internal readonly MatchHealth Health=new MatchHealth();
    // Use up to one frame of margin on slow paths. This shares the
    // jitter allowance, so noisy high-RTT links never pay for it twice.
    internal static int DelayForRtt(int ms,int cushion=0){
        int reserve=ms>=140?50:cushion;
        return Math.Min(5,(ms+reserve+25)/50);
    }
    // Replace a lobby detour by the direct RTT. On Relay keep the jitter
    // cushion, but allow a slower actual route to raise the starting delay.
    // GGPO input queues must never be retuned during a running match.
    internal static int DelayAtStart(int estimate,bool automatic,string path,int ms){
        if(!automatic||ms<0||ms>2000)return estimate;
        int measured=DelayForRtt(ms);
        return path=="direct"?measured:path=="relay"?Math.Max(estimate,measured):estimate;
    }
    readonly bool test,relayTest,liveTest;
    readonly JavaScriptSerializer json=new JavaScriptSerializer();
    readonly ConcurrentQueue<string> output=new ConcurrentQueue<string>();
    readonly StringBuilder errors=new StringBuilder();
    readonly Stopwatch clock=Stopwatch.StartNew();
    Process net,game;
    internal MatchHud Hud;
    internal LiveControlMap LiveControls {get; private set;}
    EmulatorOptions.ControlSync controlChanges;
    internal EmulatorOptions.ControlSync ControlChanges=>Ended&&game!=null&&game.ExitCode==0?controlChanges:null;
    internal void SwitchControls(EmulatorOptions options){
        if(!Stopping&&!Ended)LiveControls?.Enqueue(options);
    }
    PeerWriter writer;
    // UTF-8 bytes avoid dependence on Windows' current console code page.
    internal void SendPeer(object message,bool sample=false,bool chat=false){
        if(writer==null||!Alive(net))return;
        writer.Post(Encoding.UTF8.GetBytes(json.Serialize(message)+"\n"),sample,chat);
    }
    Mutex guard;
    int portSlot;
    long statsPos;
    double created,stopAt;
    internal bool Ended,Stopping,Failed,Ranked,WindowClosed;
    long lastInputAt=-1;
    internal bool GameSilent=>Ranked&&lastInputAt>=0&&clock.ElapsedMilliseconds-lastInputAt>=1200;
    // Local A/B controls. The default must keep the previous scheduling policy
    // until the transport and clock trials pass the latency and rollback gates.
    internal static void ConfigureRecovery(ProcessStartInfo cfg){
        foreach(var key in new[]{"SF3_INPUT_REPAIR","SF3_CONTINUOUS_TIMESYNC"})
            cfg.EnvironmentVariables[key]=cfg.EnvironmentVariables[key]=="1"?"1":"0";
    }
    void ConfigureRanked(ProcessStartInfo cfg){
        cfg.EnvironmentVariables.Remove("SF3_RANKED_FT2");
        if(Ranked)cfg.EnvironmentVariables["SF3_RANKED_FT2"]="1";
    }
    internal bool Running=>game!=null&&!Stopping;
    internal bool Online=>side>0;
    internal string Code="",Route="",Result="",Details="";
    internal int Remaining=>Math.Max(0,120-(int)(clock.Elapsed.TotalSeconds-created));
    string In(string name)=>Path.Combine(temp,name);
    internal Session(int player,int frames,string labDir,int profileId=0,bool controlTest=false) {
        ControlTest=controlTest;
        identity=profileId==0?player:profileId;
        side=player;delay=frames;test=labDir!=null;
        if(test) {
            var run=Path.GetDirectoryName(labDir);
            relayTest=side==2&&File.Exists(Path.Combine(run,"force-relay"));
            liveTest=File.Exists(Path.Combine(run,"live"))||File.Exists(Path.Combine(run,"manual-start"));
        }
        profile=labDir??(IsReplay?Path.Combine(Local,"standalone","Replay"):Watching ? Path.Combine(Local,"standalone","Watch"+identity) : Path.Combine(Local,"standalone",ControlTest?"ControlTest":side==0?"Offline":"P"+identity));
        temp=labDir??Path.Combine(Local,"client","sessions",Guid.NewGuid().ToString("N"));
    }
    internal void Start(string code) {
        if(tourGate==null)ReplayFrames.Interrupt();
        if(Standalone&&(side!=0||Training))throw new InvalidOperationException("FBNeo");
        string missing=Check(identity);
        if(missing!=null)throw new InvalidOperationException(missing);
        if(side==2&&!Valid(code))throw new InvalidOperationException(Lang.Get("Введите 8 латинских букв или цифр."));
        // Independent Windows profiles can both be account 1 on this PC.
        // Reserve one loopback port pair for both processes, leaving the
        // account key, FBNeo profile, tournament side and GGPO role intact.
        // A waiting tournament decoder uses only its own read-only input
        // file and anonymous maps. It never opens controller profiles or UDP.
        if(tourGate!=null){
            Directory.CreateDirectory(temp);
            using(File.Open(FeedPath,FileMode.CreateNew,FileAccess.Write,FileShare.ReadWrite)){}
            Player=new ReplayBridge(432000,true);
            Launch();return;
        }
        int localSlot=identity;
        bool occupied=false;
        for(int i=0;i<(Online?8:1);i++){
            if(Online)localSlot=(Math.Max(1,identity)-1+i)%8+1;
            var reservation=new Mutex(true,@"Local\SF3NextSession_"+localSlot,out bool mine);
            if(mine){guard=reservation;occupied=true;break;}
            reservation.Dispose();
        }
        if(!occupied)throw new InvalidOperationException(Lang.Get("Этот профиль занят в другом окне."));
        portSlot=localSlot;
        Prepare();
        if(!IsReplay||test)launchFullscreen=EmulatorOptions.Apply(profile,side==0&&!Training,test?profile:null);
        // Initial settings are loaded by FBNeo from the INI. Only later
        // changes need the mailbox, including changes while GGPO connects.
        if(!IsReplay&&!Watching){
            if(!test)controlChanges=new EmulatorOptions.ControlSync(profile);
            try{LiveControls=new LiveControlMap();}
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
        Directory.CreateDirectory(temp);
        if(IsReplay){
            Replay=ReplayStore.Extract(Replay,FeedPath);
            // Keep the unattended legacy replay checks on their run-to-end path.
            if(!test)Player=new ReplayBridge(Replay.Frames);
        }
        if(Watching){
            using(File.Open(FeedPath,FileMode.CreateNew,FileAccess.Write,FileShare.ReadWrite)){}
            if(TournamentScreen){
                launchFullscreen=false;
                Player=new ReplayBridge(432000,true);
            }
        }
        if(!Online){Launch();return;}
        string command="room "+(side==1?"create":"join -")+" --seconds 7200 --wait-ggpo yes --stop \""+In("stop")+"\" --stats \""+In("stats")+"\"";
        if(identity!=side)command+=" --identity \""+Key(identity)+"\"";
        if(relayTest)command+=" --test-no-udp yes";
        var config=new ProcessStartInfo(Net,command) {
            UseShellExecute=false,WorkingDirectory=Root,CreateNoWindow=true,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true
        };
        ConfigureRanked(config);
        config.EnvironmentVariables["SF3_LOCAL_SLOT"]=portSlot.ToString(System.Globalization.CultureInfo.InvariantCulture);
        config.EnvironmentVariables["SF3_ROOM_CHAT"]="1";
        config.StandardOutputEncoding=new UTF8Encoding(false);
        net=new Process {StartInfo=config};
        net.OutputDataReceived+=(s,e)=>{if(e.Data!=null)output.Enqueue(e.Data);};
        net.ErrorDataReceived+=(s,e)=>{if(e.Data!=null)lock(errors){if(errors.Length<8192)errors.AppendLine(e.Data);}};
        if(!net.Start())throw new IOException(Lang.Get("Сетевой процесс не запущен."));
        net.BeginOutputReadLine(); net.BeginErrorReadLine();
        if(side==2)net.StandardInput.WriteLine(code);
        var channel=net.StandardInput.BaseStream;
        writer=new PeerWriter(line=>{channel.Write(line,0,line.Length);channel.Flush();});
        if(Hud!=null)SendPeer(new {status="player",name=Hud.Name,country=Hud.Country,grade=InHall?"":Hud.Grade});
    }
    void Prepare() {
        var path=Path.Combine(profile,"config","sf3-fbneo.ini");
        if(profile.Length>210||Roms.Length>226)throw new IOException(Lang.Get("Слишком длинный путь к игре."));
        foreach(string dir in new[]{"","config",@"config\games","savestates","recordings","avi"}) {
            var info=Directory.CreateDirectory(Path.Combine(profile,dir));
            if((info.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException(Lang.Get("Для профиля нужна обычная папка."));
        }
        if(File.Exists(path)) {
            if(test||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException(Lang.Get("Неверная папка профиля."));
            EmulatorOptions.SyncGamePath(path,Roms);
            return;
        }
        string[] lines={"nIniVersion 0x100003",GameSetup.IniLine(Roms),"bVidAutoSwitchFull 0","nVidSelect 5","nWindowSize 1",
            "nWindowPosX "+(side==2?"540":"60"),"nWindowPosY 60","bAutoPause 0","bAlwaysProcessKeyboardInput 0","bRunAhead 0",
            "bSkipStartupCheck 1","bAutoLoadGameList 0","nSplashTime 0","bNoChangeNumLock 1","bKeypadVolume 0","EnableHiscores 0",
            "bSaveInputs "+(test?"0":"1"),"bDrvSaveAll "+(test?"1":"0"),"nAppProcessPriority 32","bVidVSync 0","bVidDWMSync 0"};
        using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write))
        using(var wr=new StreamWriter(file,Encoding.Default)) {
            foreach(var line in lines)wr.WriteLine(line);
            if(test)for(int i=0;i<3;i++)wr.WriteLine("nAudSampleRate["+i+"] 0");
        }
    }
    // Embedded tournament recordings never reserve a player slot, read a key,
    // start a network bridge or reuse a user's configured replay directory.
    bool demoDecoder;
    internal void StartDemoReplay(byte[] input,int first,int target,bool play){
        if(!IsReplay||test||game!=null||Player!=null||Stopping||input==null||
            (input.Length&3)!=0||first<0||first>=input.Length/4)throw new InvalidOperationException();
        string error=Check(-2);
        if(error!=null)throw new InvalidOperationException(error);
        demoDecoder=true;
        Directory.CreateDirectory(temp);
        using(var stream=File.Open(FeedPath,FileMode.CreateNew,FileAccess.Write,FileShare.Read))
            stream.Write(input,0,input.Length);
        Replay=new ReplayInfo{Start=first,Frames=input.Length/4-first};
        Player=new ReplayBridge(Replay.Frames,true);
        Player.Volume=0;
        Player.Send(target,play,100,0,-1,-1);
        Launch();
    }
    void Launch() {
        if(game!=null||Stopping)return;
        string args=launchFullscreen?"sfiii3nr1":"sfiii3nr1 -w";
        if(Training&&side==0){
            string settings=Path.Combine(profile,"training.ini");
            if(File.Exists(settings)&&(File.GetAttributes(settings)&FileAttributes.ReparsePoint)!=0)
                throw new IOException(Lang.Get("Недопустимый файл настроек тренировки."));
            File.WriteAllText(settings,TrainingConfig??"",Encoding.ASCII);
            args+=" --sf3-training"+(test?" --sf3-test":"");
        }
        if(IsReplay)args+=" --sf3-replay"+(test?" --sf3-test":"");
        if(Watching)args+=" --sf3-watch"+(test&&!TournamentScreen?" --sf3-test":"");
        if(Online)args+=" --sf3-player="+side+" --sf3-delay="+(Hud?.Exercise==true&&!Hud.VoteTest?0:delay)+(test&&!liveTest?" --sf3-test":"");
        var cfg=new ProcessStartInfo(Exe,args){UseShellExecute=false,WorkingDirectory=tourGate==null&&!demoDecoder?profile:temp};
        cfg.EnvironmentVariables.Remove("SF3_TOUR_WARM");
        cfg.EnvironmentVariables.Remove("SF3_TOUR_GATE");
        if(tourGate!=null){
            cfg.EnvironmentVariables["SF3_TOUR_WARM"]="1";
            cfg.EnvironmentVariables["SF3_TOUR_GATE"]=tourGateName;
        }
        cfg.EnvironmentVariables["SF3_KEEP_CWD"]="1";
        cfg.EnvironmentVariables.Remove("SF3_FEED_PATH");
        cfg.EnvironmentVariables.Remove("SF3_NET_RUNAHEAD");
        if(Online&&HudOptions.LoadAhead(test?profile:null))cfg.EnvironmentVariables["SF3_NET_RUNAHEAD"]="1";
        cfg.EnvironmentVariables.Remove("SF3_RESULT_PATH");
        cfg.EnvironmentVariables.Remove("SF3_REPLAY_START");
        cfg.EnvironmentVariables.Remove("SF3_REPLAY_MAP");
        cfg.EnvironmentVariables.Remove("SF3_PREVIEW_ROMS");
        if(Player!=null){
            cfg.CreateNoWindow=true;
            cfg.WindowStyle=ProcessWindowStyle.Hidden;
            cfg.EnvironmentVariables["SF3_REPLAY_MAP"]=Player.Name;
            cfg.EnvironmentVariables["SF3_PREVIEW_ROMS"]=Roms.TrimEnd('\\')+"\\";
        }
        ConfigureRanked(cfg);
        ConfigureRecovery(cfg);
        cfg.EnvironmentVariables.Remove("SF3_VOTE_TEST");
        cfg.EnvironmentVariables.Remove("SF3_RECORD_ONLY");
        cfg.EnvironmentVariables.Remove("SF3_CONTROLS_MAP");
        if(LiveControls!=null)cfg.EnvironmentVariables["SF3_CONTROLS_MAP"]=LiveControls.Name;
        cfg.EnvironmentVariables.Remove("SF3_HUD_MAP");
        cfg.EnvironmentVariables.Remove("SF3_HUD_TEST");
        cfg.EnvironmentVariables.Remove("SF3_LEAVE_TEST");
        if((Online||Watching)&&Hud!=null)cfg.EnvironmentVariables["SF3_HUD_MAP"]=Hud.MapName;
        if(Online&&!InHall&&Hud==null)cfg.EnvironmentVariables["SF3_RECORD_ONLY"]="1";
        if(IsReplay)cfg.EnvironmentVariables["SF3_REPLAY_START"]=Replay.Start.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if(Online||Watching||IsReplay)cfg.EnvironmentVariables["SF3_FEED_PATH"]=FeedPath;
        cfg.EnvironmentVariables.Remove("SF3_MATCH_TEST");
        bool spectatorTest=test&&InHall&&File.Exists(Path.Combine(Path.GetDirectoryName(profile),"spectator"));
        if(test&&InHall&&identity<=2&&(spectatorTest||File.Exists(Path.Combine(Path.GetDirectoryName(profile),"search"))||
            File.Exists(Path.Combine(Path.GetDirectoryName(profile),"spaces"))))cfg.EnvironmentVariables["SF3_MATCH_TEST"]="1";
        if(spectatorTest&&identity==2&&cfg.EnvironmentVariables["SF3_MATCH_TEST"]=="1")
            cfg.EnvironmentVariables["SF3_VOTE_TEST"]="1";
        if(test&&Hud?.SeriesTest==true)cfg.EnvironmentVariables["SF3_HUD_TEST"]="1";
        if(Online&&test&&InHall&&File.Exists(Path.Combine(Path.GetDirectoryName(profile),"lobby-exit"))){
            cfg.EnvironmentVariables["SF3_HUD_TEST"]="1";
            cfg.EnvironmentVariables["SF3_MATCH_TEST"]="1";
            cfg.EnvironmentVariables[side==1?"SF3_VOTE_TEST":"SF3_LEAVE_TEST"]="1";
        }
        if(Online&&test&&Hud?.Exercise==true){
            cfg.EnvironmentVariables["SF3_HUD_TEST"]="1";
            if(Hud.VoteTest){
                cfg.EnvironmentVariables["SF3_MATCH_TEST"]="1";
                cfg.EnvironmentVariables["SF3_VOTE_TEST"]="1";
                if(Hud.ExitTest&&side==2)cfg.EnvironmentVariables["SF3_LEAVE_TEST"]="1";
            }
        }
        if(Online)cfg.EnvironmentVariables["SF3_RESULT_PATH"]=ResultPath;
        if(Online)cfg.EnvironmentVariables["SF3_LOCAL_SLOT"]=portSlot.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if(test&&Standalone)File.AppendAllText(Path.Combine(profile,"state.txt"),"LAUNCH "+args+Environment.NewLine);
        game=Process.Start(cfg);
        if(game==null)throw new IOException(Lang.Get("Ошибка запуска FBNeo."));
        Code="";
    }
    static bool Alive(Process process) {
        try{return process!=null&&!process.HasExited;}catch(InvalidOperationException){return false;}
    }
    string NetError() {
        string text; lock(errors)text=errors.ToString();
        if(text.Contains("room_not_found"))return Lang.Get("Проверьте код. Комната закрыта или прошло две минуты.");
        if(text.Contains("room timed out"))return Lang.Get("Время ожидания истекло. Создайте комнату снова.");
        if(text.Contains("room_full"))return Lang.Get("В комнате уже два игрока.");
        if(text.Contains("already_in_room"))return Lang.Get("Профиль занят. Попробуйте снова через две минуты.");
        if(text.Contains("stale_request"))return Lang.Get("Проверьте время Windows.");
        if(text.Contains("unauthorized")||text.Contains("endpoint identity"))return Lang.Get("Проверьте допуск профиля на сервер.");
        if(text.Contains("rate_limited"))return Lang.Get("Слишком много попыток. Попробуйте позже.");
        return Lang.Get("Нет связи. Проверьте интернет и доступ к серверу комнат.");
    }
    void UpdateRoute(Dictionary<string,object> ev,bool starting=false) {
        object item;
        if(Ranked&&ev.TryGetValue("game_rx_idle_ms",out item)&&item!=null){
            long idle=Convert.ToInt64(item);
            if(idle>=0)lastInputAt=Math.Max(0,clock.ElapsedMilliseconds-idle);
        }
        if(!ev.TryGetValue("path",out item))return;
        switch(item as string) {
            case "direct":Route="P2P";break;
            case "relay":Route="Relay";break;
            default:Route=Lang.Get("Поиск пути");break;
        }
        int milliseconds=-1,us=-1;string rtt="";
        if((Route=="P2P"||Route=="Relay")&&ev.TryGetValue("route",out item)&&
           item is System.Collections.IList pair&&pair.Count>1&&pair[1] is int raw&&raw>=0&&raw<=60000000){
            us=raw;
            milliseconds=us<1000?0:(int)Math.Round(us/1000.0);
            rtt=milliseconds==0?Lang.Get("  ·  <1 мс"):"  ·  "+milliseconds+Lang.Get(" мс");
        }
        if(!starting){
            Health.Samples.Observe(ev["path"] as string,us,ev);
        }
        if(starting)Health.Delay=delay=DelayAtStart(delay,AutomaticGameDelay,ev["path"] as string,milliseconds);
        Hud?.UpdateRoute(Route,milliseconds);
        if(!starting)Hud?.RecordSample(Health.Samples);
        Details=Route+rtt;
        if(ev.TryGetValue("duplicating",out item)&&true.Equals(item)) Details+=Lang.Get("  ·  Дублирование");
    }
    void Stats() {
        if(!File.Exists(In("stats")))return;
        try {
            using(var f=new FileStream(In("stats"),FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
                if(f.Length<=statsPos)return;
                f.Position=statsPos;
                byte[] buf=new byte[Math.Min(f.Length-statsPos,65536)];
                int count=f.Read(buf,0,buf.Length),start=0;
                for(int i=0;i<count;i++)if(buf[i]==10) {
                    var line=Encoding.UTF8.GetString(buf,start,i-start);
                    start=i+1;
                    try{UpdateRoute(json.Deserialize<Dictionary<string,object>>(line));}catch(ArgumentException){}
                }
                statsPos+=start;
            }
        }catch(IOException){}
    }
    internal void Tick() {
        double now=clock.Elapsed.TotalSeconds;
        if(test&&game!=null)Hud?.CheckDisplay();
        if(!Stopping)LiveControls?.Pump();
        if(!Stopping) {
            while(output.TryDequeue(out string row)) {
                var evt=json.Deserialize<Dictionary<string,object>>(row);
                var status=(string)evt["status"];
                if(status=="checkpoint"){Health.Sync.Receive(evt);continue;}
                if(status=="player"||status=="chat"||status=="rematch"||status=="grade"||status=="leave"){Hud?.Receive(status,evt);continue;}
                if(status=="created") {
                    string value=(string)evt["code"];
                    if(!Valid(value))throw new InvalidDataException(Lang.Get("Сервер вернул неверный код."));
                    Code=value;created=now;
                }
                if(status=="ready"){UpdateRoute(evt,true);Launch();}
            }
            if(game!=null&&!Alive(game)) {
                int rc=game.ExitCode;
                // The normal window exit is distinct from the GGPO timeout
                // and from a window closed by Stop() on a master decision.
                WindowClosed=rc==0;
                if(rc!=0)ClientDiagnostics.Record(Incident.EmulatorExit,exit:rc);
                Stop(rc==0?Lang.Get("Игра завершена."):Lang.Get("FBNeo закрылся с кодом ")+rc+".",rc!=0);
            } else if(Online&&!Alive(net)) {
                net.WaitForExit();
                bool fail=game==null||net.ExitCode!=0;
                if(fail)ClientDiagnostics.Record(Incident.TransportExit,exit:net.ExitCode);
                Stop(fail?NetError():Lang.Get("Соединение закрыто."),fail);
            } else if(game==null&&now>180){
                ClientDiagnostics.Record(Incident.ConnectionTimeout);
                Stop(Lang.Get("Время подключения истекло."),true);
            }
            else if(game!=null&&Online){
                Stats();
                if(Hud!=null){
                    Health.PeakRollback=Hud.Peak;
                    if(Hud.ReadCheckpoint(Health.Sync,out int frame,out uint digest))
                        SendPeer(new {status="checkpoint",frame,hash=digest},sample:true);
                }
                string message=Hud?.Pump(game);
                if(message!=null)SendPeer(new {status="chat",text=message},chat:true);
            }
        }
        if(Stopping) {
            if(!stopSignalled){
                // Keep the room alive briefly if the emulator just wrote WIN.
                if(now-stopAt<4 && AwaitScore?.Invoke()==true)return;
                SignalStop();
            }
            if(Alive(net)&&now-stopAt>9)try{net.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
            // The bridge pumps GGPO until it consumes the stop file. Sending
            // WM_CLOSE earlier can close its destination port mid-datagram.
            // Read the terminal report asynchronously, without waiting on
            // the dispatcher for endpoint teardown or the master's leave.
            if(Alive(game)&&Alive(net)&&!UdpDrained()&&now-stopAt<=9)return;
            // The replay worker has no HWND. Its normal exit is requested
            // through the mailbox; only terminate our own stalled worker.
            if(Player!=null&&Alive(game)){
                if(now-stopAt>8)try{game.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
            }else if(Alive(game)&&(!closeSent||test&&now-stopAt>3)) {
                try{game.Refresh();closeSent=game.CloseMainWindow();}catch(InvalidOperationException){}
            }
            Ended=!Alive(game)&&!Alive(net);
        }
    }
    // Exercise the same path as the user closing the emulator window. The
    // launcher must notice process exit and complete the match on its own.
    internal bool CloseTestWindow(){
        if(!test||Stopping||!Alive(game))return false;
        game.Refresh();
        return game.CloseMainWindow();
    }
    internal Func<bool> AwaitScore;
    bool closeSent,stopSignalled,udpDrained;
    bool UdpDrained(){
        if(udpDrained)return true;
        while(output.TryDequeue(out string row)){
            try{
                var message=json.Deserialize<Dictionary<string,object>>(row);
                if(message!=null&&message.TryGetValue("status",out object status)&&
                    (status as string=="stopped"||status as string=="closed")){
                    udpDrained=true;
                    break;
                }
            }catch(ArgumentException){}catch(InvalidOperationException){}
        }
        return udpDrained;
    }
    void SignalStop(){
        // If the marker could not be written, retry on the next tick.
        if(!Alive(net)){stopSignalled=true;return;}
        try{File.WriteAllText(In("stop"),"");stopSignalled=true;}
        catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal void Stop(string result=null,bool fail=false) {
        if(Stopping)return;
        Stopping=true; Result=result??Lang.Get("Комната закрыта.");Failed=fail;Code="";stopAt=clock.Elapsed.TotalSeconds;
        Player?.Stop();
        if(AwaitScore==null)SignalStop();
    }
    public void Dispose() {
        tourGate?.Dispose();tourGate=null;
        Player?.Dispose();Player=null;
        LiveControls?.Dispose();LiveControls=null;
        Hud?.Dispose();game?.Dispose();net?.Dispose();
        if(guard!=null){guard.ReleaseMutex();guard.Dispose();guard=null;}
        if(!test)ClearSessionFiles(temp,tourGateName!=null||demoDecoder,deskGeneration);
    }
    static void ClearSessionFiles(string root,bool desk,int generation=0) {
        try{
            if(!Directory.Exists(root)||(File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0)return;
            foreach(string file in new[]{"stop","stats","feed.bin","winner.txt","winner.txt.next","winner.txt.next.tmp"})
                File.Delete(Path.Combine(root,file));
            if(desk){
                for(int n=1;n<=generation;n++)File.Delete(Path.Combine(root,"feed.bin."+n.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                // Warm FBNeo runs with an isolated working directory. Delete only
                // its startup log and empty, known directories, never a subtree.
                File.Delete(Path.Combine(root,"sf3-start.tsv"));
                var config=Path.Combine(root,"config");
                if(Directory.Exists(config)&&(File.GetAttributes(config)&FileAttributes.ReparsePoint)==0){
                    foreach(string name in new[]{"games","ips","localisation","presets"})RemoveEmpty(Path.Combine(config,name));
                    RemoveEmpty(config);
                }
                foreach(string name in new[]{"recordings","roms","savestates","screenshots","avi"})RemoveEmpty(Path.Combine(root,name));
            }
            RemoveEmpty(root);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static void RemoveEmpty(string path){
        try{
            if(Directory.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)==0)Directory.Delete(path,false);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
}
}
