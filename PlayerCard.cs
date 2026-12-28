using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Next {
internal sealed partial class Shell {
    static string CardLabel(string ru,string en)=>Lang.Code=="ru"?ru:en;
    // Visibility only. Continue reporting confirmed fighter pairs and avatar progress.
    static readonly bool ShowFighterStats=false;
    const int CardPageSize=10;
    const int CardHeight=642,CardReplayColumn=6;
    const string CardWhite=Primer.Text, CardRose=Primer.Loss;
    static readonly CultureInfo CardRussian=CultureInfo.GetCultureInfo("ru-RU");
    string cardAlias="";
    int cardRevision;
    PlayerDialog card;
    bool CardLoaded=>card!=null&&card.Loaded;
    int CardCount=>card?.Rows.Children.Count??0;
    int CardOffset=>card?.Offset??0;
    bool CardHasMore=>CardLoaded&&card.More;

    sealed class PlayerDialog {
        public readonly UIElement ReturnTo=Keyboard.FocusedElement as UIElement;
        public readonly Grid Shade=new Grid{Background=BrushOf("#BC0D0816")};
        public readonly Image Head=ProfileImage(null,66);
        public readonly ContentControl Flag=new ContentControl{VerticalAlignment=VerticalAlignment.Center};
        public readonly Border Badge=new Border{Margin=new Thickness(0,0,9,0)};
        public readonly ContentControl Presence=new ContentControl{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(18,0,0,0)};
        public readonly TextBlock Name=ProfileText("",24,CardWhite,true),
            Scope=ProfileText("",14,ProfileDim,true),Page=ProfileText("",15,ProfileDim),
            Hint=ProfileText("",17,ProfileDim);
        public readonly ResultsByMode Stats=new ResultsByMode();
        public readonly AccountIdButton AccountId=new AccountIdButton("PlayerAccountId");
        public string PageAccountId;
        public readonly StackPanel Rows=new StackPanel();
        public readonly ScrollViewer Scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false};
        public Border Panel,Columns;
        public DockPanel Bar;
        public Grid History;
        public Button BattlesButton,FightersButton;
        public readonly TextBlock ExitInfo=ProfileText("",14,ProfileDim,true);
        public readonly DockPanel Breakdown=new DockPanel{Visibility=Visibility.Collapsed};
        public bool Characters;
        public PlayerPage Results;
        public Button Close,Previous,Next,Retry,Watch,Message,Friend,LiveWatch,Challenge;
        public Border LivePanel;
        public LiveMatch Match;
        public readonly TextBlock LiveMode=ProfileText("",14,ProfileDim,true),
            LiveLeft=ProfileText("",18,CardWhite,true),LiveRight=ProfileText("",18,CardWhite,true),
            LiveScore=ProfileText("",23,ProfileAccent,true);
        public int Wins=-1,Losses=-1,LobbyWins=-1,LobbyLosses=-1,Legacy=-1,Offset;
        public bool IsHistory,Test,Viewer,Loading,Loaded,More;
    }

    static Grid BattleLine(params TextBlock[] cells){
        var line=new Grid{Height=34,Margin=new Thickness(14,0,14,0)};
        var widths=new[]{new GridLength(150),new GridLength(1,GridUnitType.Star),new GridLength(96),new GridLength(78),
            new GridLength(104),new GridLength(102),new GridLength(108)};
        for(int i=0;i<cells.Length;i++){
            line.ColumnDefinitions.Add(new ColumnDefinition{Width=widths[i]});
            if(i==CardReplayColumn)cells[i].TextAlignment=TextAlignment.Center;
            else cells[i].Margin=new Thickness(0,0,9,0);
            Grid.SetColumn(cells[i],i);line.Children.Add(cells[i]);
        }
        return line;
    }

    void OpenPlayerCard(string alias)=>OpenPlayerDialog(alias,false);
    void OpenPlayerDialog(string alias,bool historyOnly){
        if(closing||quitting||profileShade!=null||string.IsNullOrEmpty(alias)||!connected||
            hall?.players?.Any(p=>p.id==alias)!=true||!((ui as Viewbox)?.Child is Grid stage))return;
        if(cardAlias==alias&&card?.IsHistory==historyOnly){RefreshPlayerCard();return;}
        ClosePlayerCard();
        cardAlias=alias;
        var c=card=new PlayerDialog{IsHistory=historyOnly};
        Grid.SetRowSpan(c.Shade,Math.Max(1,stage.RowDefinitions.Count));
        Grid.SetColumnSpan(c.Shade,Math.Max(1,stage.ColumnDefinitions.Count));
        Panel.SetZIndex(c.Shade,501);
        KeyboardNavigation.SetTabNavigation(c.Shade,KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetControlTabNavigation(c.Shade,KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetDirectionalNavigation(c.Shade,KeyboardNavigationMode.Cycle);
        c.Shade.MouseLeftButtonDown+=(s,e)=>{if(e.OriginalSource==c.Shade){e.Handled=true;ClosePlayerCard();}};
        c.Shade.PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.Escape){e.Handled=ClosePlayerCard();return;}
            if(!historyOnly||Keyboard.Modifiers!=ModifierKeys.None)return;
            if(e.Key==Key.Right||e.Key==Key.Left){TurnPlayerPage(e.Key==Key.Right?1:-1);e.Handled=true;}
        };
        // At the 1320 x 800 design size the ten results fit together with both controls.
        var body=new DockPanel();
        var panel=c.Panel=new Border{Child=body,Background=BrushOf(Primer.Panel),BorderBrush=BrushOf(Primer.Border),
            BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Width=900,Height=CardHeight,
            Padding=new Thickness(27,22,27,24),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        AutomationProperties.SetName(panel,historyOnly?Lang.Get("История боёв"):Lang.Get("Карточка игрока"));
        c.Shade.Children.Add(panel);
        var hero=new DockPanel{Height=72,Margin=new Thickness(0,0,0,16)};
        DockPanel.SetDock(hero,Dock.Top);body.Children.Add(hero);
        hero.Children.Add(new Border{Child=c.Head,Width=72,Height=72,Background=BrushOf(Primer.Control),CornerRadius=new CornerRadius(9),
            BorderBrush=BrushOf(Primer.Subtle),BorderThickness=new Thickness(1),Margin=new Thickness(0,0,16,0)});
        // A separate row for actions keeps the public ID aligned under the nickname
        // and leaves room for both long names and translated friend-request labels.
        var identity=new Grid();
        identity.RowDefinitions.Add(new RowDefinition{Height=new GridLength(34)});
        identity.RowDefinitions.Add(new RowDefinition());
        var playerName=new DockPanel{LastChildFill=false};
        c.Close=new Button{Content="\uE8BB",Style=(Style)B("Quit").FindResource("Symbol"),Width=32,Height=32,FontSize=14,
            Margin=new Thickness(10,0,0,0),ToolTip=Lang.Get("Закрыть карточку (Esc)")};
        c.Close.Click+=(s,e)=>ClosePlayerCard();
        AutomationProperties.SetName(c.Close,Lang.Get("Закрыть"));
        DockPanel.SetDock(c.Close,Dock.Right);playerName.Children.Add(c.Close);
        playerName.Children.Add(c.Badge);playerName.Children.Add(c.Flag);
        c.Name.MaxWidth=490;playerName.Children.Add(c.Name);playerName.Children.Add(c.Presence);
        identity.Children.Add(playerName);

        var actions=new DockPanel{LastChildFill=false,VerticalAlignment=VerticalAlignment.Bottom};
        actions.Children.Add(c.AccountId.View);
        c.Challenge=ProfileAction(Lang.Get("Вызвать"),120,()=>ChallengePlayer(c),true);
        AutomationProperties.SetAutomationId(c.Challenge,"ChallengePlayer");
        c.Message=ProfileAction(Lang.Get("Написать"),112,()=>OpenContact(false));
        c.Friend=ProfileAction(Lang.Get("В друзья"),114,()=>OpenContact(true));
        if(!historyOnly)foreach(Button b in new[]{c.Challenge,c.Message,c.Friend}){
            b.Height=34;b.FontSize=14;b.MinWidth=b.Width;b.Width=double.NaN;
            b.Padding=new Thickness(15,0,15,0);b.Margin=new Thickness(8,0,0,0);
            DockPanel.SetDock(b,Dock.Right);actions.Children.Add(b);
        }
        Grid.SetRow(actions,1);identity.Children.Add(actions);hero.Children.Add(identity);

        // The Replays dialog must never start a live spectator session.
        if(!historyOnly){
            BuildLivePanel(c);
            DockPanel.SetDock(c.LivePanel,Dock.Top);body.Children.Add(c.LivePanel);
            DockPanel.SetDock(c.Stats.Panel,Dock.Top);body.Children.Add(c.Stats.Panel);
            if(hall?.tourVersion==1){
                var medals=TourMini(hall.players.FirstOrDefault(x=>x.id==alias)?.accountId);
                DockPanel.SetDock(medals,Dock.Top);body.Children.Add(medals);
            }
            c.Scope.Margin=new Thickness(0,12,0,0);
            body.Children.Add(c.Scope);
            stage.Children.Add(c.Shade);
            c.Close.Focus();
            RefreshPlayerCard();
            return;
        }
        var title=new DockPanel{Height=52};
        var battles=c.BattlesButton=ProfileAction(Lang.Get("История боёв"),170,()=>SwitchCard(c,false));
        battles.Foreground=BrushOf(ProfileAccent);battles.Margin=new Thickness(0);battles.FontSize=14;battles.Height=34;
        c.FightersButton=ProfileAction(CardLabel("Персонажи","Characters"),136,()=>SwitchCard(c,true));
        c.FightersButton.FontSize=14;c.FightersButton.Height=34;
        c.FightersButton.Visibility=Visibility.Collapsed;
        AutomationProperties.SetAutomationId(c.FightersButton,"FighterStats");
        if(ShowFighterStats){
            title.Children.Add(battles);title.Children.Add(c.FightersButton);
        }else{
            title.Children.Add(ProfileText(Lang.Get("История боёв"),16,ProfileAccent,true));
            c.ExitInfo.Margin=new Thickness(22,0,0,0);
            title.Children.Add(c.ExitInfo);
        }
        c.Scope.TextAlignment=TextAlignment.Right;title.Children.Add(c.Scope);
        DockPanel.SetDock(title,Dock.Top);body.Children.Add(title);
        var labels=BattleLine(ProfileText(Lang.Get("Местное время"),14,ProfileDim,true),ProfileText(Lang.Get("Соперник"),14,ProfileDim,true),
            ProfileText(Lang.Get("Режим"),14,ProfileDim,true),ProfileText(Lang.Get("В серии"),14,ProfileDim,true),
            ProfileText(Lang.Get("Результат"),14,ProfileDim,true),ProfileText("Elo   /   Δ",14,ProfileDim,true),ProfileText(Lang.Get("Реплей"),14,ProfileDim,true));
        var columns=c.Columns=new Border{Child=labels,CornerRadius=new CornerRadius(5),Background=BrushOf(Primer.Raised)};
        DockPanel.SetDock(columns,Dock.Top);body.Children.Add(columns);

        var bar=c.Bar=new DockPanel{Height=40,Margin=new Thickness(0,12,0,0)};
        c.Previous=ProfileAction(Lang.Get("Назад"),108,()=>TurnPlayerPage(-1));
        c.Next=ProfileAction(Lang.Get("Далее"),108,()=>TurnPlayerPage(1),true);
        c.Previous.ToolTip=Lang.Get("Предыдущая страница (←)");c.Next.ToolTip=Lang.Get("Следующая страница (→)");
        DockPanel.SetDock(c.Next,Dock.Right);bar.Children.Add(c.Next);
        DockPanel.SetDock(c.Previous,Dock.Right);bar.Children.Add(c.Previous);bar.Children.Add(c.Page);
        DockPanel.SetDock(bar,Dock.Bottom);body.Children.Add(bar);

        var history=c.History=new Grid();
        c.Scroll.Content=c.Rows;history.Children.Add(c.Scroll);
        var message=new StackPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
        c.Hint.TextAlignment=TextAlignment.Center;
        AutomationProperties.SetLiveSetting(c.Hint,AutomationLiveSetting.Polite);
        c.Retry=ProfileAction(Lang.Get("Повторить"),140,()=>RequestCardPage(c.Offset));
        c.Retry.Margin=new Thickness(0,15,0,0);
        message.Children.Add(c.Hint);message.Children.Add(c.Retry);
        history.Children.Add(message);
        var content=new Grid();
        content.Children.Add(history);content.Children.Add(c.Breakdown);
        body.Children.Add(content);
        stage.Children.Add(c.Shade);
        c.Close.Focus();
        RefreshPlayerCard();
    }

    void SwitchCard(PlayerDialog c,bool fighters){
        if(card!=c||c.Viewer||!c.Loaded||c.Results==null)return;
        fighters=fighters&&ShowFighterStats;
        c.Characters=fighters;
        c.BattlesButton.Foreground=BrushOf(fighters?CardWhite:ProfileAccent);
        c.FightersButton.Foreground=BrushOf(fighters?ProfileAccent:CardWhite);
        c.History.Visibility=c.Columns.Visibility=c.Bar.Visibility=fighters?Visibility.Collapsed:Visibility.Visible;
        c.Breakdown.Visibility=fighters?Visibility.Visible:Visibility.Collapsed;
        c.Panel.Height=fighters?CardHeight:CardCount==0?374:Math.Min(CardHeight,302+34*CardCount);
        if(!fighters)return;
        c.Breakdown.Children.Clear();
        var filters=new DockPanel{Margin=new Thickness(0,0,0,10)};
        var summary=ProfileText(CardLabel("Тех. поражения за 24 ч.  ","Technical losses in 24 h  ")+c.Results.rankedExits+
            (c.Results.frequentExits?CardLabel("   ·   Частые выходы","   ·   Frequent exits"):""),
            14,c.Results.frequentExits?CardRose:ProfileDim,true);
        summary.ToolTip=CardLabel("Выходы и обрывы только одного игрока в рейтинге после начала боя.",
            "Only one-sided exits and disconnects in an active ranked game.");
        DockPanel.SetDock(summary,Dock.Right);filters.Children.Add(summary);
        var modeBar=new StackPanel{Orientation=Orientation.Horizontal};
        filters.Children.Add(modeBar);
        DockPanel.SetDock(filters,Dock.Top);c.Breakdown.Children.Add(filters);
        var rows=new StackPanel();
        var scroller=new ScrollViewer{Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=true,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        var note=ProfileText(CardLabel("Только бои с двумя подтверждёнными персонажами. Технические исходы исключены.",
            "Only games with two confirmed characters. Technical results are excluded."),13,ProfileDim);
        note.Margin=new Thickness(0,8,0,0);DockPanel.SetDock(note,Dock.Bottom);c.Breakdown.Children.Add(note);
        Grid Line(bool header,params string[] values){
            var line=new Grid{Height=header?30:29,Margin=new Thickness(10,0,0,0)};
            int[] widths={168,90,90,115,98,98,108};
            for(int i=0;i<values.Length;i++){
                line.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(widths[i])});
                var cell=ProfileText(values[i],14,header?ProfileDim:i==3||i==6?ProfileAccent:CardWhite,header||i==0);
                if(i!=0)cell.TextAlignment=TextAlignment.Center;
                Grid.SetColumn(cell,i);line.Children.Add(cell);
            }
            return line;
        }
        var labels=Line(true,CardLabel("Персонаж","Character"),CardLabel("За · В","As · W"),CardLabel("За · П","As · L"),
            CardLabel("За · % побед","As · Win %"),CardLabel("Против · В","Vs · W"),CardLabel("Против · П","Vs · L"),CardLabel("Против · %","Vs · Win %"));
        labels.Background=BrushOf(Primer.Raised);
        DockPanel.SetDock(labels,Dock.Top);c.Breakdown.Children.Add(labels);
        c.Breakdown.Children.Add(scroller);
        void Draw(string mode){
            foreach(Button b in modeBar.Children)b.Foreground=BrushOf((string)b.Tag==mode?ProfileAccent:CardWhite);
            rows.Children.Clear();scroller.ScrollToTop();
            string Rate(long wins,long losses)=>wins+losses==0?"—":(100.0*wins/(wins+losses)).ToString("0.#")+"%";
            var all=(c.Results.fighterRows??new FighterRow[0]).Take(40)
                .Where(x=>x!=null&&(x.mode=="ranked"||x.mode=="lobby")&&(mode==""||x.mode==mode)
                    &&x.wins>=0&&x.losses>=0&&x.vsWins>=0&&x.vsLosses>=0).ToArray();
            for(int i=0;i<Fighters.Length;i++){
                var a=all.Where(x=>x.fighter==i).ToArray();
                long wins=a.Sum(x=>(long)x.wins), losses=a.Sum(x=>(long)x.losses);
                long vsWins=a.Sum(x=>(long)x.vsWins), vsLosses=a.Sum(x=>(long)x.vsLosses);
                var line=Line(false,Fighters[i],wins.ToString(),losses.ToString(),Rate(wins,losses),
                    vsWins.ToString(),vsLosses.ToString(),Rate(vsWins,vsLosses));
                if(i%2==1)line.Background=BrushOf(Primer.Control);
                rows.Children.Add(line);
            }
        }
        foreach(string mode in new[]{"","ranked","lobby"}){
            var button=ProfileAction(mode==""?CardLabel("Все","All"):Lang.Get(mode=="ranked"?"Рейтинг":"Лобби"),105,()=>Draw(mode));
            button.Height=32;button.FontSize=14;button.Margin=new Thickness(0,0,7,0);button.Tag=mode;
            modeBar.Children.Add(button);
        }
        Draw("");
    }

    void BuildLivePanel(PlayerDialog c){
        var line=new DockPanel();
        c.LivePanel=new Border{Child=line,Height=82,Margin=new Thickness(0,0,0,14),Padding=new Thickness(15,8,14,8),
            BorderBrush=BrushOf(Primer.Border),Background=BrushOf(Primer.Control),BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(7),Visibility=Visibility.Collapsed};
        c.LiveWatch=ProfileAction(Lang.Get("Смотреть бой"),202,()=>WatchPlayer(c),true);
        c.LiveWatch.FontSize=15;
        AutomationProperties.SetAutomationId(c.LiveWatch,"WatchProfileMatch");
        DockPanel.SetDock(c.LiveWatch,Dock.Right);line.Children.Add(c.LiveWatch);
        DockPanel.SetDock(c.LiveMode,Dock.Top);line.Children.Add(c.LiveMode);
        var pair=new Grid();
        pair.ColumnDefinitions.Add(new ColumnDefinition());
        pair.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        pair.ColumnDefinitions.Add(new ColumnDefinition());
        c.LiveLeft.TextAlignment=TextAlignment.Right;
        c.LiveScore.Margin=new Thickness(15,0,15,0);
        c.LiveScore.MinWidth=66;c.LiveScore.TextAlignment=TextAlignment.Center;
        Grid.SetColumn(c.LiveScore,1);Grid.SetColumn(c.LiveRight,2);
        pair.Children.Add(c.LiveLeft);pair.Children.Add(c.LiveScore);pair.Children.Add(c.LiveRight);
        line.Children.Add(pair);
    }
    LiveMatch MatchFor(string alias){
        if(!connected||hall?.liveMatches==null||string.IsNullOrEmpty(alias))return null;
        var m=hall.liveMatches.FirstOrDefault(x=>x!=null&&(x.left==alias||x.right==alias));
        if(m==null||string.IsNullOrEmpty(m.id)||m.left==m.right||m.table<1||m.table>8||
            m.leftWins<0||m.rightWins<0||m.space==null)return null;
        // A private room is never in the public directory. Only its own
        // members have a matching hall.space. Never infer a pair from a queue.
        if(m.space!=""&&m.space!=hall.space?.id&&PublicMatchRoom(m)==null)return null;
        if(!hall.players.Any(p=>p.id==m.left&&p.status=="playing")||
           !hall.players.Any(p=>p.id==m.right&&p.status=="playing"))return null;
        return m;
    }
    Space PublicMatchRoom(LiveMatch m)=>hall.spaces?.FirstOrDefault(r=>!r.locked&&r.id==m.space&&
        r.members?.Contains(m.left)==true&&r.members.Contains(m.right));
    bool InMatchRoom(LiveMatch m)=>m.space==(hall.space?.id??"");
    string WatchRestriction(LiveMatch m){
        if(m.left==hall.self||m.right==hall.self||!connected||closing||quitting||SearchBusy||
           spacePending||tablePending||placing||IsViewing||changingView||current!=null||offer!=null||
           hall.duel!=null||hall.tables==null||hall.tables.Any(t=>t.seats.Any(p=>p.id==hall.self))||download!=null)
            return Lang.Get("Сначала выйдите из игры, очереди или просмотра.");
        if(!InMatchRoom(m)&&(AtSpace||m.space==""))return Lang.Get("Сначала выйдите из текущей комнаты.");
        if(m.finished)return Lang.Get("Матч завершён.");
        if(!m.live||!hall.directWatch)return Lang.Get("Подготовка матча");
        if(m.watchers>=8)return Lang.Get("Нет мест для зрителей");
        return null;
    }
    void UpdateLivePanel(PlayerDialog c,PresenceRow row){
        var m=c.Match=row.status=="playing"?MatchFor(row.id):null;
        c.LivePanel.Visibility=m==null?Visibility.Collapsed:Visibility.Visible;
        if(m==null){
            c.LiveLeft.Text=c.LiveRight.Text=c.LiveMode.Text=c.LiveScore.Text="";
            c.LiveLeft.ToolTip=c.LiveRight.ToolTip=c.LiveMode.ToolTip=c.LiveWatch.ToolTip=null;
            c.LiveWatch.IsEnabled=false;
            return;
        }
        var room=InMatchRoom(m)?hall.space:PublicMatchRoom(m);
        string mode=!string.IsNullOrEmpty(m.tournament)?Lang.Get("Турниры")+"  /  "+m.tourName+"   ·   FT"+m.target:SessionMode(m.matched,room)+(m.matched?"   ·   FT2":"");
        c.LiveMode.Text=mode+(room==null?"":"   /   "+room.name+"   ·   "+Lang.Get("Стол")+" "+m.table)
                         +"     ·     "+Lang.Get("Зрителей")+"  "+m.watchers+" / 8";
        c.LiveMode.ToolTip=c.LiveMode.Text;
        // Always use cabinet order, even when the profile belongs to P2.
        c.LiveLeft.Text=hall.players.First(p=>p.id==m.left).name;
        c.LiveRight.Text=hall.players.First(p=>p.id==m.right).name;
        c.LiveLeft.ToolTip=c.LiveLeft.Text;c.LiveRight.ToolTip=c.LiveRight.Text;
        c.LiveLeft.Foreground=BrushOf(m.left==row.id?ProfileAccent:CardWhite);
        c.LiveRight.Foreground=BrushOf(m.right==row.id?ProfileAccent:CardWhite);
        c.LiveScore.Text=m.leftWins+" : "+m.rightWins;
        AutomationProperties.SetName(c.LiveScore,Lang.Get("Счёт серии")+" "+c.LiveScore.Text);
        var reason=WatchRestriction(m);
        c.LiveWatch.Content=m.finished?Lang.Get("Матч завершён."):!m.live?Lang.Get("Подготовка матча"):m.watchers>=8?Lang.Get("Нет мест для зрителей"):
            Lang.Get(!InMatchRoom(m)&&!AtSpace?"Войти и смотреть":"Смотреть бой");
        c.LiveWatch.ToolTip=reason;
        ToolTipService.SetShowOnDisabled(c.LiveWatch,true);
        c.LiveWatch.IsEnabled=reason==null;
    }
    void WatchPlayer(PlayerDialog c){
        if(c!=card||c.IsHistory||c.Match==null)return;
        var m=MatchFor(cardAlias);
        if(m==null||m.id!=c.Match.id||WatchRestriction(m)!=null){RefreshPlayerCard();return;}
        ClosePlayerCard();
        ShowPage("Hall");
        if(!string.IsNullOrEmpty(m.tournament)){TourSend("watch",new{id=m.tournament,match=m.tourMatch});return;}
        if(InMatchRoom(m))WatchJoinedMatch(m);
        else SpacePost("join_space","",m.space,m);
    }
    void WatchJoinedMatch(LiveMatch requested){
        // Recheck the reply to joining the room. A new pair can reuse a
        // table before our click arrives, so the master checks the ID too.
        var m=MatchFor(requested.left);
        if(m==null||m.id!=requested.id||m.space!=requested.space||m.right!=requested.right||
           !InMatchRoom(m)||m.table!=requested.table){Info(Reason("not_live"));return;}
        var reason=WatchRestriction(m);
        if(reason!=null){Info(reason);return;}
        ChangeView(m.table,m.id);
    }

    bool ClosePlayerCard(){
        var c=card;
        if(c==null)return false;
        download=null;
        card=null;cardAlias="";cardRevision++;
        (c.Shade.Parent as Grid)?.Children.Remove(c.Shade);
        if(!closing&&!quitting){
            var target=c.ReturnTo;
            if(target==null||!target.IsVisible||!target.IsEnabled||!target.Focusable)
                target=Q<TextBox>("PlayerSearch");
            if(target!=null&&target.IsVisible&&target.IsEnabled)target.Focus();
        }
        return true;
    }

    ContactRow CardContact()=>hall?.contacts?.FirstOrDefault(p=>p.alias==cardAlias);
    void OpenContact(bool request){
        var contact=CardContact();
        if(contact==null)return;
        if(request&&contact.relation=="none"){
            OpenSocial();
            SocialRequest("friend",contact.id,"add");
        }
        OpenSocial(contact.id);
    }

    void ChallengePlayer(PlayerDialog c){
        // Re-evaluate the exact open profile. A stale click must never target
        // a different player, even if a poll or an invitation arrived meanwhile.
        if(card!=c||c.IsHistory||placing)return;
        var alias=cardAlias;
        if(!CanChallenge(alias)){nextPoll=0;RefreshPlayerCard();return;}
        ClosePlayerCard();
        if(page!="Hall"){SelectMatches(false);ShowPage("Hall");}
        Post("challenge","",alias);
    }

    void UpdateCardPresence(PlayerDialog c,PresenceRow row){
        bool inRoom=hall.spaces?.Any(s=>s.members?.Contains(row.id)==true)==true;
        var status=c.Match?.finished==true?Lang.Get("Матч завершён."):RosterStatus(row,false,inRoom);
        var stamp=status+"|"+row.accountId+"|"+row.status+"|"+row.link+"|"+row.lobbyMs+"|"+row.geoMs+"|"+row.quality?.Stamp+"|"+rosterBars;
        if(!Equals(c.Presence.Tag,stamp)){
            c.Presence.Tag=stamp;c.Presence.Content=PresenceLine(row,row.id==hall.self,status,true);
            c.Presence.ToolTip=ConnectionSummary(row,row.id==hall.self);
        }
        bool canInvite=!c.IsHistory&&!placing&&CanChallenge(row.id);
        c.Challenge.IsEnabled=canInvite;
        c.Challenge.Visibility=canInvite?Visibility.Visible:Visibility.Collapsed;
        if(canInvite)c.Challenge.ToolTip=Lang.Get("Вызвать ")+row.name+Lang.Get(" на бой");
    }

    void RefreshPlayerCard(){
        var c=card;
        if(c==null)return;
        var row=hall?.players?.FirstOrDefault(p=>p.id==cardAlias);
        if(row==null||!connected||(c.IsHistory&&(page!="Replays"||!HistoryAvailable||row.elo<=0))){
            if(download!=null)ReplayOwnerLeft();
            else ClosePlayerCard();
            return;
        }
        var person=CardContact();
        c.Friend.Visibility=c.Message.Visibility=person==null?Visibility.Collapsed:Visibility.Visible;
        if(person!=null)c.Friend.Content=person.relation=="incoming"?Lang.Get("Заявка в друзья"):person.relation=="outgoing"?Lang.Get("Заявка отправлена"):person.relation=="friend"?Lang.Get("В друзьях"):Lang.Get("В друзья");
        c.Friend.FontSize=14;
        c.Head.Source=Portrait(row.name);
        if(!Equals(c.Flag.Tag,row.country)){
            c.Flag.Tag=row.country;c.Flag.Content=CountryFlag(row.country,27);
        }
        c.Name.Text=row.name;c.Name.ToolTip=row.name;SetTier(c.Badge,PlayerElo(row),27);
        c.AccountId.Update(ValidAccountId(row.accountId)?row.accountId:c.PageAccountId);
        if(!c.IsHistory)UpdateLivePanel(c,row);
        UpdateCardPresence(c,row);
        bool viewer=row.elo==0;
        c.Scope.Text=viewer?"":Lang.Get("Elo меняется только в поиске матча");
        if(!viewer)c.Stats.Update(row.elo,row.rank,row.wins,row.losses,row.lobbyWins,row.lobbyLosses);
        if(!c.IsHistory){
            c.Viewer=viewer;c.Loaded=true;
            c.Panel.Height=(viewer?138:274)+(c.Match==null?0:96)+(hall?.tourVersion==1?66:0);
            c.Scope.Visibility=c.Stats.Panel.Visibility=viewer?Visibility.Collapsed:Visibility.Visible;
            return;
        }
        if(c.Wins==row.wins&&c.Losses==row.losses&&c.LobbyWins==row.lobbyWins&&c.LobbyLosses==row.lobbyLosses
            &&c.Legacy==row.legacyCount&&c.Test==hall.testBoard&&c.Viewer==viewer)return;
        c.Wins=row.wins;c.Losses=row.losses;c.LobbyWins=row.lobbyWins;c.LobbyLosses=row.lobbyLosses;
        c.Legacy=row.legacyCount;c.Test=hall.testBoard;c.Viewer=viewer;
        c.Panel.Height=CardHeight;
        // A newly confirmed fight shifts every offset in this newest-first history.
        RequestCardPage(0);
    }

    bool TurnPlayerPage(int step){
        if(card?.IsHistory!=true||card.Loading||card.Viewer||card.Characters||(step!=1&&step!=-1))return false;
        if(step==1&&(!CardHasMore||CardOffset>int.MaxValue-CardPageSize)||step==-1&&CardOffset<CardPageSize)return false;
        RequestCardPage(CardOffset+step*CardPageSize);
        return true;
    }

    void RequestCardPage(int offset){
        var c=card;
        if(c?.IsHistory!=true||page!="Replays"||!HistoryAvailable)return;
        // Post captures the revision before waiting on the lobby's serial request queue.
        download=null;c.Watch=null;c.Rows.IsEnabled=true;
        c.FightersButton.Visibility=c.Breakdown.Visibility=Visibility.Collapsed;
        c.History.Visibility=Visibility.Visible;
        c.ExitInfo.Text="";c.ExitInfo.ToolTip=null;
        c.Results=null;
        if(!c.Viewer)c.Columns.Visibility=c.Bar.Visibility=Visibility.Visible;
        cardRevision++;
        if(!c.Viewer)c.Panel.Height=CardHeight;
        c.Offset=offset;c.More=false;c.Loaded=c.Viewer;c.Loading=!c.Viewer;
        c.Rows.Children.Clear();c.Scroll.ScrollToTop();
        if(c.Next.IsKeyboardFocused||c.Previous.IsKeyboardFocused||c.Retry.IsKeyboardFocused)c.Close.Focus();
        c.Next.IsEnabled=c.Previous.IsEnabled=false;
        c.Retry.Visibility=Visibility.Collapsed;
        c.Page.Text=c.Viewer?"":Lang.Get("Страница ")+(offset/CardPageSize+1);
        c.Hint.Text=Lang.Get("Загружаем историю боёв…");
        if(!c.Viewer)Post("profile",offset.ToString(CultureInfo.InvariantCulture),cardAlias);
    }

    void PlayerCardReply(string alias,int offset,PlayerPage result,string error){
        var c=card;
        if(c?.IsHistory!=true||page!="Replays"||!HistoryAvailable||!c.Loading||alias!=cardAlias||offset!=c.Offset)return;
        c.Loading=false;
        c.Previous.IsEnabled=offset>=CardPageSize;
        if(!string.IsNullOrEmpty(error)||result==null||result.id!=alias||result.offset!=offset||
            result.history==null||result.history.Length>CardPageSize||result.history.Any(x=>x==null)){
            c.Panel.Height=388;
            c.Hint.Text=error=="unsupported"?Lang.Get("Этот сервер пока не поддерживает историю боёв."):Lang.Get("Не удалось загрузить историю боёв.");
            c.Retry.Visibility=error=="unsupported"?Visibility.Collapsed:Visibility.Visible;return;
        }
        // Use the page only after its player, offset and revision have been checked.
        c.PageAccountId=ValidAccountId(result.accountId)?result.accountId:null;
        var rosterId=hall?.players?.FirstOrDefault(p=>p.id==alias)?.accountId;
        c.AccountId.Update(ValidAccountId(rosterId)?rosterId:c.PageAccountId);
        foreach(var entry in result.history){
            string time="—";
            if(entry.played>0&&entry.played<=253402300799L)
                time=DateTimeOffset.FromUnixTimeSeconds(entry.played).ToLocalTime().ToString("dd.MM.yyyy   HH:mm",CardRussian);
            var opponent=ProfileText(entry.opponent,15,CardWhite,true);
            opponent.ToolTip=entry.opponent;
            bool ranked=entry.mode=="ranked",lobby=entry.mode=="lobby";
            var modeLabel=ProfileText(ranked?Lang.Get("Рейтинг"):lobby?Lang.Get("Лобби"):Lang.Get("Архив"),14,ranked?ProfileAccent:lobby?Primer.Heading:ProfileDim,true);
            if(!ranked&&!lobby)modeLabel.ToolTip=Lang.Get("Старый бой без отметки режима. Он сохранён отдельно от новой статистики.");
            var change=ranked&&entry.delta.HasValue
                ?ProfileText(entry.delta.Value.ToString("+0;-0;0",CardRussian),15,entry.delta>0?ProfileAccent:entry.delta<0?CardRose:ProfileDim,true)
                :ProfileText("—",14,ProfileDim);
            if(ranked&&entry.beforeElo.HasValue&&entry.afterElo.HasValue&&entry.delta.HasValue){
                change.ToolTip=entry.beforeElo.Value+" → "+entry.afterElo.Value+" Elo";
                change.Text=entry.afterElo.Value+"  "+change.Text;
                change.FontSize=14;
            }
            if(entry.fighter is int own&&entry.rival is int rival&&own>=0&&own<Fighters.Length&&rival>=0&&rival<Fighters.Length)
                opponent.ToolTip=entry.opponent+"    ·    "+Fighters[own]+" vs "+Fighters[rival];
            var resultLabel=ProfileText((entry.technical?"⚑ ":"")+(entry.won?Lang.Get("Победа"):Lang.Get("Поражение")),
                entry.technical?13:15,entry.won?ProfileAccent:CardRose,true);
            if(entry.technical)resultLabel.ToolTip=TechnicalTitle(entry.won);
            bool local=alias==hall.self;
            bool shared=!local&&!entry.technical&&!string.IsNullOrEmpty(entry.replay);
            var line=BattleLine(ProfileText(time,14,ProfileDim),opponent,modeLabel,
                ProfileText(entry.round>0?"№ "+entry.round:"—",15,ProfileDim),
                resultLabel,change,
                ProfileText(shared?"":"—",14,ProfileDim));
            if(shared){
                Button watch=null;
                watch=ProfileAction(Lang.Get("Смотреть"),102,()=>BeginDownload(entry,watch),false);
                watch.FontSize=14;watch.Height=29;watch.Padding=new Thickness(4,0,4,0);watch.Margin=new Thickness(0);
                watch.Foreground=BrushOf(ProfileAccent);
                watch.ToolTip=Lang.Get("Получить реплей у игрока через Iroh и открыть в FBNeo");
                AutomationProperties.SetAutomationId(watch,"PeerReplay_"+c.Rows.Children.Count);
                Grid.SetColumn(watch,CardReplayColumn);line.Children.Add(watch);
                if(c.Watch==null)c.Watch=watch;
            }else line.Children[CardReplayColumn].SetValue(FrameworkElement.ToolTipProperty,local?
                Lang.Get("Записи хранятся на этом ПК. Для просмотра нужны игровые файлы. Подключение к серверу не требуется."):
                Lang.Get("Нет общедоступной записи"));

            c.Rows.Children.Add(new Border{Child=line,Background=BrushOf(c.Rows.Children.Count%2==0?Primer.Panel:Primer.Panel)});
        }
        c.Panel.Height=CardCount==0?374:Math.Min(CardHeight,302+34*CardCount);
        c.Loaded=true;c.More=result.more&&CardCount>0;
        c.Next.IsEnabled=c.More;
        c.Results=result;
        if(hall?.fighterPairs==true&&!c.Viewer){
            if(ShowFighterStats){
                c.FightersButton.Visibility=Visibility.Visible;
                SwitchCard(c,c.Characters);
            }else if(result.rankedExits>0){
                c.ExitInfo.Text=CardLabel("Тех. поражения за 24 ч.  ","Technical losses in 24 h  ")+result.rankedExits+
                    (result.frequentExits?CardLabel("   ·   Частые выходы","   ·   Frequent exits"):"");
                c.ExitInfo.Foreground=BrushOf(result.frequentExits?CardRose:ProfileDim);
                c.ExitInfo.ToolTip=CardLabel("Выходы и обрывы только одного игрока в рейтинге после начала боя.",
                    "Only one-sided exits and disconnects in an active ranked game.");
            }
        }
        c.Hint.Text=CardCount!=0?"":offset==0?Lang.Get("Пока нет завершённых боёв."):Lang.Get("Больше боёв нет.");
    }
}
}
