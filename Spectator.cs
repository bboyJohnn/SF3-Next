using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Next {
internal sealed partial class Shell {
    readonly Button[] watchButtons=new Button[8];
    readonly bool WatchTest;
    Session viewSession;
    string viewStream="";
    bool replacingView;
    // The A process can exit after the user has already switched A -> B -> A.
    // The stream ID alone no longer identifies a user-initiated close.
    static bool WatchClosedByUser(bool replacing,string active,string ended)=>
        !replacing&&!string.IsNullOrEmpty(ended)&&active==ended;
    int received,viewIndex,viewBase;
    static int JoinFrame(BroadcastState v){
        if(v.frames<1||v.frames>432000)throw new InvalidDataException();
        // The arcade stream starts at the initial grid even on a late join.
        // Rebuild wins from the confirmed inputs, never add them a second time.
        if(v.startFrame==0 && v.gameNumber>=0 && v.gameNumber<=432000 &&
           v.leftWins>=0 && v.rightWins>=0 && (long)v.leftWins+v.rightWins<=v.gameNumber)return 0;
        if(v.startFrame<12||v.startFrame>=v.frames||v.gameNumber<2||v.gameNumber>v.startFrame||
            v.leftWins<0||v.rightWins<0||(long)v.leftWins+v.rightWins!=v.gameNumber-1)
            throw new InvalidDataException();
        return v.startFrame;
    }
    bool changingView,leavingView,forceRefresh,voting,autoVoteSent;
    long winnerAt;
    bool IsViewing=>viewSession!=null||hall?.watch!=null;
    void InitSpectator() {
        On("Unwatch",()=>ChangeView(0));
    }
    void Vote(bool yes){
        if(offer?.setDone==true)return;
        voting=true;
        Post("rematch",nativeRound+":"+(yes?"1":"0"),matchId);
    }
    void ChangeView(int table,string expectedMatch=""){
        if(!connected||changingView||current!=null||offer!=null||wire==null||closing||quitting)return;
        if(table!=0&&(tablePending||spacePending||SearchBusy||placing))return;
        changingView=true;leavingView=table==0;
        if(leavingView)DrawOffer();
        LayoutUpdate();
        if(table==0)Post("unwatch");else Post("watch",expectedMatch,table.ToString());
    }
    Button WatchButton(int table,bool active){
        var b=new Button{Content=active?Lang.Get("Выйти"):Lang.Get("Смотреть"),Width=101,Height=29,FontSize=13,
            Margin=new Thickness(5,0,0,0),Padding=new Thickness(2,0,2,0),
            Style=(Style)B("Hall").FindResource(active?"Secondary":"Primary")};
        b.Click+=(s,e)=>ChangeView(active?0:table);return b;
    }
    // Reads only the confirmed GGPO input stream. The host never waits for a spectator.
    bool PumpStream(){
        if(forceRefresh){forceRefresh=false;return false;}
        // watchpush is strictly local IPC to the peer transport. Do not
        // fall back to uploading inputs to a master with the old protocol.
        if(changingView||hall?.directWatch!=true)return false;
        if(hall?.watch!=null&&viewSession?.Running==true&&viewStream==hall.watch.stream) {
            Post("read",received.ToString(),viewStream);return true;
        }
        if(current?.Running!=true||!FromHall||offer?.id!=matchId||!offer.joined)return false;
        if(current.Broadcast&&hall.cursor>=0&&hall.cursor<432000&&File.Exists(current.FeedPath)){
            try{
                using(var fs=File.Open(current.FeedPath,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                    fs.Position=hall.cursor*4L;
                    // Finish the confirmed winning frame for viewers, but
                    // never advertise post-set frames during the result delay.
                    long limit=fs.Length/4;
                    if(offer.setDone&&finalFrame>0&&offer.round==nativeRound)
                        limit=Math.Min(limit,finalFrame);
                    int count=(int)Math.Min(240,limit-hall.cursor);
                    if(count>0){
                        var data=new byte[count*4];
                        if(fs.Read(data,0,data.Length)==data.Length){
                            Post("watchpush",hall.cursor+":"+Convert.ToBase64String(data),matchId);
                            return true;
                        }
                    }
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        return false;
    }
    ArcadeTable WatchedTable(BroadcastState v){
        var table=hall?.tables?.FirstOrDefault(t=>t.number==v.table);
        return table?.seats?.Length==2&&table.seats.All(p=>p!=null)&&table.seats[0].id!=table.seats[1].id?table:null;
    }
    void DrawWatching(BroadcastState v){
        var hud=viewSession?.Hud;
        int shown=viewSession?.FreshTourPicture==true?(hud?.WatchFrame??0):0;
        RenderWatching(v,shown,hud?.WatchGame??0,shown>0?hud.WatchedWins(1):null,shown>0?hud.WatchedWins(2):null);
    }
    void RenderWatching(BroadcastState v,int shown,int game,int? wins1,int? wins2){
        var table=WatchedTable(v);
        bool stale=leavingView||(viewSession!=null&&(viewSession.Stopping||v.stream!=viewStream));
        B("Unwatch").IsEnabled=connected&&!changingView&&!stale;
        if(table==null||stale){
            SessionHeader(Lang.Get("Просмотр"),false,null,0,true);
            SessionPlayers(null,null,null,null);
            T("OfferInfo").Text=Lang.Get(stale?"Завершение…":"Загружаем ход боя…");
            return;
        }
        var a=table.seats[0];var b=table.seats[1];
        if(a.side==2||b.side==1){var temp=b;b=a;a=temp;}
        var match=SessionPair(a.id,b.id,v.table);
        bool ranked=match?.matched==true;
        var room=ranked?null:hall.space;
        string title=Lang.Get("Просмотр");
        if(match!=null||room!=null)title+="  ·  "+SessionMode(ranked,room);
        bool tournament=!string.IsNullOrEmpty(v.tournament);
        SessionHeader(tournament?Lang.Get("Просмотр")+"  ·  "+Lang.Get("Турниры"):title,ranked,room,v.table,true);
        if(tournament)TourSession(v.tourName,v.target);
        // Keep the score in step with the displayed frame, even when the viewer is behind.
        SessionPlayers(a.name,b.name,wins1,wins2);
        T("OfferInfo").Text=!connected?Lang.Get("Переподключение…"):
            v.frames==0?Lang.Get("Ждём начала следующего боя…"):
            shown==0?Lang.Get("Загружаем ход боя…"):
            Lang.Get("Бой")+" "+Math.Max(1,game)+"  ·  "+TimeSpan.FromSeconds(shown/60.0).ToString(@"hh\:mm\:ss");
    }
    void SyncView(BroadcastState v){
        bool reuse=viewSession!=null&&v!=null&&!closing&&!quitting&&current==null&&
            v.table>=1&&v.table<=8&&!string.IsNullOrEmpty(v.stream)&&v.stream!=viewStream&&
            TourEmbedded(v)&&viewSession.CanSwitchDesk(v)&&WatchedTable(v)!=null;
        if(!reuse&&viewSession!=null&&(v==null||v.stream!=viewStream)){
            replacingView=true;viewSession.Stop();
            // The new selection has already been accepted. Do not spend a
            // complete poll closing the old process before starting the next.
            if(!TourEmbedded(v)||!viewSession.TournamentScreen||tourRetiring!=null||v.frames==0)return;
            TourUnbindScreen();
            tourRetiring=viewSession;
            viewSession=null;viewStream="";received=viewBase=0;
        }
        if(v==null||closing||quitting||v.table<1||v.table>8||current!=null||string.IsNullOrEmpty(v.stream))return;
        var table=WatchedTable(v);
        if(table==null)return;
        if(!reuse)viewSession?.Hud?.WatchEdge(v.frames);
        if(v.frames==0)return;
        try{
            if(viewSession==null||reuse) {
                // Fix the origin once per watch session. Later rematches arrive
                // in-band; changing our origin mid-stream would drop input.
                viewBase=JoinFrame(v);
                replacingView=false;viewStream=v.stream;received=viewBase;
                if(reuse)TourUnbindScreen();
                bool hot=!reuse&&TourEmbedded(v)&&tourSpare?.DeskAvailable==true;
                if(Testing)viewIndex++;
                var dir=Testing?(reuse?viewSession.DirectoryPath:hot?tourSpare.DirectoryPath:Path.Combine(lab,"view"+viewIndex)):null;
                if(hot){viewSession=tourSpare;tourSpare=null;}
                else if(!reuse)viewSession=new Session(-1,0,dir,account){TournamentScreen=TourEmbedded(v)};
                SetupViewerHud(viewSession,table,dir);
                viewSession.Hud.BeginWatch(v);
                if(viewSession.TournamentScreen){
                    viewSession.SelectDesk(v,table,reuse);
                    if(!reuse){
                        if(!hot)viewSession.WarmDesk();
                        viewSession.AttachDesk();
                    }
                }else viewSession.Start("");
                PauseForGame();
                if(viewSession.TournamentScreen)TourBindScreen();

                if(Testing)Note("WATCH "+v.table+" "+viewIndex+" lateFrames="+v.frames+" pid="+viewSession.GameId);
                nextPoll=0;
            }
            if(viewSession.Stopping||v.offset!=received||string.IsNullOrEmpty(v.data))return;
            var bytes=Convert.FromBase64String(v.data);
            if(bytes.Length>8192*4||bytes.Length%4!=0||received+bytes.Length/4>v.frames||v.frames>432000)
                throw new InvalidDataException();
            using(var file=File.Open(viewSession.FeedPath,FileMode.Open,FileAccess.Write,FileShare.ReadWrite)){
                if(file.Length!=(received-viewBase)*4L)throw new IOException();
                file.Position=file.Length;
                file.Write(bytes,0,bytes.Length);
            }
            received+=bytes.Length/4;
            if(received+60<v.frames)nextPoll=0;
        }catch(Exception e){
            if(Testing)Note("ERROR watch "+e.GetType().Name);
            Info(Lang.Get("Не удалось открыть трансляцию. Проверьте FBNeo и игровые файлы."));
            viewSession?.Stop(Lang.Get("Ошибка просмотра."),true);ChangeView(0);
        }
    }
    void WatchTick(){
        if(viewSession!=null){
            try{viewSession.Tick();}catch(Exception){viewSession.Stop(Lang.Get("Ошибка просмотра."),true);}
            if(viewSession.Ended){
                bool manual=WatchClosedByUser(replacingView,hall?.watch?.stream,viewStream);
                replacingView=false;
                bool failed=viewSession.Failed;
                if(viewSession.TournamentScreen)TourUnbindScreen();
                viewSession.Dispose();viewSession=null;viewStream="";received=viewBase=0;
                if(closing){Close();return;}
                if(!manual&&!tourLeavePending&&connected&&TourEmbedded(hall?.watch)&&hall.watch.frames>0)
                    SyncView(hall.watch);
                if(manual){if(failed)Info(Lang.Get("FBNeo завершил просмотр с ошибкой."));ChangeView(0);}
                if(hall?.watch==null||manual){

                    ResumeAfterGame();if(hall!=null){lastTables=rosterStamp="";DrawTables();DrawPlayers();DrawOffer();}
                }
                if(hall?.watch==null&&page=="Tournaments"&&tourView=="event"&&tourEvent!=null)TourRender(true);
                nextPoll=0;
            }
        }
    }
    // Test controls are only entered by Runner on a separate desktop with a fresh GUID.
    int testView;
    long nextStep;
    bool sawRematch,shownPlayers;
    void TestBroadcast(){
        bool stop=File.Exists(Path.Combine(runDir,"end"))||age.Elapsed.TotalSeconds>290;
        if(testSeat<=8){
            if(stop){TestTables();return;}
            if((testSeat==1||testSeat==2)&&offer!=null&&current?.Running==true){
                if(!sawRematch&&offer.round==1&&testSeat==1){
                    sawRematch=true;Note("ARMED");
                }
                if(nativeRound==2&&!testRoundSeen){
                    testRoundSeen=true;
                    
                    bool same=firstGameId==current.GameId&&firstNetId==current.BridgeId;
                    Note("CONTINUITY "+same);
                    if(testSeat==1){Directory.CreateDirectory(PreviewDir);Capture("inplace-091");}
                }
                if(creditedRound==2&&recordSaved&&!tableCaptured&&hall.testBoard){
                    Note("DOUBLE "+StatText(hall.meStats));
                    if(testSeat==1){ShowPage("Ratings");RefreshRanking();Capture("ratings-091");}
                    tableCaptured=true;
                    File.WriteAllText(Path.Combine(runDir,"scored"+testSeat),"ok");
                }
            }
            TestTables();return;
        }
        if(stop){
            if(viewSession!=null){if(!viewSession.Stopping)viewSession.Stop();return;}
            Environment.ExitCode=passed?0:1;Close();return;
        }
        if(!connected||hall==null||pending!=0||!hall.viewerOnly||changingView||age.ElapsedMilliseconds<nextStep)return;
        if(!shownPlayers&&hall.players.Length==9&&hall.tables.All(t=>t.live)){
            Directory.CreateDirectory(PreviewDir);SelectMatches(false);Capture("players-091");
            shownPlayers=true;nextStep=age.ElapsedMilliseconds+500;return;
        }
        if(!shownPlayers)return;
        if(testView==0){
            Q<TextBox>("PlayerSearch").Text=Lang.Get("игрок_3");
            if(Q<StackPanel>("Roster").Children.Count!=1){Note("ERROR filter");return;}
            Press("ClearSearch");if(Q<StackPanel>("Roster").Children.Count!=9)return;
            Note("FILTER OK");Press("Hall");if(Q<StackPanel>("Tables").Children.Count!=4){Note("ERROR live tables");return;}
            Note("TABLES OK");testView=1;nextStep=age.ElapsedMilliseconds+500;return;
        }
        int[] order={2,3,4,1,1};
        if(testView<=4){
            int n=order[testView-1];
            if(hall.watch?.table!=n&&watchButtons[n-1]!=null){
                if(testView==1)Capture("matches-091");
                watchButtons[n-1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                nextStep=age.ElapsedMilliseconds+500;return;
            }
        }
        if(testView<=4&&viewIndex==testView&&viewSession?.Running==true&&received>=690){
            string trace=Path.Combine(viewSession.DirectoryPath,"sf3-frames.tsv");
            if(!File.Exists(trace))return;
            try{
                using(var fs=File.Open(trace,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                    fs.Position=Math.Max(0,fs.Length-4096);
                    string rows;using(var r=new StreamReader(fs))rows=r.ReadToEnd();
                    // The tail may begin inside a checksum or timestamp. Only trust complete TSV records.
                    var complete=rows.Split('\n');
                    if(complete.Length<3||!complete.Skip(1).Take(complete.Length-2).Select(line=>line.Split('\t'))
                        .Any(fields=>fields.Length==9&&int.TryParse(fields[0],out int f)&&f>=630&&f<=received&&f>=received-155))return;
                }
            }catch(IOException){return;}
            Note("CAUGHT "+testView+" "+received);
            if(testView==1)Capture("watch-091");
            if(testView==4)File.WriteAllText(Path.Combine(runDir,"follow"),"");

            testView++;nextStep=age.ElapsedMilliseconds+440;return;
        }
        if(testView==5&&viewIndex==4&&hall.watch?.table==1&&viewSession?.Running==true&&
            File.Exists(Path.Combine(runDir,"scored1"))&&File.Exists(Path.Combine(runDir,"scored2"))){
            if(!hall.testBoard||hall.ranking==null||hall.ranking.Length<2)return;
            string log=Path.Combine(viewSession.DirectoryPath,"score-ui.txt");
            if(!File.Exists(log)||!File.ReadLines(log).Any(line=>line.StartsWith("2 2-0 ")))return;
            Note("SAME_VIEW pid="+viewSession.GameId+" count="+viewIndex);
            Press("Unwatch");testView=6;nextStep=age.ElapsedMilliseconds+500;return;
        }
        if(testView==6&&!IsViewing&&hall.tables.All(t=>t.live&&t.watchers==0)){
            Note("UNWATCH");passed=true;testView++;File.WriteAllText(Path.Combine(runDir,"observed"),"");
        }
    }
}
}

