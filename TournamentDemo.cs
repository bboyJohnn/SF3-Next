using System;
using System.Collections.Generic;
using System.Linq;

namespace Next {
// Local, deterministic rehearsal. Time is supplied by the UI in seconds.
// No profile, network session, spectator feed or standings store is involved.
internal sealed class TournamentDemo {
    internal TourEvent Event {get; private set;}
    const int GameSeconds=20, CallSeconds=5;
    const string Local="demo-1";
    const int RegistrationSeconds=60, ReadySeconds=30, RecoverySeconds=15, BotDelay=2;
    readonly TourPlayer entrant;
    bool registrationStarted;
    internal bool Interactive{get;private set;}
    internal bool AutoReady{get;set;}
    int startIn=30;
    readonly int[] remaining=new int[9];
    readonly HashSet<string> dq=new HashSet<string>();

    readonly Func<TourMatch,int,int> duration;
    // The chosen recording has the winning side and length of this game.
    // The clock never depends on which table happens to be on screen.
    internal static int WinnerFor(TourMatch m){
        int first=m.id%3==0?2:1;
        bool split=m.id%2!=0||m.id==6;
        return (split&&m.gameWinners.Length==1)||m.gameWinners.Length==3?3-first:first;
    }
    int Span(TourMatch m)=>duration==null?GameSeconds:duration(m,WinnerFor(m));
    internal int SecondsPlayed(TourMatch m)=>m.state=="playing"?Math.Max(0,Span(m)-remaining[m.id]):0;
    internal TournamentDemo(long now,Func<TourMatch,int,int> gameDuration=null,bool participant=false){
        Interactive=participant;
        if(Interactive)startIn=RegistrationSeconds;
        duration=gameDuration;
        string[] names={"Skyline","Rush","Nova","Drift","Echo","Lucky","Falcon","Spark"};
        string[] flags={"US","JP","FR","BR","CA","KR","GB","ES"};
        var players=names.Select((name,i)=>new TourPlayer{
            id="demo-"+(i+1),name=name,country=flags[i],avatar=i*2,elo=10100-900*i,
            @checked=true,online=true,status="waiting"
        }).ToArray();
        entrant=players[0];
        if(Interactive){
            entrant.@checked=false;
            players=players.Skip(1).ToArray();
        }
        Event=new TourEvent{
            id="local-demo",name="Arcade Masters",description="Offline demo. Eight virtual players, four tables. First to two wins.",
            owner="demo-owner",ownerName="Local organizer",role="owner",format="se",seed="elo",
            state="open",now=now,start=now+startIn,revision=1,controlVersion=2,
            minRank="D",maxRank="S",ft=2,finalFt=2,emblem=1,wifi=true,checkMinutes=Interactive?1:5,
            capacity=8,count=players.Length,tables=4,players=players
        };
    }

    // The local player may leave and register again. Only checked entrants
    // are eligible, including when a judge advances the start manually.
    internal void TakeSeat(){
        if(Interactive||dq.Contains(Local)||!Event.players.Contains(entrant)||
            Event.state=="cancelled"||Event.state=="done")return;
        Interactive=Event.joined=true;
        Event.@checked=entrant.@checked;
        AutoReady=false;
        var m=Event.matches.FirstOrDefault(x=>x.state=="called"&&LocalSet(x)&&x.reason!="reconnect");
        if(m!=null){
            // Keep either confirmation already received. A returning player
            // should not have to press Ready twice for the same call.
            if(m.rightReady&&m.leftReady)BeginPlay(m);
            else remaining[m.id]=ReadySeconds;
        }
        Refresh();
    }
    internal string Configure(int tables,int ft,int finalFt){
        if(Event.state!="open")return "tour_closed";
        if(tables<1||tables>4||ft<1||ft>3||finalFt<1||finalFt>3)return "tour_settings";
        Event.tables=tables;Event.ft=ft;Event.finalFt=finalFt;
        Event.description="Offline demo. Eight seats. "+tables+" table(s), FT"+ft+", final FT"+finalFt+".";
        Event.revision++;
        return "";
    }
    void Withdraw(){
        Event.players=Event.players.Where(p=>p!=entrant).ToArray();
        Event.count=Event.players.Count(p=>!dq.Contains(p.id));
        entrant.role="";
        Event.joined=Event.@checked=entrant.@checked=false;
    }
    void Start(){
        if(Interactive&&!Event.@checked){
            Withdraw();
            // The alternate only takes the vacant first seed at the draw.
            // Keeping the other seven IDs intact also preserves their roles.
            var reserve=new TourPlayer{id="demo-9",name="Quartz",country="IT",avatar=16,
                elo=entrant.elo,@checked=true,online=true,status="waiting"};
            Event.players=new[]{reserve}.Concat(Event.players).ToArray();
            Event.count++;
        }
        if(Event.manualDraw){
            var slots=Event.previewSeeds.Select(id=>Event.players.FirstOrDefault(p=>p.id==id)).ToList();
            foreach(var p in Event.players.Where(x=>!slots.Contains(x))){
                int index=slots.IndexOf(null);
                if(index<0)slots.Insert(0,p);else slots[index]=p;
            }
            Event.players=slots.Where(x=>x!=null).ToArray();
        }
        Event.state="live";
        Event.startHeld=false;
        Event.start=Event.now;
        var list=new List<TourMatch>();
        void Add(string stage,int round,int index,int left,int right){
            bool seed=stage=="upper"&&round==1;
            list.Add(new TourMatch{
                id=list.Count+1,stage=stage,round=round,index=index,target=round==3?Event.finalFt:Event.ft,state="waiting",
                left=seed?Event.players[left-1].id:"",right=seed?Event.players[right-1].id:"",
                fromLeft=seed?0:left,fromRight=seed?0:right,gameWinners=Array.Empty<int>()
            });
        }
        Add("upper",1,1,1,8); Add("upper",1,2,4,5);
        Add("upper",1,3,2,7); Add("upper",1,4,3,6);
        Add("upper",2,1,1,2); Add("upper",2,2,3,4);
        Add("upper",3,1,5,6); Add("bronze",1,1,5,6);
        Event.matches=list.ToArray();
    }
    TourMatch Match(int id)=>id>0&&id<=Event.matches.Length?Event.matches[id-1]:null;
    static bool Over(TourMatch m)=>m.state=="done"||m.state=="bye";
    static string Other(TourMatch m,string id)=>id==m.left?m.right:m.left;
    static bool InPair(TourMatch m,string id)=>!string.IsNullOrEmpty(id)&&(m.left==id||m.right==id);
    static string Pick(TourMatch m,bool loser)=>!Over(m)?"":loser?Other(m,m.winner):m.winner;
    bool LocalSet(TourMatch m)=>Interactive&&Event.joined&&InPair(m,Local);
    static bool LocalReady(TourMatch m)=>m.left==Local?m.leftReady:m.rightReady;
    internal TourCall Prompt(){
        if(!Interactive||!Event.joined||AutoReady)return null;
        if(Event.state=="open"&&!Event.@checked)return new TourCall{
            id=Event.id,name=Event.name,now=Event.now,until=Event.start,state="check",startHeld=Event.startHeld
        };
        if(Event.state!="live")return null;
        var m=Event.matches.FirstOrDefault(x=>x.state=="called"&&LocalSet(x)&&!LocalReady(x));
        if(m==null||!entrant.online)return null;
        var opponent=Event.players.First(p=>p.id==Other(m,Local));
        bool left=m.left==Local;
        return new TourCall{
            id=Event.id,name=Event.name,now=Event.now,until=m.until,state=m.state,match=m.id,
            opponent=opponent.name,opponentId=opponent.id,target=m.target,maxPing=Event.maxPing,
            stage=m.stage,round=m.round,group=m.group,format=Event.format,finalStage=m.stage=="upper"&&m.round==3,
            table=m.table,reason=m.reason,myWins=left?m.leftWins:m.rightWins,otherWins=left?m.rightWins:m.leftWins,
            replayGame=m.reason=="replay"?m.gameWinners.Length+1:0
        };
    }
    void Stop(TourMatch m,string state,string reason=""){
        // Simulated network failure belongs to this game, not a future
        // opponent of the same player after a ruling or bracket rewrite.
        if(m.reason=="reconnect"||m.reason=="timeout"){
            foreach(var p in Event.players)if(InPair(m,p.id))p.online=true;
        }
        m.state=state;
        m.liveSince=0;
        m.reason=reason;
        m.leftReady=m.rightReady=false;
        m.table=remaining[m.id]=0;
        m.until=0;
    }
    static void Score(TourMatch m,int[] games){
        m.gameWinners=games;
        m.leftWins=games.Count(side=>side==1);
        m.rightWins=games.Length-m.leftWins;
    }
    void Win(TourMatch m,int side,string reason,bool wholeSet=false){
        if(wholeSet){
            // A technical result has no individual game history to rewind.
            m.leftWins=side==1?m.target:Math.Min(m.leftWins,m.target-1);
            m.rightWins=side==2?m.target:Math.Min(m.rightWins,m.target-1);
            m.gameWinners=Array.Empty<int>();
        }else Score(m,m.gameWinners.Concat(new[]{side}).ToArray());
        if(Math.Max(m.leftWins,m.rightWins)==m.target){
            m.winner=side==1?m.left:m.right;
            Stop(m,"done",reason);
        }else if(reason!="")Stop(m,"queued",reason);
        else remaining[m.id]=Span(m);
    }
    void Rewind(TourMatch m,int keep,string reason){
        Stop(m,"queued",reason);
        m.winner="";
        Score(m,m.gameWinners.Take(keep).ToArray());
        InvalidateDependents(m);
    }
    void InvalidateDependents(TourMatch m){
        // IDs are topological. Both the winner and loser routes of the
        // changed semifinal feed other matches. Leave the opposite half alone.
        var reset=new HashSet<int>{m.id};
        foreach(var next in Event.matches){
            if(!reset.Contains(next.fromLeft)&&!reset.Contains(next.fromRight))continue;
            reset.Add(next.id);
            Stop(next,"waiting");
            next.winner="";
            Score(next,Array.Empty<int>());
            next.left=next.right="";
        }
    }
    void Fill(TourMatch m){
        if(m.state=="waiting"){
            if(m.fromLeft>0){
                var a=Match(m.fromLeft);
                var b=Match(m.fromRight);
                m.left=Pick(a,m.stage=="bronze");
                m.right=Pick(b,m.stage=="bronze");
                if(!Over(a)||!Over(b))return;
            }
            m.state="queued";
        }
        if(Over(m))return;
        bool aOut=m.left==""||dq.Contains(m.left), bOut=m.right==""||dq.Contains(m.right);
        if(aOut||bOut){
            m.winner=aOut?(bOut?"":m.right):m.left;
            Stop(m,"bye","dq");
        }
    }
    void Call(TourMatch m){
        int free=Enumerable.Range(1,Event.tables).FirstOrDefault(n=>!Event.matches.Any(x=>x.table==n));
        if(free==0)return;
        m.table=free;
        m.state="called";
        remaining[m.id]=LocalSet(m)?ReadySeconds:CallSeconds;
    }
    void BeginPlay(TourMatch m){
        m.state="playing";
        m.reason="";
        m.until=0;
        m.liveSince=Event.now;
        remaining[m.id]=Span(m);
    }
    void Confirm(TourMatch m){
        if(m.left==Local)m.leftReady=true;else m.rightReady=true;
        if(m.leftReady&&m.rightReady)BeginPlay(m);
    }
    bool AutoConfirm(){
        if(!Interactive||!Event.joined||!AutoReady||!entrant.online)return false;
        if(Event.state=="open"&&!Event.@checked){
            Event.@checked=entrant.@checked=true;
            return true;
        }
        if(Event.state!="live")return false;
        var m=Event.matches.FirstOrDefault(x=>x.state=="called"&&LocalSet(x)&&!LocalReady(x));
        if(m==null)return false;
        Confirm(m);
        return true;
    }
    void Finish(){
        Event.state="done";
        Event.frozen=false;
        var final=Match(7);
        var bronze=Match(8);
        var places=new[]{final.winner,Pick(final,true),bronze.winner,Pick(bronze,true)}
            .Concat(Event.matches.Take(4).Reverse().Select(m=>Pick(m,true)))
            .Concat(Event.players.Select(p=>p.id)).Where(id=>id!=""&&!dq.Contains(id)).Distinct();
        int place=0;
        foreach(string id in places)Event.players.First(p=>p.id==id).place=++place;
    }
    void Refresh(){
        if(Interactive&&dq.Contains(Local))Event.joined=Event.@checked=entrant.@checked=false;
        if(Event.state=="live"||Event.state=="paused"){
            foreach(var m in Event.matches)Fill(m);
            if(Event.matches.All(Over))Finish();
            else if(Event.state=="live")
                foreach(var m in Event.matches.Where(x=>x.state=="queued").OrderBy(x=>x.id==7))Call(m);
        }
        AutoConfirm();
        foreach(var p in Event.players){
            var pair=Event.matches.FirstOrDefault(x=>!Over(x)&&x.state!="waiting"&&InPair(x,p.id));
            bool ready=pair!=null&&pair.state=="called"&&(p.id==pair.left?pair.leftReady:pair.rightReady);
            p.status=dq.Contains(p.id)?"dq":p.place>0?"done":ready?"ready":pair?.state??"waiting";
        }
        Event.revision++;
        Deadlines();
    }
    void Deadlines(){
        if(Event.state=="open"&&!Event.startHeld)Event.start=Event.now+startIn;
        foreach(var m in Event.matches)m.until=m.state=="called"?Event.now+remaining[m.id]:0;
    }
    bool Running(TourMatch m)=>m.state=="called"&&Event.state=="live"||
        m.state=="playing"&&!Event.frozen&&(Event.state=="live"||Event.state=="paused");
    int NextChange(TourMatch m){
        int left=remaining[m.id];
        if(m.state=="playing"||m.reason=="reconnect")return left;
        if(LocalSet(m)){
            bool botReady=m.left==Local?m.rightReady:m.leftReady;
            return botReady?left:left-(ReadySeconds-BotDelay);
        }
        return left-(!m.leftReady?3:!m.rightReady?1:0);
    }
    int NextChange(){
        if(Event.state=="open")return Event.startHeld?0:startIn;
        return Event.matches.Where(Running).Select(NextChange).DefaultIfEmpty(0).Min();
    }
    void Progress(TourMatch m,int seconds){
        int left=remaining[m.id]-=seconds;
        if(m.state=="called"){
            if(m.reason=="reconnect"){
                if(left==0){
                    m.state="review";m.reason="timeout";m.table=0;
                    m.leftReady=m.rightReady=false;
                }
            }else if(LocalSet(m)){
                if(left<=ReadySeconds-BotDelay){
                    if(m.left==Local)m.rightReady=true;else m.leftReady=true;
                }
                if(m.leftReady&&m.rightReady)BeginPlay(m);
                // The rehearsal has an automatic referee for missed calls.
                else if(left==0)Win(m,m.left==Local?2:1,"timeout",true);
            }else{
                m.leftReady=left<=3;
                m.rightReady=left<=1;
                if(left==0)BeginPlay(m);
            }
        }else if(left==0){
            Win(m,WinnerFor(m),"");
        }
    }
    void Advance(long seconds){
        // Process boundaries in chronological order even after a long inactive tab.
        while(seconds>0){
            int next=NextChange();
            if(next<=0){Event.now+=seconds;break;}
            int delta=(int)Math.Min(seconds,next);
            seconds-=delta;
            Event.now+=delta;
            if(Event.state=="open"){
                startIn-=delta;
                if(startIn==0)Start();
            }else{
                foreach(var m in Event.matches)if(Running(m))Progress(m,delta);
            }
            if(delta==next)Refresh();
        }
        Deadlines();
    }
    internal void Tick(long now){
        if(AutoConfirm())Refresh();
        if(now>Event.now)Advance(now-Event.now);
    }
    internal string Act(string op,long now,int match=0,string player="",int game=0,string text=""){
        Tick(now);
        bool open=Event.state=="open";
        if(Event.state=="cancelled"||Event.state=="done")return "tour_closed";
        switch(op){
            case "join":
            case "leave":
            case "check":
                if(!Interactive||dq.Contains(Local))return "tour_access";
                if(!open)return "tour_closed";
                if(op=="join"){
                    if(Event.joined)return "";
                    if(!registrationStarted){
                        registrationStarted=true;
                        startIn=RegistrationSeconds;
                        Event.start=Event.now+startIn;
                    }
                    Event.players=new[]{entrant}.Concat(Event.players).ToArray();
                    Event.count++;
                    Event.joined=true;
                }else if(op=="leave")Withdraw();
                else{
                    if(!Event.joined)return "tour_check";
                    Event.@checked=entrant.@checked=true;
                }
                break;
            case "ready":
                var call=Match(match);
                if(call==null||!LocalSet(call)||!entrant.online)return "tour_match";
                if(call.state=="playing")return "";
                if(Event.state!="live"||call.state!="called")return "tour_match";
                Confirm(call);
                break;
            case "role":
                var member=Event.players.FirstOrDefault(x=>x.id==player);
                if(member==null||dq.Contains(player)||text!=""&&text!="judge"&&text!="stream")return "tour_settings";
                member.role=text;
                break;
            case "step":
                int seconds=NextChange();
                if(seconds==0)return "tour_match";
                // Skip to the next transition without pushing the caller's clock forward.
                long clock=Event.now;
                Advance(seconds);
                Event.now=clock;
                // The caller's clock stays put even for matches that began
                // during this step. Carry the skipped time on every live feed.
                foreach(var active in Event.matches)
                    if(active.state=="playing")active.liveSince=Math.Max(0,active.liveSince-seconds);
                if(open)Event.start=clock;
                Deadlines();
                return "";
            case "freeze_start":
            case "unfreeze_start":
                if(!open||Event.startHeld==(op=="freeze_start"))return "tour_closed";
                Event.startHeld=!Event.startHeld;
                if(!Event.startHeld){
                    startIn=(int)Math.Max(0,Event.start-Event.now);
                    if(startIn==0)Start();
                }
                break;
            case "start":
                if(!open)return "tour_closed";
                Start();
                break;
            case "pause":
                if(Event.state!="live")return "tour_closed";
                Event.state="paused";
                break;
            case "freeze":
                if(open||Event.frozen)return "tour_closed";
                Event.state="paused";
                Event.frozen=true;
                foreach(var active in Event.matches)
                    if(active.state=="playing"||active.state=="called")Stop(active,"queued");
                break;
            case "resume":
                if(Event.state!="paused")return "tour_closed";
                Event.frozen=false;
                Event.state="live";
                break;
            case "cancel":
                Event.state="cancelled";
                Event.startHeld=Event.frozen=false;
                foreach(var active in Event.matches)if(!Over(active))Stop(active,"waiting");
                break;
            case "dq" when match==0:
                if(!Event.players.Any(p=>p.id==player)||dq.Contains(player))return "tour_match";
                if(open){
                    if(Event.count<=2)return "tour_small";
                    Event.count--;
                    Event.players.First(p=>p.id==player).@checked=false;
                }
                dq.Add(player);
                break;
            default:
                var m=Match(match);
                if(m==null||m.state=="waiting"||m.state=="bye"||dq.Contains(m.left)||dq.Contains(m.right))return "tour_match";
                bool done=m.state=="done";
                if(done&&op!="set_loss"&&op!="dq"&&op!="restart_set"&&!(op=="replay"&&game>0))return "tour_match";
                bool called=m.state=="called", playing=m.state=="playing";
                switch(op){
                    case "disconnect":
                        if(!playing||!InPair(m,player)||Event.state!="live")return "tour_match";
                        Event.players.First(x=>x.id==player).online=false;
                        m.state="called";m.reason="reconnect";m.liveSince=0;
                        remaining[m.id]=RecoverySeconds;
                        m.leftReady=m.left!=player&&(!LocalSet(m)||m.left!=Local);
                        m.rightReady=m.right!=player&&(!LocalSet(m)||m.right!=Local);
                        break;
                    case "reconnect":
                        if(!called||m.reason!="reconnect"||!InPair(m,player)||Event.state!="live")return "tour_match";
                        var p=Event.players.First(x=>x.id==player);
                        if(p.online)return "tour_match";
                        p.online=true;
                        if(!LocalSet(m)||player!=Local){
                            if(player==m.left)m.leftReady=true;else m.rightReady=true;
                            if(m.leftReady&&m.rightReady)BeginPlay(m);
                        }
                        break;
                    case "hold":
                        if(!called&&!playing&&m.state!="queued")return "tour_match";
                        Stop(m,"held");
                        break;
                    case "release":
                        if(m.state!="held")return "tour_match";
                        Stop(m,"queued",op);
                        break;
                    case "extend":
                        if(!called&&m.state!="review")return "tour_match";
                        Stop(m,"queued",op);
                        break;
                    case "dispute":
                        if(!called&&!playing)return "tour_match";
                        Stop(m,"review","dispute");
                        break;
                    case "award":
                    case "set_loss":
                    case "game_loss":
                    case "dq":
                        if(!InPair(m,player)||done&&player!=m.winner)return "tour_match";
                        string winner=op=="award"?player:Other(m,player);
                        if(done)InvalidateDependents(m);
                        if(op=="dq")dq.Add(player);
                        Win(m,winner==m.left?1:2,op,op!="game_loss");
                        break;
                    case "replay":
                    case "restart_set":
                        int played=m.gameWinners.Length;
                        if(game<0||game>played||op=="restart_set"&&game!=0)return "tour_match";
                        int keep=op=="restart_set"?0:game>0?game-1:played;
                        Rewind(m,keep,op);
                        break;
                    default:return "tour_settings";
                }
                break;
        }
        Refresh();
        return "";
    }

    internal static void SelfTest(){
        void Verify(bool value,string label){
            if(!value)throw new InvalidOperationException("Tournament demo: "+label);
        }
        var demo=new TournamentDemo(100);
        TourEvent e=demo.Event;
        TourMatch M(int id)=>demo.Match(id);
        void Do(string op,int id=0,string p="",int game=0){
            string error=demo.Act(op,e.now,id,p,game);
            Verify(error=="",op+" "+error);
        }
        void Reset(){
            demo=new TournamentDemo(100);
            e=demo.Event;
            Do("start");
        }
        void CheckDone(){
            Verify(e.state=="done"&&e.matches.All(Over),"unfinished bracket");
            Verify(e.players.Select(p=>p.place).OrderBy(n=>n).SequenceEqual(Enumerable.Range(1,8)),"unique places");
            Verify(e.players.Single(p=>p.place==1).id==M(7).winner&&e.players.Single(p=>p.place==3).id==M(8).winner,"medals");
            Verify(e.matches.All(m=>(m.gameWinners.Length==0?m.reason=="set_loss"||m.reason=="award":
                m.gameWinners.Count(x=>x==1)==m.leftWins&&m.gameWinners.Count(x=>x==2)==m.rightWins)&&
                Math.Max(m.leftWins,m.rightWins)==2&&m.table==0&&!m.live),"series totals");
        }
        Verify(e.id=="local-demo"&&e.start==130&&e.role=="owner"&&e.players.Length==8,"open");
        Do("freeze_start"); demo.Tick(200);
        Verify(e.state=="open"&&e.startHeld&&e.start==130,"start held");
        Do("unfreeze_start"); demo.Tick(201);
        Verify(e.state=="live"&&e.matches.Count(m=>m.state=="called")==4&&
            e.matches.Take(4).Select(m=>m.table).Distinct().Count()==4,"four calls");
        Do("step");
        Verify(e.now==201&&M(1).leftReady&&!M(1).rightReady,"step");
        Do("pause"); demo.Tick(300);
        Verify(M(1).state=="called"&&M(1).until==303,"paused timers");
        Do("resume"); demo.Tick(303);
        Verify(e.matches.Count(m=>m.state=="playing")==4,"parallel play");
        Do("pause"); demo.Tick(400);
        Verify(M(5).state=="queued"&&M(6).state=="queued","soft pause");
        Do("resume"); demo.Tick(1000); CheckDone();
        Verify(demo.Act("restart_set",e.now,7)=="tour_closed","finished tournament locked");
        Reset(); demo.Tick(255);
        Verify(M(7).state=="playing"&&M(8).state=="playing","parallel finals");
        int retained=M(1).gameWinners.Length-1;
        string independent=M(6).winner;
        Do("replay",1,game:retained+1);
        Verify(M(1).state=="called"&&M(1).gameWinners.Length==retained&&M(5).state=="waiting"&&
            M(6).winner==independent&&M(7).state=="waiting"&&M(8).state=="waiting"&&
            e.players.All(p=>p.place==0),"selective rewind");
        Do("set_loss",1,M(1).left); demo.Tick(375);
        Verify(M(1).winner==M(1).right&&M(1).gameWinners.Length==0,"set loss");
        Do("restart_set",8);
        Verify(M(8).gameWinners.Length==0&&M(7).state=="playing"&&M(7).gameWinners.Length==2,"final kept");
        demo.Tick(1600); CheckDone();
        Reset(); demo.Tick(255);
        string previous=M(1).winner;
        Verify(demo.Act("set_loss",255,1,Other(M(1),previous))=="tour_match","invalid penalty");
        Do("set_loss",1,previous);
        Verify(M(1).winner!=previous&&M(1).leftWins==1&&M(1).rightWins==2&&
            M(1).gameWinners.Length==0&&M(5).left==M(1).winner&&Over(M(6))&&!Over(M(8)),"flip winner");
        string removed=M(6).winner;
        Do("dq",6,removed);
        Verify(M(6).winner!=removed&&M(6).gameWinners.Length==0&&demo.Act("restart_set",255,6)=="tour_match","DQ locked");
        demo.Tick(999);
        Verify(e.state=="done"&&M(8).state=="bye"&&e.players.Single(p=>p.id==removed).place==0,"bronze after DQ");
        Reset(); demo.Tick(125);
        Do("freeze"); demo.Tick(500);
        Verify(e.frozen&&e.matches.All(m=>m.table==0)&&M(1).leftWins==1,"freeze");
        Do("resume"); demo.Tick(505); Do("hold",1);
        Verify(M(1).state=="held"&&M(1).leftWins==1,"hold in play");
        Do("release",1); Do("extend",1);
        Verify(M(1).until==510,"extend");
        Do("dispute",1);
        Verify(M(1).state=="review","dispute");
        Do("replay",1);
        Verify(M(1).leftWins==1,"replay keeps wins");
        Do("game_loss",1,M(1).left);
        Verify(M(1).leftWins==1&&M(1).rightWins==1,"game penalty");
        Verify(demo.Act("replay",e.now,1,game:3)=="tour_match"&&M(1).gameWinners.Length==2,"bad index");
        Do("replay",1,game:2);
        Verify(M(1).leftWins==1&&M(1).rightWins==0,"numbered rewind");
        Do("award",1,M(1).right);
        Verify(M(1).winner==M(1).right,"award");
        Do("dq",2,M(2).left);
        Verify(M(2).winner==M(2).right,"DQ");
        demo.Tick(1000);
        Verify(e.state=="done"&&e.players.Single(p=>p.id==M(2).left).place==0,"DQ excluded");
        Reset(); Do("cancel"); demo.Tick(999);
        Verify(e.state=="cancelled"&&demo.Act("start",999)=="tour_closed","cancel");
        Reset();
        for(int i=0;i<80&&e.state!="done";i++)Do("step");
        CheckDone();
        // Each run uses a private virtual clock. No WPF, disk or server.
        Reset();demo.TakeSeat();
        Verify(e.joined&&e.@checked&&demo.Prompt().until==130,"take seat");
        Do("ready",1);demo.Tick(103);
        Verify(M(1).state=="playing","take seat started");
        Reset();demo.Tick(102);demo.TakeSeat();
        Verify(M(1).leftReady&&!M(1).rightReady&&demo.Prompt()==null,"retained ready");
        demo.Tick(104);Verify(M(1).state=="playing","take seat automated opponent");
        Reset();demo.Tick(130);demo.TakeSeat();
        Verify(M(1).state=="playing"&&M(1).leftWins==1,"take running seat");
        Reset();Do("dq",1,Local);demo.TakeSeat();Verify(!e.joined,"no expelled seat");
        void Registration(){
            demo=new TournamentDemo(100,null,true);
            e=demo.Event;
            Verify(demo.Interactive&&e.count==7&&!e.joined&&demo.Prompt()==null,"empty slot");
            Verify(demo.Act("check",100)=="tour_check","not registered");
            Do("join");
            var check=demo.Prompt();
            Verify(e.count==8&&check.state=="check"&&check.until-check.now==60&&e.joined&&!e.@checked,"registration");
        }
        void PlayerRun(){
            Registration();
            Do("check"); Do("start");
            var first=demo.Prompt();
            Verify(first.match==1&&first.target==2&&first.table==1&&first.until-first.now==30&&
                   first.opponent=="Spark"&&first.stage=="upper"&&!first.finalStage,"first call");
        }
        Registration();
        Do("join"); Do("check");
        Verify(e.count==8&&e.@checked&&demo.Prompt()==null,"no duplicate");
        Do("leave");Do("leave");
        Verify(e.count==7&&!e.joined&&!e.@checked&&!e.players.Any(x=>x.id==Local),"withdrawal");
        Do("join");Do("freeze_start");demo.Tick(180);
        Verify(demo.Prompt().startHeld&&e.state=="open","check on held start");
        Do("check");Do("unfreeze_start");
        Verify(e.state=="live"&&e.joined&&demo.Prompt().state=="called","held confirmation");
        Registration();
        demo.Tick(160);
        Verify(e.state=="live"&&!e.joined&&e.count==8&&!e.players.Any(x=>x.id==Local)&&
               M(1).left=="demo-9"&&demo.Prompt()==null,"alternate takes no-show seat");
        demo.Tick(1000);CheckDone();
        PlayerRun();
        Verify(demo.Act("ready",100,2)=="tour_match","other pair protected");
        demo.Tick(102);
        Verify(!M(1).leftReady&&M(1).rightReady,"opponent ready");
        Do("pause");demo.Tick(200);
        Verify(demo.Prompt()==null&&M(1).until==228,"no calls while paused");
        Do("resume");demo.Tick(228);
        Verify(M(1).winner==M(1).right&&M(1).reason=="timeout"&&M(1).rightWins==2&&
               demo.Act("ready",228,1)=="tour_match","no-show ruling");
        PlayerRun();
        Do("ready",1);
        Verify(M(1).leftReady&&!M(1).rightReady&&demo.Prompt()==null,"confirmed");
        demo.Tick(122);
        Verify(M(1).state=="playing"&&M(1).leftWins==1,"first game");
        Do("disconnect",1,Local);
        Verify(M(1).until==137&&!e.players[0].online&&demo.Prompt()==null,"disconnect");
        demo.Tick(136);Do("reconnect",1,Local);
        Verify(demo.Prompt().reason=="reconnect"&&demo.Prompt().myWins==1,"reconnect prompt");
        Do("ready",1);
        Verify(M(1).state=="playing"&&M(1).leftWins==1&&M(1).until==0,"reconnected");
        Do("disconnect",1,M(1).right);
        Verify(demo.Prompt().reason=="reconnect"&&demo.Prompt().until==151,"opponent drop");
        Do("ready",1);demo.Tick(151);
        Verify(M(1).state=="review"&&M(1).table==0&&M(1).leftWins==1&&M(1).rightWins==0&&
               demo.Act("reconnect",151,1,M(1).right)=="tour_match","judge receives timeout");
        Do("extend",1);
        Verify(e.players.All(x=>x.online)&&demo.Prompt().reason=="extend","review extended");
        Do("replay",1);
        Verify(demo.Prompt().reason=="replay"&&demo.Prompt().replayGame==2,"current game notice");
        Do("replay",1,game:1);
        Verify(demo.Prompt().replayGame==1&&demo.Prompt().myWins==0,"numbered replay notice");
        Do("restart_set",1);
        Verify(demo.Prompt().reason=="restart_set"&&demo.Prompt().replayGame==0,"reset notice");
        Do("game_loss",1,Local);
        Verify(demo.Prompt().reason=="game_loss"&&demo.Prompt().otherWins==1,"technical game");
        Do("dq",1,Local);
        Verify(!e.joined&&!e.@checked&&demo.Prompt()==null&&M(1).winner==M(1).right,"local DQ");
        Reset();
        Verify(demo.Act("role",100,player:M(1).left,text:"judge")==""&&e.players[0].role=="judge","judge");
        Verify(demo.Act("role",100,player:M(1).left,text:"stream")==""&&e.players[0].role=="stream","streamer");
        Verify(demo.Act("role",100,player:M(1).left,text:"owner")=="tour_settings","bad role");
        Do("role",p:M(1).left);
        Verify(e.players[0].role=="","role withdrawn");
        demo.Tick(125);Do("disconnect",1,M(1).left);
        demo.Tick(139);Do("reconnect",1,M(1).left);
        Verify(M(1).state=="playing"&&M(1).leftWins==1&&e.players.All(x=>x.online),"restored");
        Do("disconnect",1,M(1).right);demo.Tick(154);
        Verify(M(1).state=="review"&&M(1).reason=="timeout","late return");
        Do("replay",1);demo.Tick(1000);CheckDone();
        PlayerRun();
        Do("award",1,Local);Do("award",2,M(2).right);
        Verify(demo.Prompt().match==5,"semifinal prompt");
        Do("award",5,M(5).right); Do("award",3,M(3).left); Do("award",4,M(4).left);
        Do("award",6,M(6).left);
        Verify(demo.Prompt().stage=="bronze"&&demo.Prompt().match==8,"bronze prompt");
        Do("award",8,Local);Do("award",7,M(7).left);
        Verify(e.players[0].place==3,"bronze podium");
        PlayerRun();
        Do("award",1,Local); Do("award",2,M(2).left);Do("award",5,Local);
        Do("award",3,M(3).left);Do("award",4,M(4).left);Do("award",6,M(6).left);
        Verify(demo.Prompt().finalStage&&demo.Prompt().match==7,"final prompt");
        Do("restart_set",1);
        Verify(M(7).state=="waiting"&&demo.Prompt().match==1,"withdraw final call");
        demo.AutoReady=true;demo.Tick(1500);CheckDone();
        Registration();demo.AutoReady=true;demo.Tick(1100);CheckDone();
        Verify(e.joined&&e.players.Any(x=>x.id==Local),"automatic check-in");
        for(int tables=1;tables<=4;tables++)for(int ft=1;ft<=3;ft++)for(int final=1;final<=3;final++){
            Registration();
            Verify(demo.Configure(0,1,1)=="tour_settings"&&demo.Configure(4,4,0)=="tour_settings"&&
                demo.Configure(tables,ft,final)==""&&e.tables==tables,"configure");
            Do("check");Do("start");
            Verify(demo.Configure(1,1,1)=="tour_closed"&&M(7).target==final&&M(8).target==ft,"locked configuration");
            for(int i=0;i<180&&e.state!="done";i++){
                var active=e.matches.Where(m=>m.table>0).ToArray();
                Verify(active.Length<=tables&&active.Select(x=>x.table).Distinct().Count()==active.Length&&active.All(x=>x.liveSince<=e.now),"table capacity and clocks");
                var call=demo.Prompt();
                if(call!=null)Do("ready",call.match);else Do("step");
            }
            Verify(e.state=="done"&&e.matches.All(m=>m.state=="done"&&Math.Max(m.leftWins,m.rightWins)==m.target&&
                m.gameWinners.Length==m.leftWins+m.rightWins)&&e.players.Select(p=>p.place).Distinct().Count()==8,
                "complete configured bracket");
        }
    }
}
}
