using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;

namespace Next {
internal sealed partial class Shell {
    // All ids are local to this run. Never call TourSend, TourTab or consult the
    // logged-in account. A fresh event reuses the same id but is a new object.
    sealed class DemoSocialState {
        internal TourEvent Cup;
        internal readonly List<ChatLine> Public=new List<ChatLine>(),Players=new List<ChatLine>();
        internal readonly Dictionary<string,string> Drafts=new Dictionary<string,string>();
        internal readonly Dictionary<string,long> SendAfter=new Dictionary<string,long>();
        internal readonly Dictionary<string,Queue<KeyValuePair<long,string>>> Recent=new Dictionary<string,Queue<KeyValuePair<long,string>>>();
        internal readonly Dictionary<int,string> Sets=new Dictionary<int,string>();
        internal readonly HashSet<string> Confirmed=new HashSet<string>();
        internal string Identity="",State="";
        internal bool Private;
        internal long Seq,Finished;
        internal void Add(bool restricted,string text,string author="",int avatar=-1){
            var rows=restricted?Players:Public;
            rows.Add(new ChatLine{id=++Seq,ts=Cup.now,name=author,avatar=avatar,text=text});
            if(rows.Count>25)rows.RemoveAt(0);
        }
    }
    DemoSocialState demoSocial;
    TextBox demoChatEntry;
    DockPanel demoChatPane;
    StackPanel demoChatLines;
    ScrollViewer demoChatScroll;
    string demoChatKey="";
    long demoChatLast;
    bool DemoPrivateAccess(TourEvent e)=>DemoStaff&&DemoIdentity==e.owner||
        DemoParticipant&&e.players.Any(p=>p.id==DemoIdentity&&p.@checked&&!p.listed&&p.status!="dq");
    void DemoClearEditor(){
        var editor=demoChatEntry;
        demoChatEntry=null;
        if(editor!=null){editor.IsEnabled=false;editor.Clear();}
        demoChatLines?.Children.Clear();
        demoChatKey="";demoChatLast=0;
        demoChatPane=null;demoChatLines=null;demoChatScroll=null;
    }
    void DemoSocialClear(){
        DemoClearEditor();
        demoSocial=null;
    }
    void DemoSocialSync(TourEvent e){
        if(!InDemo(e))return;
        if(!ReferenceEquals(demoSocial?.Cup,e)){
            DemoSocialClear();
            demoSocial=new DemoSocialState{Cup=e};
        }
        var log=demoSocial;
        if(log.Identity!=DemoIdentity||log.Private&&!DemoPrivateAccess(e)){
            DemoClearEditor();
            log.Identity=DemoIdentity;log.Private=false;
        }
        var state=e.state+(e.frozen?"/frozen":e.startHeld?"/held":"");
        bool changed=log.State!=state;
        if(changed){
            bool starting=log.State==""||log.State.StartsWith("open");
            log.State=state;
            if(e.state=="done")log.Finished=e.now;
            else if(e.state=="open"){
                log.Add(false,e.startHeld?TT("Организатор отложил старт.","The organizer put the start on hold."):
                    TT("Регистрация открыта.","Registration is open."));
            }else if(e.state=="live")
                log.Add(false,starting?TT("Турнир начался. Сетка готова.","The tournament has started. The bracket is ready."):
                    TT("Турнир продолжается.","The tournament has resumed."));
            else if(e.state=="paused")
                log.Add(false,e.frozen?TT("Все бои приостановлены.","All matches have been paused."):
                    TT("Вызовы приостановлены. Начатые бои продолжаются.","Calls paused. Active games continue."));
            else if(e.state=="cancelled")log.Add(false,TT("Турнир отменён.","Tournament cancelled."));
        }
        var checkedIn=e.players.Where(p=>p.@checked&&!p.listed&&p.status!="dq").ToArray();
        if(e.state=="open"&&checkedIn.Any(p=>!log.Confirmed.Contains(p.id)))
            log.Add(true,TT("Подтвердили участие   ","Checked in   ")+checkedIn.Length+" / "+e.capacity);
        log.Confirmed.Clear();
        foreach(var p in checkedIn)log.Confirmed.Add(p.id);
        foreach(var m in e.matches){
            var key=string.Join("/",m.state,m.left,m.right,m.leftWins,m.rightWins,m.reason,m.table);
            if(log.Sets.TryGetValue(m.id,out var last)&&last==key)continue;
            log.Sets[m.id]=key;
            if(e.state=="cancelled")continue;
            var duel=TourName(e,m.left)+"  "+m.leftWins+" : "+m.rightWins+"  "+TourName(e,m.right);
            var pair=TourName(e,m.left)+"  vs  "+TourName(e,m.right);
            var title=m.table>0?Lang.Get("Стол")+" "+m.table:TT("Матч #","Match #")+m.id;
            string line=title+"  ·  ";
            if(m.state=="called"){
                string reason=m.reason=="replay"?TT("Переигровка с игры №","Replay from game ")+(m.gameWinners.Length+1):
                    m.reason=="reconnect"?TT("Обрыв связи","Connection lost"):
                    m.reason=="restart_set"?TT("Серия начата заново","Set restarted"):
                    m.reason=="game_loss"?TourReason(m.reason):
                    m.reason=="extend"?TT("Новый вызов","New call"):TT("Вызов","Called");
                log.Add(true,line+reason+"   ·   "+(m.leftWins+m.rightWins>0?duel:pair));
            }
            else if(m.state=="playing")log.Add(false,line+duel);
            else if(m.state=="done"){
                string reason=m.reason=="award"?TT("Решение судьи","Referee decision"):
                    m.reason=="dq"||m.reason=="set_loss"||m.reason=="game_loss"||m.reason=="timeout"?TourReason(m.reason):"";
                log.Add(false,line+duel+(reason==""?"":"   ·   "+reason));
            }else if(m.state=="bye"&&m.winner!="")
                log.Add(false,line+TourName(e,m.winner)+TT(" проходит дальше."," advances."));
            else if(m.state=="review"||m.state=="held")log.Add(true,line+TourStatus(m.state)+"   ·   "+pair);
        }
        if(changed&&e.state=="done"){
            var winner=e.players.FirstOrDefault(p=>p.place==1);
            if(winner!=null)log.Add(false,TT("Победитель турнира   ·   ","Champion   ·   ")+winner.name);
        }
        DemoAudience(e);
    }
    void DemoAudience(TourEvent e){
        var crowd=new List<TourSpectator>();
        void Add(string id,string name,string country,int avatar,TourMatch match){
            crowd.Add(new TourSpectator{id=id,name=name,country=country,avatar=avatar,
                status=match==null?"viewing":"watching",match=match?.id??0});
            if(match!=null)match.watchers++;
        }
        foreach(var m in e.matches)m.watchers=0;
        if(e.state!="cancelled"){
            // Four virtual guests always follow active tables, also when the
            // bracket narrows to the two medal matches or one remaining table.
            var live=e.matches.Where(m=>m.state=="playing").OrderBy(m=>m.table).ToArray();
            TourMatch Follow(int n)=>live.Length==0?null:live[n%live.Length];
            Add("demo-guest-1","Vinyl","US",1,Follow(0));
            Add("demo-guest-2","Tora","JP",3,Follow(1));
            Add("demo-guest-3","Arcade","FR",7,Follow(2));
            Add("demo-guest-4","Mint","GB",9,Follow(3));
            if(!DemoParticipant&&!e.players.Any(x=>x.id==DemoIdentity&&!x.online)){
                var p=e.players.FirstOrDefault(x=>x.id==DemoIdentity);
                var name=DemoIdentity==e.owner?TourRole("owner"):p?.name??(DemoIdentity=="demo-1"?"Skyline":TT("Зритель","Viewer"));
                Add(DemoIdentity,name,p?.country??"",p?.avatar??-1,
                    DemoWatching?live.FirstOrDefault(m=>m.id==demoMain):null);
            }
        }
        e.spectators=crowd.OrderBy(s=>s.match==0?int.MaxValue:s.match).ToArray();
        e.spectatorCount=e.spectators.Length;
    }

    bool DemoCanWrite(TourEvent e)=>e.state!="cancelled"&&(e.state!="done"||DemoNow<demoSocial.Finished+900)&&
        !e.players.Any(p=>p.id==DemoIdentity&&!p.online);
    // Keep moderation local, using the same limits as the master's public chat.
    string DemoMessageError(string message,string key){
        string visible=message.Replace("\u200d","");
        if(string.IsNullOrWhiteSpace(visible)||message.Length>240||
            Regex.IsMatch(visible,@"[\p{Cc}\p{Cf}\p{Zl}\p{Zp}]"))return "invalid_message";
        if(TextPolicy.Blocked(message))return "blocked_message";
        long ms=age.ElapsedMilliseconds;
        if(demoSocial.SendAfter.TryGetValue(DemoIdentity,out long after)&&ms<after)return "rate_limited";
        string text=Regex.Replace(visible.Normalize(NormalizationForm.FormKC).ToLowerInvariant(),@"\s+"," ");
        if(!demoSocial.Recent.TryGetValue(key,out var recent))
            demoSocial.Recent[key]=recent=new Queue<KeyValuePair<long,string>>();
        while(recent.Count>0&&ms-recent.Peek().Key>=8000)recent.Dequeue();
        if(recent.Count>=5||recent.Any(x=>x.Value==text)||Regex.IsMatch(text,@"(.)\1{14}"))return "chat_spam";
        recent.Enqueue(new KeyValuePair<long,string>(ms,text));
        demoSocial.SendAfter[DemoIdentity]=ms+750;
        return "";
    }
    void DemoRenderLines(List<ChatLine> lines,bool sent=false){
        long last=lines.Count==0?-1:lines[lines.Count-1].id;
        if(demoChatLast==last)return;
        demoChatLast=last;
        bool tail=sent||demoChatScroll.ScrollableHeight-demoChatScroll.VerticalOffset<3;
        double y=demoChatScroll.VerticalOffset;
        long first=lines.Count==0?-1:lines[0].id;
        foreach(FrameworkElement row in demoChatLines.Children)
            if(row.Tag is long old&&old<first)y-=row.ActualHeight;
        demoChatLines.Children.Clear();
        foreach(var line in lines){
            var stamp=TourDate(line.ts).ToString("HH:mm");
            bool system=line.name=="";
            var text=TL("",system?13:14,system?Dim54:White54,false,true);
            text.Inlines.Add(new Run(stamp+"  "){Foreground=BrushOf(Dim54),FontSize=12});
            if(!system)text.Inlines.Add(new Run(line.name+"  "){Foreground=BrushOf(Ice54),FontWeight=FontWeights.SemiBold});
            AppendMessage(text,line.text,stamp+" "+line.name+" ");
            FrameworkElement avatar=system?(FrameworkElement)TL("  ◆",12,Gold54):TreeAvatar(new TourPlayer{avatar=line.avatar},22);
            var row=TG("28 *",avatar,TM(text,2,3,7,3));
            row.MinHeight=26;row.Tag=line.id;
            demoChatLines.Children.Add(row);
        }
        if(lines.Count==0)demoChatLines.Children.Add(TM(TL(TT("Здесь пока нет сообщений","No messages yet"),13,Dim54),5,7));
        if(tail)demoChatScroll.ScrollToBottom();
        else demoChatScroll.ScrollToVerticalOffset(Math.Max(0,y));
    }
    FrameworkElement DemoChat(TourEvent e,bool compact=false){
        var log=demoSocial;
        bool dual=DemoPrivateAccess(e)&&!compact;
        bool restricted=dual&&log.Private;
        bool open=DemoCanWrite(e);
        string identity=DemoIdentity;
        string draft=identity+(restricted?"/players":"/public");
        string key=draft+"/"+dual+"/"+compact+"/"+open+"/"+Lang.Code+"/"+Palette.Current;
        var rows=restricted?log.Players:log.Public;
        bool Valid()=>InDemo(e)&&demoSocial==log&&identity==DemoIdentity&&demoChatKey==key&&
            (!restricted||DemoPrivateAccess(e))&&(compact?demoPanel=="live":demoPanel=="overview"||demoPanel=="chat");
        if(demoChatKey!=key)DemoClearEditor();
        if(demoChatPane==null){
            demoChatKey=key;
            var channels=TH();
            if(dual){
                void Tab(bool players,string caption){
                    var tab=TLink(caption,()=>{
                        if(!Valid()||players==restricted||!DemoPrivateAccess(e))return;
                        log.Private=players;
                        TourRender(true);
                        demoChatEntry?.Focus();
                    },players==restricted);
                    tab.Height=28;tab.FontSize=13;tab.Padding=new Thickness(10,0,10,0);
                    AutomationProperties.SetAutomationId(tab,players?"DemoChat_players":"DemoChat_public");
                    channels.Children.Add(tab);
                }
                Tab(false,TT("Общий","Public"));
                Tab(true,TT("Участники","Players"));
            }else channels.Children.Add(TL(TT("Общий чат","Public chat"),14,Gold54,true));
            var note=TL(!open?TT("Только чтение","Read only"):compact?"":restricted?
                TT("Для игроков и организатора","Players and organizer only"):TT("Виден всем в турнире","Visible to everyone in the event"),12,Dim54);
            var heading=TM(TG("Auto *",channels,TM(note,6)),2,5,4,3);
            demoChatLines=new StackPanel();
            demoChatScroll=TScroll(demoChatLines);
            AutomationProperties.SetAutomationId(demoChatScroll,"DemoChatMessages");
            FrameworkElement footer=null;
            if(open){
                var editor=demoChatEntry=TourInput(log.Drafts.TryGetValue(draft,out var saved)?saved:"",240);
                editor.Height=34;
                AutomationProperties.SetAutomationId(editor,"DemoChatSay");
                AutomationProperties.SetName(editor,restricted?TT("Чат участников","Player chat"):TT("Общий чат","Public chat"));
                var hint=TL("",12,Red54,false,true);
                hint.Visibility=Visibility.Collapsed;
                editor.TextChanged+=(s,k)=>{
                    if(editor!=demoChatEntry||!Valid())return;
                    log.Drafts[draft]=editor.Text;
                    hint.Visibility=Visibility.Collapsed;
                };
                void Submit(){
                    if(!Valid()||editor!=demoChatEntry||!editor.IsEnabled||string.IsNullOrWhiteSpace(editor.Text))return;
                    if(!DemoCanWrite(e)){TourRender(true);return;}
                    string text=editor.Text.Trim(),error=DemoMessageError(text,draft);
                    if(error!=""){
                        hint.Text=TourError(error);hint.Visibility=Visibility.Visible;
                        editor.Focus();return;
                    }
                    var player=e.players.FirstOrDefault(x=>x.id==identity);
                    var viewer=e.spectators.FirstOrDefault(x=>x.id==identity);
                    log.Add(restricted,text,player?.name??viewer?.name??TT("Зритель","Viewer"),player?.avatar??viewer?.avatar??-1);
                    editor.Clear();editor.Focus();DemoRenderLines(rows,true);
                }
                editor.KeyDown+=(s,k)=>{if(k.Key==Key.Enter){Submit();k.Handled=true;}};
                var send=TA(compact?"➤":TT("Отправить","Send"),Submit,true);
                send.Height=34;send.Margin=new Thickness(0);send.ToolTip=TT("Отправить","Send");
                AutomationProperties.SetName(send,send.ToolTip.ToString());
                AutomationProperties.SetAutomationId(send,"DemoChatSend");
                footer=TM(TS(hint,TG("* Auto",TM(editor,0,0,8),send)),0,5);
            }
            demoChatPane=TD(heading,demoChatScroll,footer);
        }
        DemoRenderLines(rows);
        if(demoChatPane.Parent is Border former)former.Child=null;
        return new Border{Child=demoChatPane};
    }

    static IEnumerable<TourPlayer> DemoSortedPlayers(TourEvent e)=>e.players
        .OrderBy(x=>x.place>0?x.place:int.MaxValue).ThenBy(x=>x.status=="dq")
        .ThenBy(x=>x.listed).ThenByDescending(x=>x.elo);
    static string DemoPlayerLabel(TourEvent e,TourPlayer p){
        if(p.status=="dq")return TourStatus("dq");
        if(p.place>0)return "#"+p.place;
        if(!p.online)return TourStatus("offline");
        if(p.listed)return TourStatus("waitlist");
        if(e.state=="open")return p.@checked?TT("Подтверждён","Checked in"):TourStatus("registered");
        if(e.state=="cancelled")return "—";
        return TourStatus(p.status);
    }
    static string DemoPlayerColor(TourPlayer p)=>p.place>0&&p.place<4?Gold54:
        p.status=="review"||p.status=="dq"?Red54:!p.online?Dim54:
        p.status=="playing"||p.status=="ready"?Green54:Ice54;
    static TourMatch DemoActivePair(TourEvent e,string id)=>e.matches.FirstOrDefault(m=>
        DemoActive(m)&&(m.left==id||m.right==id));

    // The mini-roster and full roster share the same simulated audience. Rows
    // link only to a currently active local match, never to an online profile.
    FrameworkElement DemoPersonRow(TourPlayer person,string state,string tone,TourMatch match){
        bool me=person.id==DemoIdentity;
        var name=TL(person.name,14,me?Gold54:White54,true);
        var flag=string.IsNullOrEmpty(person.country)?null:CountryFlag(person.country,16);
        var row=TG("34 "+(flag==null?"0":"20")+" * Auto",TreeAvatar(person,27),flag,name,TM(TL(state,12,tone),5));
        row.Height=36;row.ToolTip=person.name+(me?" "+Lang.Get("(вы)"):"")+"   ·   "+state;
        if(match==null)return row;
        var link=TourSmallLink("",()=>DemoChoose(match));
        link.Height=36;link.Padding=new Thickness(0);link.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        link.ToolTip=row.ToolTip+"   ·   "+Lang.Get("Смотреть бой");
        AutomationProperties.SetAutomationId(link,"DemoFollow_"+person.id);
        AutomationProperties.SetName(link,link.ToolTip.ToString());
        var layer=new Grid();
        row.IsHitTestVisible=false;layer.Children.Add(link);layer.Children.Add(row);
        return layer;
    }
    FrameworkElement DemoSpectators(TourEvent e){
        var guests=new StackPanel();
        foreach(var s in e.spectators){
            var m=e.matches.FirstOrDefault(x=>x.id==s.match&&DemoActive(x));
            string state=m==null?TT("В обзоре","Viewing"):Lang.Get("Стол")+" "+m.table;
            var person=new TourPlayer{id=s.id,name=s.name,country=s.country,avatar=s.avatar};
            guests.Children.Add(DemoPersonRow(person,state,m==null?Dim54:Green54,m));
        }
        if(e.spectators.Length==0)guests.Children.Add(TL(TT("Пока нет зрителей","No spectators yet"),13,Dim54));
        var heading=TH(TL(TT("Зрители","Spectators"),15,White54,true),
            TM(TL(e.spectatorCount.ToString(),14,Ice54,true),8));
        return TD(TM(heading,4,8,0,6),tourViewersList=TScroll(guests));
    }
    FrameworkElement DemoRoster(TourEvent e){
        var players=new StackPanel();
        foreach(var p in DemoSortedPlayers(e)){
            var match=DemoActivePair(e,p.id);
            var state=DemoPlayerLabel(e,p)+(match==null?"":"  #"+match.id);
            players.Children.Add(DemoPersonRow(p,state,DemoPlayerColor(p),match));
        }
        var all=TourSmallLink(TT("Все  ↗","All  ↗"),()=>{if(InDemo(e))DemoTab("players");});
        AutomationProperties.SetAutomationId(all,"DemoPeopleAll");
        var heading=TG("* Auto",TH(TL(TT("Участники","Players"),15,White54,true),
            TM(TL(e.players.Length.ToString(),14,Ice54,true),8)),all);
        var body=new Grid();
        body.RowDefinitions.Add(new RowDefinition{Height=new GridLength(5,GridUnitType.Star)});
        body.RowDefinitions.Add(new RowDefinition{Height=new GridLength(3,GridUnitType.Star)});
        body.Children.Add(TD(TM(heading,4,0,0,6),tourPlayersList=TScroll(players)));
        var audience=TourDivider(DemoSpectators(e));
        Grid.SetRow(audience,1);body.Children.Add(audience);
        return TourDivider(TM(body,12,1,0,0),1,0);
    }
    FrameworkElement DemoPeople(TourEvent e){
        var rows=new StackPanel();
        bool admin=DemoStaff&&e.state!="done"&&e.state!="cancelled";
        foreach(var p in DemoSortedPlayers(e)){
            var m=DemoActivePair(e,p.id);
            bool me=DemoIdentity==p.id;
            var actions=TH();
            if(m!=null){
                var watch=TourSmallLink(Lang.Get("Стол")+" "+m.table+"  ▶",()=>DemoChoose(m));
                watch.ToolTip=Lang.Get("Смотреть бой");
                AutomationProperties.SetAutomationId(watch,"DemoPlayerWatch_"+p.id);
                actions.Children.Add(watch);
            }
            if(admin&&p.status!="dq"){
                var manage=TourSmallLink(TT("Управление","Manage"),()=>{
                    if(!InDemo(e)||!DemoStaff||e.state=="done"||e.state=="cancelled")return;
                    managePick=p.id;managePickEvent=e.id;
                    DemoTab("staff");
                });
                AutomationProperties.SetAutomationId(manage,"DemoPlayerManage_"+p.id);
                actions.Children.Add(manage);
            }
            string role=TourRole(p.role);
            if(role=="")role=p.status=="dq"?TT("Дисквалификация","Disqualified"):
                p.listed?TourStatus("waitlist"):TT("Участник","Player");
            var name=TL(p.name+(me?" "+Lang.Get("(вы)"):""),16,me?Gold54:White54,true);
            string state=DemoPlayerLabel(e,p);
            if(p.place>0)state=TT("Место ","Place ")+p.place;
            var line=TG("39 36 48 * 129 Auto",TL(Tier(p.elo),16,Ice54,true),
                string.IsNullOrEmpty(p.country)?null:CountryFlag(p.country,23),
                TreeAvatar(p,36),TS(name,TL(role,12,Dim54)),TL(state,14,DemoPlayerColor(p),true),actions);
            var card=TB(line,Surface54,9,7,me?Gold54:Line54);
            AutomationProperties.SetAutomationId(card,"DemoPlayer_"+p.id);
            rows.Children.Add(TM(card,0,0,5,6));
        }
        var organizer=TM(TL(TT("Организатор   ·   ","Organizer   ·   ")+e.ownerName,14,Gold54,true),4,7,0,11);
        return TG("* 14 255",TD(organizer,tourScroll=TScroll(rows)),null,TourDivider(TM(DemoSpectators(e),12),1,0));
    }
}
}
