using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Next {
internal sealed partial class Shell {
    string formMode="",memberAlias="",spaceListStamp="";
    bool spacePending,spacePrivate;
    const string InviteMask="••••••••";
    string revealedInviteId;
    Action<string> writeInvite=Clipboard.SetText;
    int spaceCapacity=4;
    readonly Dictionary<string,Button> openRooms=new Dictionary<string,Button>();
    readonly Button[,] seatActions=new Button[8,2];
    bool SpaceFormVisible=>Q<Grid>("SpaceShade").Visibility==Visibility.Visible;
    bool LegacyTables=>Testing&&!RoomTablesTest&&!SpacesTest&&(!ProfileTest||SocialTest);
    bool AtSpace=>hall?.space!=null;
    bool RoomOwner=>AtSpace&&hall.space.owner==hall.self;
    static bool IsSpaceOp(string action)=>action=="create_space"||action=="join_space"||
        action=="leave_space"||action=="transfer"||action=="kick";
    void InitSpaces(){
        InitChat();
        On("NewRoom",()=>ShowSpaceForm("create"));
        On("ByCode",()=>ShowSpaceForm("code"));
        On("FewerTables",()=>SetCapacity(spaceCapacity-1));
        On("MoreTables",()=>SetCapacity(spaceCapacity+1));
        On("PublicSpace",()=>SetPrivacy(false));
        On("PrivateSpace",()=>SetPrivacy(true));
        On("DialogCancel",()=>CloseSpaceForm());
        On("DialogApply",ApplyForm);
        On("LeaveSpace",()=>{
            if(AtSpace&&current==null&&offer==null&&!changingView&&!IsViewing&&!tablePending)SpacePost("leave_space");
        });
        On("RevealInvite",()=>{
            var room=InviteRoom();
            if(room==null)return;
            revealedInviteId=room.id==revealedInviteId?null:room.id;
            UpdateInvite(room);
        });
        On("Passcode",()=>{
            var room=InviteRoom();
            if(room==null)return;
            try{writeInvite(room.code);Info(Lang.Get("Код комнаты скопирован."));}
            catch(Exception){Info(Lang.Get("Не удалось открыть буфер обмена."));}
        });
        Deactivated+=(s,e)=>{
            if(revealedInviteId==null)return;
            revealedInviteId=null;
            UpdateInvite(InviteRoom());
        };
        Q<TextBox>("SpaceName").TextChanged+=(s,e)=>T("SpaceLength").Text=Q<TextBox>("SpaceName").Text.Length+" / 32";
        foreach(string key in new[]{"SpaceName","SpaceCode"})
            Q<TextBox>(key).KeyDown+=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;if(!e.IsRepeat)ApplyForm();}};
        var area=Q<Grid>("SpaceShade");
        area.MouseLeftButtonDown+=(s,e)=>{if(e.OriginalSource==area)CloseSpaceForm();};
        On("GiveRoom",()=>ShowSpaceForm("transfer"));
        On("RemoveMember",()=>ShowSpaceForm("kick"));
    }
    Space InviteRoom(){
        var room=hall?.space;
        return connected&&!closing&&!quitting&&page=="Hall"&&matchesSelected&&room?.locked==true&&
               !string.IsNullOrEmpty(room.id)&&room.members?.Contains(hall.self)==true&&
               !string.IsNullOrEmpty(room.code)&&Session.Valid(room.code)?room:null;
    }
    void UpdateInvite(Space room){
        // Erase the displayed value itself when hiding, including on tab changes.
        // A refresh of the same room must not close a deliberately revealed code.
        if(room==null||room.id!=revealedInviteId)revealedInviteId=null;
        See("PrivateInvite",room!=null);
        bool show=revealedInviteId!=null;
        T("InviteValue").Text=room==null?"":show?room.code:InviteMask;
        B("RevealInvite").Content=Lang.Get(show?"Скрыть":"Показать");
    }
    void SetCapacity(int n){
        spaceCapacity=Math.Min(8,Math.Max(1,n));
        T("SpaceCapacity").Text=spaceCapacity+"  /  8";
        B("FewerTables").IsEnabled=spaceCapacity>1;
        B("MoreTables").IsEnabled=spaceCapacity<8;
    }
    void SetPrivacy(bool locked){
        spacePrivate=locked;
        foreach(string key in new[]{"PublicSpace","PrivateSpace"}){
            bool chosen=(key=="PrivateSpace")==locked;
            B(key).Background=BrushOf(chosen?Primer.Raised:Primer.Control);
            B(key).BorderBrush=BrushOf(chosen?Primer.Blue:Primer.Border);
            B(key).Foreground=BrushOf(chosen?Primer.Blue:Primer.Muted);
        }
        T("PrivacyHelp").Text=locked?Lang.Get("Вход по коду. Повтор остаётся у игроков. Бой без изменения Elo."):Lang.Get("Игра без изменения Elo. Комната и повторы открыты для всех.");
    }
    void ShowSpaceForm(string kind){
        if(spacePending||SearchBusy||!connected||closing)return;
        var target=hall.players.FirstOrDefault(x=>x.id==memberAlias);
        bool make=kind=="create",code=kind=="code",manage=kind=="member";
        if(!make&&!code&&(target==null||!RoomOwner||!hall.space.members.Contains(memberAlias)))return;
        formMode=kind;
        See("SpaceShade",true);See("MakeForm",make);See("EnterForm",code);
        See("AdminChoices",manage);See("DialogApply",!manage);
        T("DialogHeading").Text=make?Lang.Get("Создать комнату"):code?Lang.Get("Войти по коду"):manage?target.name:
            kind=="kick"?Lang.Get("Исключить игрока?"):Lang.Get("Передать управление?");
        T("DialogHelp").Text=make||code||manage?"":kind=="kick"?target.name+Lang.Get(" покинет комнату и не сможет вернуться, пока она существует."):
            target.name+Lang.Get(" станет администратором этой комнаты. Вы останетесь участником.");
        See("DialogHelp",!make&&!code&&!manage);
        B("DialogApply").Content=make?Lang.Get("Создать комнату"):code?Lang.Get("Войти"):kind=="kick"?Lang.Get("Исключить"):Lang.Get("Передать права");
        T("DialogError").Text="";
        if(make){
            SetPrivacy(false);SetCapacity(4);
            var field=Q<TextBox>("SpaceName");field.Text=Lang.Get("Комната ")+nickname;
            Q<Border>("AdminAvatar").Child=RoundHead(nickname,34);
            T("AdminName").Text=nickname;field.Focus();field.SelectAll();
        }else if(code){
            var field=Q<TextBox>("SpaceCode");field.Clear();field.Focus();
        }else B("DialogCancel").Focus();
    }
    bool CloseSpaceForm(){
        if(!SpaceFormVisible)return false;
        if(!spacePending){
            See("SpaceShade",false);formMode="";memberAlias="";
            Q<TextBox>("SpaceCode").Clear();
        }
        return true;
    }
    void Moderate(string alias){
        if(!RoomOwner||alias==hall.self)return;
        memberAlias=alias;ShowSpaceForm("member");
    }
    void ApplyForm(){
        if(!SpaceFormVisible||spacePending||!connected)return;
        if(formMode=="create"){
            string title=Q<TextBox>("SpaceName").Text.Trim();
            if(title.Length<1||title.Length>32){T("DialogError").Text=Lang.Get("Укажите название от 1 до 32 символов.");return;}
            if(TextPolicy.Blocked(title)){T("DialogError").Text=Lang.Get("Уберите запрещённые слова из названия комнаты.");return;}
            SpacePost("create_space",title,(spacePrivate?"closed:":"open:")+spaceCapacity);
        }else if(formMode=="code"){
            var code=Q<TextBox>("SpaceCode").Text.Trim().ToUpperInvariant();
            if(code.Length!=8){T("DialogError").Text=Lang.Get("Код должен содержать 8 символов.");return;}
            SpacePost("join_space","",code);
        }else if((formMode=="kick"||formMode=="transfer")&&RoomOwner)
            SpacePost(formMode,"",memberAlias);
    }
    void SpacePost(string action,string value="",string id="",LiveMatch watchAfterJoin=null){
        if(spacePending||!connected||wire==null||closing||quitting)return;
        spacePending=true;
        B("DialogApply").IsEnabled=B("DialogCancel").IsEnabled=false;
        Post(action,value,id,watchAfterJoin);
    }
    void SpaceReply(string action,string error){
        spacePending=false;
        B("DialogApply").IsEnabled=B("DialogCancel").IsEnabled=true;
        if(!string.IsNullOrEmpty(error)){
            if(SpaceFormVisible)T("DialogError").Text=Reason(error);else Info(Reason(error));
            if(Testing)Note("SPACE_ERROR "+action+" "+error);
        }else{
            CloseSpaceForm();Info("");
            if(action=="create_space"||action=="join_space"){
                SelectMatches(true);Q<TextBox>("PlayerSearch").Clear();
                if(freeOnly)Press("FreeOnly");
                if(hall.space?.locked==true)Info(Lang.Get("Код вверху можно скопировать и передать друзьям."));
            }
        }
        UpdateSpaces();
    }
    void UpdateSpaces(){
        bool room=AtSpace,legacy=LegacyTables&&!room;
        bool tables=matchesSelected&&(room||legacy);
        var center=Q<Grid>("CenterPanel");
        bool localChat=room&&matchesSelected;
        See("RoomChatPanel",localChat);
        center.RowDefinitions[1].Height=localChat?new GridLength(48+42*hall.space.capacity):new GridLength(1,GridUnitType.Star);
        center.RowDefinitions[2].Height=localChat?new GridLength(1,GridUnitType.Star):new GridLength(0);
        if(localChat)T("RoomMainCount").Text=connected?Lang.Get("Участников   ")+hall.space.members.Length:Lang.Get("Переподключение…");
        See("RosterPanel",true);See("SpaceBar",matchesSelected&&!legacy);
        See("BrowseSpaces",matchesSelected&&!tables);See("MatchList",tables);
        See("Welcome",!matchesSelected);See("ChatPanel",!matchesSelected);
        See("SpaceNotice",matchesSelected&&!string.IsNullOrEmpty(T("SpaceNotice").Text));
        See("RoomActions",room);See("DiscoverActions",!room);
        UpdateInvite(InviteRoom());
        var space=hall?.space;
        var players=hall?.players??Array.Empty<PresenceRow>();
        T("MainCount").Text=connected?Lang.Get("В сети   ")+players.Length:Lang.Get("Подключаемся…");
        T("RosterTitle").Text=localChat?Lang.Get("В комнате"):Lang.Get("Игроки онлайн");
        T("OnlineCount").Text=connected?(localChat?space.members.Length:players.Length).ToString():"—";
        bool free=!SearchBusy&&offer==null&&current==null&&myTable==null&&!changingView&&!IsViewing&&!placing&&!tablePending&&!spacePending;
        B("LeaveSpace").IsEnabled=connected&&!spacePending&&offer==null&&current==null&&!tablePending&&!changingView&&!IsViewing;
        B("NewRoom").IsEnabled=connected&&free&&hall?.spaces!=null&&hall.viewerOnly==false;
        B("ByCode").IsEnabled=connected&&free&&hall?.spaces!=null;
        B("Offline").IsEnabled=free&&hall?.viewerOnly!=true;
        if(!matchesSelected||legacy)return;
        if(room){
            string admin=players.FirstOrDefault(p=>p.id==space.owner)?.name??"—";
            T("SpaceTitle").Text=space.name;
            T("SpaceTitle").ToolTip=space.name;
            T("SpaceSub").Text=(space.locked?Lang.Get("Закрытая"):Lang.Get("Открытая"))+Lang.Get("    ·    Администратор   ")+admin+
                (RoomOwner?Lang.Get("  (вы)"):"")+Lang.Get("    ·    Столы   ")+space.capacity;
            if(memberAlias!=""&&(!RoomOwner||!space.members.Contains(memberAlias)))CloseSpaceForm();
            return;
        }
        if(memberAlias!="")CloseSpaceForm();
        T("SpaceTitle").Text=Lang.Get("Открытые комнаты");
        T("SpaceTitle").ToolTip=null;
        var list=connected&&hall?.spaces!=null?hall.spaces:Array.Empty<Space>();
        T("SpaceSub").Text=Lang.Get("Комнат   ")+list.Length+Lang.Get("     ·     Бои сейчас   ")+list.Sum(x=>x.playing);
        See("NoSpaces",list.Length==0);
        T("EmptyHeading").Text=!connected?Lang.Get("Подключаемся к лобби…"):hall?.spaces==null?Lang.Get("Обновите мастер до 0.9.4"):Lang.Get("Открытых комнат пока нет");
        T("EmptyExplanation").Text=connected?(hall?.viewerOnly==true?Lang.Get("Дождитесь комнаты или введите код приглашения."):Lang.Get("Создайте первую комнату или войдите по коду приглашения.")):"";
        string stamp=string.Join("|",list.Select(x=>x.id+x.owner+x.members.Length+"/"+x.playing))+"#"+portraitStamp+free;
        if(spaceListStamp==stamp)return;
        spaceListStamp=stamp;var panel=Q<StackPanel>("SpaceRows");
        panel.Children.Clear();openRooms.Clear();
        foreach(var x in list){
            var admin=players.FirstOrDefault(p=>p.id==x.owner);
            var row=new DockPanel{Height=74,Margin=new Thickness(17,0,17,0)};
            var join=ProfileAction(Lang.Get("Войти"),100,()=>SpacePost("join_space","",x.id),true);
            join.IsEnabled=free;join.FontSize=14;join.Height=34;
            DockPanel.SetDock(join,Dock.Right);row.Children.Add(join);openRooms[x.id]=join;
            var count=Print(Lang.Get("Участники   ")+x.members.Length+Lang.Get("      Столы   ")+x.capacity+Lang.Get("      В игре   ")+x.playing,14,ProfileDim);
            count.Margin=new Thickness(15,0,20,0);
            DockPanel.SetDock(count,Dock.Right);row.Children.Add(count);
            if(admin!=null)row.Children.Add(RoundHead(admin.name,42));
            var name=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(14,0,0,0)};
            var title=Print(x.name,17,CardWhite,true);title.ToolTip=x.name;name.Children.Add(title);
            var ownerLine=new DockPanel{Margin=new Thickness(0,2,0,0)};
            var ownerRating=PlayerElo(admin);
            if(ownerRating.HasValue)ownerLine.Children.Add(NameTier(ownerRating.Value,17));
            ownerLine.Children.Add(Print(admin?.name??"—",13,ProfileAccent));name.Children.Add(ownerLine);row.Children.Add(name);
            panel.Children.Add(new Border{Child=row,BorderThickness=new Thickness(0,0,0,1),BorderBrush=BrushOf(Primer.Border)});
        }
    }
    bool ClickSpace(string id)=>openRooms.TryGetValue(id,out var b)&&ClickControl(b);
    bool ClickSeat(int n,int side)=>ClickControl(seatActions[n-1,side-1]);
    static bool ClickControl(Button b){
        if(b==null||!b.IsEnabled)return false;
        b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));return true;
    }
}
}
