using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Controls;

namespace Next {
internal sealed partial class Shell {
    string seriesKey,firstName,secondName;
    bool liveFight,conceding,reportedSilent,arcadeSeries,pendingStart;
    long nextFight;
    string technicalId="",technicalText="";
    static string TechnicalTitle(bool won)=>won?Lang.Get("Техническая победа"):Lang.Get("Техническое поражение");
    bool InRatedFight=>current?.Ranked==true&&FromHall&&liveFight&&winningSide==0&&
        offer?.id==matchId&&offer.round==nativeRound&&!offer.scored&&!offer.setDone;

    void ConcedeActiveGame(){
        if(current?.Running==true&&tournamentDuel?.id==matchId)tournamentExit=true;
        if(current?.Ranked!=true||current.Stopping)return;
        // A WIN might have reached disk since the previous dispatcher tick.
        ReadEvents();
        if(!InRatedFight||conceding)return;
        conceding=true;
        if(Testing)Note("FORFEIT "+nativeRound);
        Post("forfeit",nativeRound.ToString(),matchId);
    }
    void ReportFight(long now){
        if(!InRatedFight||conceding||!connected||pending!=0||!current.Running)return;
        bool silent=current.GameSilent;
        if(now<nextFight&&silent==reportedSilent)return;
        if(Testing&&(nextFight==0||reportedSilent!=silent))Note((silent?"LOST ":"FIGHT ")+nativeRound);
        reportedSilent=silent;
        nextFight=now+1000;
        Post(silent?"lost":"fight",nativeRound.ToString(),matchId);
    }
    void ObserveTechnical(LobbyState reply){
        // A disconnected player may miss the final duel snapshot. In that case
        // use the private result of this same series after rejoining the lobby.
        var stats=reply.meStats;
        if(stats==null||string.IsNullOrEmpty(seriesKey)||technicalId==seriesKey)return;
        var d=reply.duel;
        bool direct=d!=null&&d.id==seriesKey&&d.matched&&d.technical!=0&&d.scored;
        if(!direct&&stats.lastTechnical!=seriesKey)return;
        bool won=direct&&current?.Ranked==true&&matchId==seriesKey?d.winner==current.Side:stats.lastWon;
        technicalId=seriesKey;
        technicalText=TechnicalTitle(won)+"   ·   Elo "+stats.elo;
        if(Testing)Note("TECHNICAL win="+won+" elo="+stats.elo);
        Info(technicalText);
        if(current?.Ranked==true&&matchId==seriesKey)current.Stop(technicalText);
    }
    int nativeRound,firstFrame,winningSide,finalFrame,eventsRead,lastSignalled;
    int firstGameId,firstNetId,creditedRound;
    bool recordSaved,recordFailed,testRoundSeen;
    long nextAdvance,nextScore,exitRequested,exitSent,finishSetAt;
    static string SetResult(MatchOffer d)=>Lang.Get("Победа в серии")+"   ·   P"+d.winner+"    "+d.setLeft+":"+d.setRight;
    int winnerAvatar=-1,previousWins,pairWinner=-1,pairLoser=-1;
    static int ReadWinnerAvatar(string[] fields){
        return fields.Length==5&&fields[0]=="WIN"&&
            int.TryParse(fields[4],System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out int index)&&
            index>=0&&index<Fighters.Length?index:-1;
    }
    static string ScorePayload(LobbyState state,int round,int side,int from,int to,int fighter,int other=-1){
        string score=round+":"+side;
        if(state?.contacts==null)return score;
        score+=":"+from+":"+to;
        if(state.avatarWins?.Length==Fighters.Length&&fighter>=0&&fighter<Fighters.Length){
            score+=":"+fighter;
            if(state.fighterPairs&&other>=0&&other<Fighters.Length)score+=":"+other;
        }
        return score;
    }
    static void CheckWinnerReport(){
        var state=new LobbyState{contacts=new ContactRow[0],avatarWins=new int[Fighters.Length]};
        foreach(string value in new[]{"WIN 1 1 25","WIN 1 1 25 20","WIN 1 1 25 -1","WIN 1 1 25 NaN","VOTE 1 1 25 4"})
            if(ReadWinnerAvatar(value.Split(' '))!=-1)throw new InvalidDataException("winner field");
        for(int i=0;i<Fighters.Length;++i){
            int index=ReadWinnerAvatar(("WIN 2 2 2345 "+i).Split(' '));
            if(index!=i||ScorePayload(state,2,2,11,2345,index)!="2:2:11:2345:"+i)throw new InvalidDataException("score payload");
        }
        if(ScorePayload(state,2,2,11,2345,-1)!="2:2:11:2345")throw new InvalidDataException("unknown fighter");
        if(ScorePayload(state,2,2,11,2345,19,0)!="2:2:11:2345:19")throw new InvalidDataException("legacy pair");
        state.fighterPairs=true;
        if(ScorePayload(state,2,2,11,2345,19,0)!="2:2:11:2345:19:0"||
           ScorePayload(state,2,2,11,2345,9,20)!="2:2:11:2345:9")throw new InvalidDataException("fighter pair");
        state.avatarWins=null;
        if(ScorePayload(state,2,2,11,2345,3)!="2:2:11:2345"||ScorePayload(null,2,2,11,2345,3)!="2:2")throw new InvalidDataException("legacy score");
    }
    void StartSeries(int side) {
        seriesKey=FromHall?matchId:Guid.NewGuid().ToString("N");
        firstName=FromHall?(side==1?nickname:offer.name):"P1";
        secondName=FromHall?(side==2?nickname:offer.name):"P2";
        eventsRead=lastSignalled=creditedRound=firstGameId=firstNetId=0;
        arcadeSeries=false;
        testRoundSeen=false;
        NewGame(1,0);
    }
    void NewGame(int round,int start){
        pendingStart=liveFight=conceding=reportedSilent=false;nextFight=0;
        nativeRound=round;firstFrame=start;winningSide=finalFrame=0;winnerAvatar=pairWinner=pairLoser=-1;previousWins=0;
        nextAdvance=finishSetAt=winnerAt=nextScore=exitRequested=exitSent=0;
        autoVoteSent=recordSaved=recordFailed=false;
    }
    void ReadEvents() {
        if(!File.Exists(current.ResultPath))return;
        try{
            string text;
            using(var file=File.Open(current.ResultPath,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                if(file.Length>256*1024||file.Length<=eventsRead)return;
                file.Position=eventsRead;
                using(var reader=new StreamReader(file,Encoding.ASCII,false))text=reader.ReadToEnd();
            }
            int complete=text.LastIndexOf('\n')+1;
            if(complete==0)return;
            foreach(string line in text.Substring(0,complete).Split('\n')){
                if(line.Length==0)continue;
                var f=line.Trim().Split(' ');
                if(f.Length==4&&f[0]=="ARCADE"&&f[1]=="1"&&nativeRound==1)arcadeSeries=true;
                // Keep START and the following confirmed frames queued until
                // the previous score is safely committed by both clients.
                if(arcadeSeries&&f.Length==4&&f[0]=="START"&&winningSide!=0&&
                   int.TryParse(f[1],out int following)&&following==nativeRound+1){
                    pendingStart=true;
                    if(FromHall&&(offer?.id!=matchId||offer.round!=following))return;
                    lastSignalled=nativeRound;
                }
                eventsRead+=line.Length+1;
                if(f.Length==4&&f[0]=="PAIR"){
                    if(winningSide==0&&int.TryParse(f[1],out int game)&&game==nativeRound&&
                        int.TryParse(f[2],out int win)&&win>=0&&win<Fighters.Length&&
                        int.TryParse(f[3],out int loss)&&loss>=0&&loss<Fighters.Length){
                        pairWinner=win;pairLoser=loss;
                    }
                    continue;
                }
                if((f.Length!=4&&(f.Length!=5||f[0]!="WIN"))||!int.TryParse(f[1],out int round)||!int.TryParse(f[2],out int side)||
                    !int.TryParse(f[3],out int frame)||frame<=0||frame>432000)continue;
                if(f[0]=="START"&&round==nativeRound+1&&lastSignalled==nativeRound&&frame>firstFrame){
                    SaveGame();
                    NewGame(round,frame-1);
                    Info(Lang.Get("Бой")+" "+round);
                    if(Testing)Note("INPLACE "+round+" frame="+frame+" pid="+current.GameId+" bridge="+current.BridgeId);
                }
                if(round!=nativeRound)continue;
                if(f[0]=="FIGHT"&&frame>firstFrame&&winningSide==0)liveFight=true;
                if(f[0]=="WIN"&&(side==1||side==2)&&winningSide==0&&frame>firstFrame){
                    winningSide=side;finalFrame=frame;winnerAt=age.ElapsedMilliseconds;
                    winnerAvatar=ReadWinnerAvatar(f);
                    previousWins=AvatarWins(winnerAvatar);
                    if(Testing)Note("FIGHTER "+round+" "+winnerAvatar);
                    Info(Lang.Get("Победа   ·   ")+(side==1?firstName:secondName));
                    if(Testing)Note("RESULT "+round+" "+side+" "+frame);
                }
                if(f[0]=="TIMEOUT"&&current!=null)current.Health.RematchTimeout=true;
                if(f[0]=="LEAVE"&&winningSide!=0&&exitRequested==0){
                    exitRequested=age.ElapsedMilliseconds;
                    if(Testing)Note("END_CHOSEN "+round);
                }
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    void SaveGame(){
        if(winningSide==0||recordSaved||recordFailed||!File.Exists(current.FeedPath))return;
        try{
            string path=ReplayStore.Save(current.FeedPath,seriesKey,Testing||hall?.testBoard==true,nativeRound,firstFrame,finalFrame,firstName,secondName,winningSide);
            if(path==null)return; // Confirmed inputs may arrive one tick after the result.
            recordSaved=true;
            if(Testing){
                if(current.Side==1&&WatchTest&&testSeat==1)
                    File.WriteAllText(Path.Combine(runDir,"game"+nativeRound+".txt"),Path.GetFileName(path));
                Note("SAVED "+nativeRound+" "+(finalFrame-firstFrame));
            }
        }catch(Exception e)when(e is IOException||e is InvalidDataException||e is UnauthorizedAccessException||e is ArgumentException){
            recordFailed=true;Info(Lang.Get("Не удалось сохранить реплей на диске."));
            if(Testing)Note("ERROR save "+e.GetType().Name);
        }
    }
    void SignalRematch(){
        if(lastSignalled>=nativeRound)return;
        string file=current.ResultPath+".next";
        try{
            string data=nativeRound.ToString(System.Globalization.CultureInfo.InvariantCulture);
            File.WriteAllText(file+".tmp",data,Encoding.ASCII);
            if(File.Exists(file))File.Replace(file+".tmp",file,null);
            else File.Move(file+".tmp",file);
            lastSignalled=nativeRound;
            if(Testing)Note("SIGNAL "+nativeRound);
        }catch(IOException){}catch(UnauthorizedAccessException){Info(Lang.Get("Не удалось передать согласие в FBNeo."));}
    }
    // Public replay lookup stores a digest, never the input bytes. Each
    // participant independently hashes exactly the prefix ending at WIN.
    static string ReplayPrefixDigest(string path,int end) {
        if(end<=0||end>432000||string.IsNullOrEmpty(path))return null;
        try{
            int length=end*4;
            using(var fs=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            using(var sha=System.Security.Cryptography.SHA256.Create()){
                if(fs.Length<length)return null;
                var buf=new byte[Math.Min(32768,length)];
                while(length>0){
                    int bytes=fs.Read(buf,0,Math.Min(length,buf.Length));
                    if(bytes==0)return null;
                    sha.TransformBlock(buf,0,bytes,buf,0);
                    length-=bytes;
                }
                sha.TransformFinalBlock(new byte[0],0,0);
                return BitConverter.ToString(sha.Hash).Replace("-","").ToLowerInvariant();
            }
        }catch(Exception e)when(e is IOException||e is UnauthorizedAccessException||
            e is System.Security.Cryptography.CryptographicException){return null;}
    }
    bool CanPublishScore(){
        return FromHall && winningSide!=0 && offer?.id==matchId && offer.joined
            && offer.round==nativeRound && !offer.scored && !offer.setDone && offer.technical==0
            && (offer.ownScore==0 || offer.ownScore==winningSide)
            && (offer.peerScore==0 || offer.peerScore==winningSide || !string.IsNullOrEmpty(offer.tournament));
    }
    bool PublishScore(long now,bool finalizing){
        if(!CanPublishScore()||pending!=0||now<nextScore||(!finalizing&&!connected))return false;
        // A temporary database error can leave two matching reports without
        // a committed result. Reposting the same report is idempotent.
        if(!finalizing&&offer.ownScore!=0&&offer.peerScore==0)return false;
        string report=ScorePayload(hall,nativeRound,winningSide,firstFrame,finalFrame,winnerAvatar,
            pairWinner==winnerAvatar?pairLoser:-1);
        if(hall?.directWatch==true && hall.contacts!=null){
            string digest=ReplayPrefixDigest(current.FeedPath,finalFrame);
            if(digest!=null)report+=":sha256:"+digest;
            else if(now-winnerAt<1000 && !recordFailed)return false;
        }
        nextScore=now+1200;
        Post("score",report,matchId);
        return true;
    }
    bool AwaitFinalScore(){
        if(!FromHall||quitting||wire==null||current==null)return false;
        ReadEvents();
        SaveGame();
        long now=age.ElapsedMilliseconds;
        if(!CanPublishScore()||now-winnerAt>=4000)return false;
        PublishScore(now,true);
        return true;
    }
    // Exercise the real event reader with a complete FT2 already on disk,
    // a partial line, duplicate polls and a delayed round acknowledgement.
    void CheckArcadeResults(){
        var original=offer;
        string originalId=matchId;
        string dir=Path.Combine(PreviewDir,"results-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try{
            using(var sim=new Session(1,2,dir)){
                current=sim;
                matchId="test";
                offer=new MatchOffer{id=matchId,round=1,joined=true,matched=true,name="P2"};
                StartSeries(1);
                string file=sim.ResultPath;
                File.WriteAllText(file,"ARCADE 1 0 7\nFIGHT 1 0 314\nPAIR 1 5 0\nWIN 1 1 2383",Encoding.ASCII);
                ReadEvents();
                if(!arcadeSeries||!liveFight||winningSide!=0)throw new InvalidDataException("Partial WIN");
                File.AppendAllText(file," 5\nSTART 2 0 3033\nFIGHT 2 0 3333\nPAIR 2 0 5\nWIN 2 2 5490 0\n"+
                    "START 3 0 6138\nFIGHT 3 0 6439\nPAIR 3 5 0\nWIN 3 1 8503 5\n",Encoding.ASCII);
                for(int game=1;game<=3;game++){
                    offer.round=game;
                    offer.scored=false;
                    offer.ownScore=offer.peerScore=0;
                    ReadEvents();int pos=eventsRead;ReadEvents();
                    int side=game==2?2:1;
                    if(eventsRead!=pos||nativeRound!=game||winningSide!=side||pendingStart!=(game<3)||
                       firstFrame!=(game==1?0:game==2?3032:6137)||finalFrame!=(game==1?2383:game==2?5490:8503)||
                       !liveFight||winnerAvatar!=(game==2?0:5)||pairLoser!=(game==2?5:0)||!CanPublishScore())
                        throw new InvalidDataException("Arcade ledger "+game);
                    offer.peerScore=3-side;
                    if(CanPublishScore())throw new InvalidDataException("Disputed result");
                    offer.ownScore=offer.peerScore=side;
                    if(!CanPublishScore())throw new InvalidDataException("Database retry");
                    offer.scored=true;
                    if(CanPublishScore()||File.Exists(file+".next"))throw new InvalidDataException("Duplicate score or reset");
                }
            }
        }finally{
            current=null;offer=original;matchId=originalId;
            File.Delete(Path.Combine(dir,"winner.txt"));
            Directory.Delete(dir);
        }
    }
    void SeriesTick(){
        if(!current.Running&&!current.Stopping)return;
        if(firstGameId==0&&current.GameId>0){
            firstGameId=current.GameId;firstNetId=current.BridgeId;
            if(Testing)Note("OPEN pid="+firstGameId+" bridge="+firstNetId);
        }
        var hud=current.Hud;
        if(!FromHall&&hud?.PeerReady==true){
            firstName=current.Side==1?hud.Name:hud.PeerName;
            secondName=current.Side==2?hud.Name:hud.PeerName;
        }
        ReadEvents();SaveGame();
        if(current.Stopping||closing||quitting)return;
        ReportFight(age.ElapsedMilliseconds);
        long now=age.ElapsedMilliseconds;
        if(!FromHall){
            if(arcadeSeries||hud==null||!hud.PeerReady||winningSide==0){hud?.Votes(0);return;}
            if(hud.PeerLeave==nativeRound){
                if(Testing)Note("PEER_END "+nativeRound);
                current.Stop(Lang.Get("Соперник покинул матч."));return;
            }
            if(exitRequested!=0){
                if(exitSent==0){
                    current.SendPeer(new {status="leave",round=nativeRound});
                    exitSent=now;
                }
                // Give the reliable control stream time to drain before closing it.
                if(now-exitSent>=750)current.Stop(Lang.Get("Матч завершён."));
                return;
            }
            if(!autoVoteSent){
                current.SendPeer(new {status="rematch",round=nativeRound,winner=winningSide});
                autoVoteSent=true;
                if(Testing)Note("ATTACK_VOTE "+nativeRound);
            }
            bool agreed=hud.PeerVote==nativeRound&&hud.PeerWinner==winningSide;
            hud.Votes((autoVoteSent?1:0)+(agreed?1:0),autoVoteSent);
            if(autoVoteSent&&agreed)SignalRematch();
            return;
        }
        // An early exit must not discard the just-completed match. Wait for
        // both score reports, with a bounded fallback when the master is lost.
        if(exitRequested!=0&&(offer?.scored==true||offer?.round>nativeRound||now-exitRequested>=5000)){
            current.Stop(Lang.Get("Матч завершён."));return;
        }
        if(offer!=null)hud?.Votes(offer.round>nativeRound?2:(offer.rematch?1:0)+(offer.peerRematch?1:0),offer.rematch);
        if(offer?.id!=matchId||!offer.joined||!connected)return;
        if(offer.round==nativeRound+1){
            if(!arcadeSeries)SignalRematch();return;
        }
        if(nativeRound!=offer.round||winningSide==0)return;
        if(PublishScore(now,false))return;
        if(!offer.scored||offer.winner!=winningSide)return;
        if(creditedRound<nativeRound){
            creditedRound=nativeRound;
            if(winnerAvatar>=0){
                int wins=AvatarWins(winnerAvatar);
                bool won=current.Side==winningSide;
                if(Testing)Note("AVATAR_WIN "+nativeRound+" "+winnerAvatar+" "+previousWins+" "+wins+" "+won);
                if(won&&previousWins<AvatarTarget&&wins>=AvatarTarget)Info(Lang.Get("Открыт портрет   ·   ")+Fighters[winnerAvatar]);
            }
            if(Testing)Note("CREDIT "+creditedRound+" "+(offer.matched?"ranked":"lobby")+" "+StatText(hall.meStats)+" test="+hall.testBoard);
        }
        // Only a committed result ends an FT2. Give both clients time to
        // display it and the host time to send the remaining confirmed input.
        if((offer.matched||!string.IsNullOrEmpty(offer.tournament))&&offer.setDone){
            if(finishSetAt==0){
                finishSetAt=now+3200;
                Info(SetResult(offer));
                if(Testing)Note("FT2_END "+offer.setLeft+"-"+offer.setRight);
            }
            if(now>=finishSetAt&&(recordSaved||recordFailed||now>=finishSetAt+1600))current.Stop(SetResult(offer));
            return;
        }
        // Older masters name this operation rematch. Native cabinets
        // advance the ledger only after the next two-human game begins.
        // Never inject a start, restore a checkpoint, or count CPU rounds.
        if(arcadeSeries&&!pendingStart)return;
        if(voting||offer.rematch||pending!=0||now<nextAdvance)return;
        nextAdvance=now+1200;
        Vote(true);
    }
}
}

