using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Next {
internal sealed partial class Shell {
    // One Shell owns one signed-in slot. Never reuse the public chat box or its undo buffer.
    readonly Dictionary<string,string> socialDrafts=new Dictionary<string,string>();
    readonly Dictionary<string,string> socialRequests=new Dictionary<string,string>();
    SocialDialog social;
    string SocialId=>social?.Id??"";
    int SocialCount=>social?.Lines.Count??0;
    bool SocialReady=>social!=null&&social.Loaded&&social.Retry==null&&!socialRequests.ContainsKey(SocialId);
    bool SocialMore=>SocialReady&&social.More;
    bool SocialContains(string text,bool? own=null)=>social!=null&&social.Lines.Values.Any(
        m=>m.text==text&&(!own.HasValue||m.own==own.Value));

    sealed class SocialDialog {
        public readonly UIElement ReturnTo=Keyboard.FocusedElement as UIElement;
        public readonly Grid Shade=new Grid{Background=BrushOf("#BC0D0816")};
        public readonly Grid Detail=new Grid();
        public readonly StackPanel Contacts=new StackPanel(),Rows=new StackPanel(),
            Actions=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        public readonly TextBox Find=new TextBox{Height=40,MaxLength=20,FontSize=15},
            Message=new TextBox{Height=44,MaxLength=240,FontSize=14};
        public readonly ScrollViewer List=SocialScroll(),History=SocialScroll();
        public readonly Image Head=ProfileImage(null,48);
        public readonly TextBlock Summary=ProfileText("",15,ProfileDim),
            Error=ProfileText("",14,CardRose,true),Name=ProfileText("",21,CardWhite,true),
            Status=ProfileText("",14,ProfileAccent),Count=ProfileText("",13,ProfileDim),
            Empty=ProfileText("",16,ProfileDim),Placeholder=ProfileText("",14,ProfileDim);
        public readonly SortedDictionary<long,DirectLine> Lines=new SortedDictionary<long,DirectLine>();
        public readonly Border EmojiPanel=new Border{Visibility=Visibility.Collapsed,
            HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,
            Padding=new Thickness(9),Margin=new Thickness(10),CornerRadius=new CornerRadius(7),
            Background=BrushOf("#FF21262D"),BorderBrush=BrushOf(Primer.Subtle),BorderThickness=new Thickness(1)};
        public readonly Button Smile=new Button{Width=40,Height=40,ToolTip=Lang.Get("Смайлики"),
            Content="\uE899",FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=21,Foreground=BrushOf(Primer.Heading)};
        public Button Close,Send,Earlier,Bottom,Profile;
        public StackPanel Welcome;
        public string Id="",RosterKey,ActionKey,Retry;
        public bool Loaded,More,Confirm;
        public long Last,Acknowledged=-1;
    }

    static ScrollViewer SocialScroll()=>new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,CanContentScroll=false,Focusable=false};

    static Grid SocialInput(TextBox input,TextBlock hint){
        var box=new Grid();
        hint.IsHitTestVisible=false;hint.Margin=new Thickness(17,0,14,0);
        input.TextChanged+=(s,e)=>hint.Visibility=input.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        box.Children.Add(input);box.Children.Add(hint);
        return box;
    }
    static void SocialDock(DockPanel parent,UIElement child,Dock side){
        DockPanel.SetDock(child,side);parent.Children.Add(child);
    }
    static Border SocialFrame(UIElement child,string color,double padding=0)=>new Border{
        Child=child,Background=BrushOf(color),Padding=new Thickness(padding),CornerRadius=new CornerRadius(7)};

    void OpenSocial(string contactId=null){
        if(closing||quitting||!((ui as Viewbox)?.Child is Grid stage))return;
        if(social!=null){if(!string.IsNullOrEmpty(contactId))SelectSocial(contactId);return;}
        CloseEmotes();ClosePlayerCard();CloseProfile();
        var c=social=new SocialDialog();
        bool tab=page=="Friends";
        if(tab)c.Shade.Background=Brushes.Transparent;
        else{
            Grid.SetRowSpan(c.Shade,Math.Max(1,stage.RowDefinitions.Count));
            Grid.SetColumnSpan(c.Shade,Math.Max(1,stage.ColumnDefinitions.Count));
            Panel.SetZIndex(c.Shade,510);
            KeyboardNavigation.SetTabNavigation(c.Shade,KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetControlTabNavigation(c.Shade,KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetDirectionalNavigation(c.Shade,KeyboardNavigationMode.Cycle);
            c.Shade.MouseLeftButtonDown+=(s,e)=>{if(e.OriginalSource==c.Shade){e.Handled=true;CloseSocial();}};
        }
        c.Shade.PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.Escape)e.Handled=CloseSocial();
            if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){c.Find.Focus();c.Find.SelectAll();e.Handled=true;}
        };
        var body=new DockPanel();
        var panel=new Border{Child=body,Background=BrushOf(Primer.Panel),BorderBrush=BrushOf(Primer.Border),
            BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Width=1080,Height=708,
            Padding=new Thickness(24,20,24,24),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        AutomationProperties.SetName(panel,Lang.Get("Друзья и сообщения"));
        if(tab){
            panel.Width=panel.Height=double.NaN;
            panel.HorizontalAlignment=HorizontalAlignment.Stretch;
            panel.VerticalAlignment=VerticalAlignment.Stretch;
        }
        c.Shade.Children.Add(panel);
        var title=new DockPanel{Height=42,Margin=new Thickness(0,0,0,16)};
        SocialDock(body,title,Dock.Top);
        c.Close=ProfileAction(Lang.Get("Закрыть"),106,()=>CloseSocial());
        c.Close.ToolTip=Lang.Get("Закрыть (Esc)");
        SocialDock(title,c.Close,Dock.Right);
        var heading=ArcadeTitle(Lang.Get("Друзья и сообщения"),20);
        heading.Margin=new Thickness(0,0,18,0);title.Children.Add(heading);
        c.Error.TextAlignment=TextAlignment.Right;
        AutomationProperties.SetLiveSetting(c.Error,AutomationLiveSetting.Polite);
        SocialDock(title,c.Error,Dock.Right);title.Children.Add(c.Summary);

        var left=new DockPanel{Width=316,Margin=new Thickness(0,0,18,0)};
        SocialDock(body,left,Dock.Left);
        AutomationProperties.SetName(c.Find,Lang.Get("Найти собеседника"));
        SocialDock(left,SocialInput(c.Find,ProfileText(Lang.Get("Поиск по имени"),15,ProfileDim)),Dock.Top);
        c.Find.TextChanged+=(s,e)=>{c.List.ScrollToTop();RefreshSocial();};
        c.Find.KeyDown+=(s,e)=>{
            if(e.Key!=Key.Enter)return;
            var first=c.Contacts.Children.OfType<Button>().FirstOrDefault();
            if(first!=null)SelectSocial((string)first.Tag);
            e.Handled=true;
        };
        c.List.Content=c.Contacts;left.Children.Add(c.List);
        var right=new Grid();
        body.Children.Add(SocialFrame(right,Primer.Canvas,18));
        c.Welcome=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        var icon=ProfileText("\uE8BD",42,ProfileAccent);
        icon.FontFamily=new FontFamily("Segoe MDL2 Assets");icon.HorizontalAlignment=HorizontalAlignment.Center;
        c.Welcome.Children.Add(icon);
        var intro=ProfileText(Lang.Get("Выберите собеседника"),22,CardWhite,true);
        intro.Margin=new Thickness(0,12,0,6);intro.HorizontalAlignment=HorizontalAlignment.Center;
        c.Welcome.Children.Add(intro);
        c.Welcome.Children.Add(ProfileText(Lang.Get("Откройте диалог из списка слева или из карточки игрока."),15,ProfileDim));
        right.Children.Add(c.Welcome);right.Children.Add(c.Detail);
        var dialog=new DockPanel();c.Detail.Children.Add(dialog);
        var identity=new DockPanel{Height=59,Margin=new Thickness(0,0,0,9)};
        SocialDock(dialog,identity,Dock.Top);
        identity.Children.Add(SocialFrame(c.Head,Primer.Raised,3));
        SocialDock(identity,c.Actions,Dock.Right);
        c.Profile=ProfileAction(Lang.Get("Профиль"),97,()=>{
            var peer=SocialContact(c.Id);
            if(peer==null||!IsOnline(peer))return;
            CloseSocial();OpenPlayerCard(peer.alias);
        });
        c.Profile.FontSize=14;
        SocialDock(identity,c.Profile,Dock.Right);
        var names=new StackPanel{Margin=new Thickness(13,0,4,0),VerticalAlignment=VerticalAlignment.Center};
        names.Children.Add(c.Name);names.Children.Add(c.Status);identity.Children.Add(names);
        var composer=new DockPanel{Height=44,Margin=new Thickness(0,12,0,0)};
        SocialDock(dialog,composer,Dock.Bottom);
        c.Send=ProfileAction(Lang.Get("Отправить"),120,SendSocial,true);
        c.Send.Height=44;c.Send.ToolTip=Lang.Get("Отправить личное сообщение (Enter)");
        SocialDock(composer,c.Send,Dock.Right);
        c.Count.Width=68;c.Count.TextAlignment=TextAlignment.Right;
        SocialDock(composer,c.Count,Dock.Right);
        SocialDock(composer,c.Smile,Dock.Right);
        SetSmileIcon(c.Smile,Lang.Get("Смайлики в личном сообщении"));
        c.Smile.Click+=(s,e)=>c.EmojiPanel.Visibility=c.EmojiPanel.IsVisible?Visibility.Collapsed:Visibility.Visible;
        c.Message.GotKeyboardFocus+=(s,e)=>c.EmojiPanel.Visibility=Visibility.Collapsed;
        composer.Children.Add(SocialInput(c.Message,c.Placeholder));
        AutomationProperties.SetName(c.Message,Lang.Get("Личное сообщение"));
        c.Message.PreviewKeyDown+=(s,e)=>{
            if(e.Key!=Key.Enter)return;
            e.Handled=true;if(!e.IsRepeat&&c.Send.IsEnabled)SendSocial();
        };
        c.Message.TextChanged+=(s,e)=>{
            if(c.Id.Length==0)return;
            if(c.Message.Text.Length==0)socialDrafts.Remove(c.Id);
            else socialDrafts[c.Id]=c.Message.Text;
            SocialComposer();
        };
        c.Earlier=ProfileAction(Lang.Get("Загрузить предыдущие"),216,()=>SocialPrevious());
        c.Earlier.Height=31;c.Earlier.FontSize=14;c.Earlier.Margin=new Thickness(0,0,0,6);
        SocialDock(dialog,c.Earlier,Dock.Top);
        var history=new Grid();
        dialog.Children.Add(history);history.Children.Add(c.History);
        c.History.Content=c.Rows;
        c.Empty.TextAlignment=TextAlignment.Center;
        history.Children.Add(c.Empty);
        c.Bottom=ProfileAction(Lang.Get("К новым  ↓"),121,()=>{c.History.ScrollToEnd();c.Bottom.Visibility=Visibility.Collapsed;},true);
        c.Bottom.Height=32;c.Bottom.FontSize=14;c.Bottom.Margin=new Thickness(0,0,15,4);
        c.Bottom.HorizontalAlignment=HorizontalAlignment.Right;c.Bottom.VerticalAlignment=VerticalAlignment.Bottom;
        c.Bottom.Visibility=Visibility.Collapsed;history.Children.Add(c.Bottom);
        var picker=new UniformGrid{Columns=8};
        FillReactions(picker,c.Message,true);
        c.EmojiPanel.Child=picker;history.Children.Add(c.EmojiPanel);
        c.History.ScrollChanged+=(s,e)=>{
            if(c.History.ScrollableHeight-c.History.VerticalOffset<8)c.Bottom.Visibility=Visibility.Collapsed;
        };
        AutomationProperties.SetAutomationId(c.Find,"SocialFind");
        AutomationProperties.SetAutomationId(c.Message,"SocialMessage");
        AutomationProperties.SetAutomationId(c.Send,"SocialSend");
        AutomationProperties.SetAutomationId(c.Status,"SocialStatus");
        AutomationProperties.SetAutomationId(c.Name,"SocialName");
        AutomationProperties.SetAutomationId(c.Close,"SocialClose");
        AutomationProperties.SetAutomationId(c.Error,"SocialError");
        (tab?Q<Grid>("FriendsPage"):stage).Children.Add(c.Shade);
        RefreshSocial();
        if(!string.IsNullOrEmpty(contactId))SelectSocial(contactId);else if(!tab)c.Find.Focus();
    }

    bool CloseSocial(bool restore=true){
        var c=social;
        if(c==null)return false;
        social=null;
        (c.Shade.Parent as Grid)?.Children.Remove(c.Shade);
        if(restore&&!closing&&!quitting){
            if(page=="Friends")ShowPage("Hall");
            var target=c.ReturnTo;
            if(target==null||!target.IsVisible||!target.IsEnabled||!target.Focusable)
                target=ui.FindName("Friends") as UIElement;
            if(target!=null&&target.IsVisible&&target.IsEnabled)target.Focus();
        }
        return true;
    }

    ContactRow SocialContact(string id)=>hall?.contacts?.FirstOrDefault(p=>p.id==id);
    static bool IsOnline(ContactRow p)=>!string.IsNullOrEmpty(p.alias);
    static int SocialOrder(ContactRow p)=>p.relation=="incoming"?0:p.relation=="friend"?1:
        p.relation=="outgoing"?2:p.hasChat||p.unread>0?3:4;
    BitmapSource SocialFace(ContactRow p)=>ServerPortrait(p.avatar);

    void SelectSocial(string id){
        var c=social;
        if(c==null||id==null)return;
        if(id.Length!=0&&SocialContact(id)==null){c.Error.Text=Lang.Get("Контакт недоступен.");c.Find.Focus();return;}
        if(c.Id!=id){
            c.EmojiPanel.Visibility=Visibility.Collapsed;
            c.Id=id;c.RosterKey=c.ActionKey=c.Retry=null;c.Error.Text="";
            c.Loaded=c.More=c.Confirm=false;c.Last=0;c.Acknowledged=-1;
            c.Lines.Clear();c.Rows.Children.Clear();c.History.ScrollToTop();
            c.Bottom.Visibility=Visibility.Collapsed;
            // Undo must never paste a draft belonging to another recipient.
            c.Message.IsUndoEnabled=false;
            c.Message.Text=socialDrafts.TryGetValue(id,out var draft)?draft:"";
            c.Message.IsUndoEnabled=true;
            c.Message.CaretIndex=c.Message.Text.Length;
        }
        RefreshSocial();
        if(id.Length==0)c.Find.Focus();else{
            c.Contacts.Children.OfType<Button>().FirstOrDefault(b=>(string)b.Tag==id)?.BringIntoView();
            c.Message.Focus();
        }
    }

    void DrawSocialList(ContactRow[] people){
        var c=social;
        string search=c.Find.Text.Trim();
        string key=c.Id+"|"+search+"|"+connected+"|"+(hall?.contacts!=null)+"|"+string.Join(";",people.Select(
            p=>p.id+"/"+p.name+"/"+p.avatar+"/"+p.alias+"/"+p.relation+"/"+p.unread+"/"+p.latest+"/"+p.hasChat+
            "/"+socialRequests.ContainsKey(p.id)));
        if(c.RosterKey==key)return;
        c.RosterKey=key;
        var focused=Keyboard.FocusedElement as Button;
        string focus=c.Contacts.IsKeyboardFocusWithin?focused?.Tag as string:null;
        c.Contacts.Children.Clear();
        var groups=people.Where(p=>(p.name??"").IndexOf(search,StringComparison.OrdinalIgnoreCase)>=0)
            .GroupBy(SocialOrder).OrderBy(g=>g.Key);
        var labels=new[]{Lang.Get("Заявки в друзья"),Lang.Get("Друзья"),Lang.Get("Отправленные заявки"),Lang.Get("Переписка"),Lang.Get("Другие игроки в сети")};
        foreach(var group in groups){
            var label=ProfileText(labels[group.Key]+"    "+group.Count(),14,ProfileDim,true);
            label.Margin=new Thickness(4,14,0,6);c.Contacts.Children.Add(label);
            foreach(var p in group.OrderByDescending(x=>x.unread>0).ThenByDescending(IsOnline)
                .ThenByDescending(x=>x.latest).ThenBy(x=>x.name,StringComparer.CurrentCultureIgnoreCase)){
                bool active=p.id==c.Id;
                var row=new DockPanel{Width=278};
                row.Children.Add(SocialFrame(ProfileImage(SocialFace(p),36),Primer.Raised,2));
                if(p.unread>0){
                    var count=ProfileText(p.unread>99?"99+":p.unread.ToString(),13,"#102B2A",true);
                    count.TextAlignment=TextAlignment.Center;
                    var badge=SocialFrame(count,ProfileAccent);badge.MinWidth=25;badge.Height=24;
                    badge.Padding=new Thickness(5,0,5,0);badge.CornerRadius=new CornerRadius(12);
                    SocialDock(row,badge,Dock.Right);
                }
                var words=new StackPanel{Margin=new Thickness(11,0,6,0),VerticalAlignment=VerticalAlignment.Center};
                words.Children.Add(ProfileText(p.name,16,CardWhite,true));
                string state=IsOnline(p)?Lang.Get("В сети"):Lang.Get("Не в сети");
                words.Children.Add(ProfileText(state,13,IsOnline(p)?ProfileAccent:ProfileDim));row.Children.Add(words);
                var b=new Button{Content=row,Tag=p.id,Height=54,Margin=new Thickness(0,0,3,3),ToolTip=p.name,
                    Background=BrushOf(active?Primer.Raised:Primer.Panel),BorderBrush=BrushOf(active?ProfileAccent:Primer.Raised)};
                AutomationProperties.SetName(b,p.name+", "+state+(p.unread>0?Lang.Get(", непрочитанных ")+p.unread:""));
                b.Click+=(s,e)=>SelectSocial(p.id);c.Contacts.Children.Add(b);
                if(p.relation=="incoming"){
                    var actions=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,5)};
                    foreach(var op in new[]{"accept","decline"}){
                        var request=FriendButton(p,op,op=="accept"?Lang.Get("Принять"):Lang.Get("Отклонить"),144,op=="accept");
                        request.Height=32;request.Margin=new Thickness(0,0,6,0);
                        actions.Children.Add(request);
                    }
                    c.Contacts.Children.Add(actions);
                }
            }
        }
        if(c.Contacts.Children.Count==0){
            string msg=!connected?(wire==null?Lang.Get("Лобби недоступно"):Lang.Get("Подключаемся к лобби…")):
                hall?.contacts==null?Lang.Get("Сервер не поддерживает переписку"):search.Length>0?Lang.Get("Игроки не найдены"):Lang.Get("В зале пока никого нет");
            var hint=ProfileText(msg,15,ProfileDim);hint.Margin=new Thickness(5,18,0,0);c.Contacts.Children.Add(hint);
        }
        if(focus!=null){
            var replacement=c.Contacts.Children.OfType<Button>().FirstOrDefault(b=>(string)b.Tag==focus);
            if(replacement!=null)replacement.Focus();else c.Find.Focus();
        }
    }

    Button FriendButton(ContactRow p,string op,string label,int width,bool primary=false){
        var button=ProfileAction(label,width,()=>{
            var c=social;
            if(c==null||SocialContact(p.id)?.relation!=p.relation)return;
            if(op=="remove"&&!c.Confirm){c.Confirm=true;RefreshSocial();return;}
            if(op=="keep"){c.Confirm=false;RefreshSocial();return;}
            c.Confirm=false;
            SocialRequest("friend",p.id,op);
        },primary);
        button.IsEnabled=connected&&!socialRequests.ContainsKey(p.id);
        button.Tag=op;button.FontSize=14;
        AutomationProperties.SetAutomationId(button,"Friend_"+op);
        AutomationProperties.SetName(button,label+" · "+p.name);
        return button;
    }

    void SocialActions(ContactRow p){
        var c=social;
        if(p.relation!="friend")c.Confirm=false;
        var key=p.id+"|"+p.name+"|"+p.relation+"|"+c.Confirm;
        if(c.ActionKey!=key){
            c.ActionKey=key;c.Actions.Children.Clear();
            if(p.relation=="incoming"){
                c.Actions.Children.Add(FriendButton(p,"decline",Lang.Get("Отклонить"),107));
                c.Actions.Children.Add(FriendButton(p,"accept",Lang.Get("Принять"),99,true));
            }else if(p.relation=="outgoing"){
                c.Actions.Children.Add(FriendButton(p,"cancel",Lang.Get("Отменить заявку"),148));
            }else if(p.relation=="friend"){
                if(c.Confirm)c.Actions.Children.Add(FriendButton(p,"keep",Lang.Get("Оставить"),94));
                c.Actions.Children.Add(FriendButton(p,"remove",c.Confirm?Lang.Get("Да, удалить"):Lang.Get("Удалить из друзей"),c.Confirm?118:160));
            }else c.Actions.Children.Add(FriendButton(p,"add",Lang.Get("Добавить в друзья"),162,true));
        }
        foreach(Button b in c.Actions.Children)b.IsEnabled=connected&&!socialRequests.ContainsKey(p.id);
    }

    void RefreshSocial(){
        var c=social;
        if(c==null)return;
        var people=hall?.contacts??Array.Empty<ContactRow>();
        var p=SocialContact(c.Id);
        if(c.Id.Length!=0&&p==null){SelectSocial("");return;}
        int friends=people.Count(x=>x.relation=="friend");
        int online=people.Count(x=>x.relation=="friend"&&IsOnline(x));
        c.Summary.Text=Lang.Get("Друзей в сети   ")+online+" / "+friends;
        DrawSocialList(people);
        c.Welcome.Visibility=p==null?Visibility.Visible:Visibility.Collapsed;
        c.Detail.Visibility=p==null?Visibility.Collapsed:Visibility.Visible;
        if(p==null)return;
        c.Profile.Visibility=IsOnline(p)?Visibility.Visible:Visibility.Collapsed;
        c.Name.Text=p.name;c.Name.ToolTip=p.name;c.Head.Source=SocialFace(p);
        c.Status.Text=(IsOnline(p)?Lang.Get("В сети"):Lang.Get("Не в сети"))+(p.relation=="friend"?Lang.Get("   ·   В друзьях"):
            p.relation=="incoming"?Lang.Get("   ·   Входящая заявка"):p.relation=="outgoing"?Lang.Get("   ·   Заявка отправлена"):"");
        c.Status.Foreground=BrushOf(IsOnline(p)?ProfileAccent:ProfileDim);
        bool busy=socialRequests.ContainsKey(p.id);
        if(!c.Loaded&&!p.hasChat&&p.latest==0&&p.unread==0&&!busy)c.Loaded=true;
        SocialActions(p);SocialComposer();
        c.Earlier.Visibility=c.More||c.Retry!=null?Visibility.Visible:Visibility.Collapsed;
        c.Earlier.Content=c.Retry!=null?Lang.Get("Повторить загрузку"):Lang.Get("Загрузить предыдущие");
        c.Earlier.IsEnabled=connected&&!busy;
        c.Empty.Text=c.Lines.Count>0?"":c.Retry!=null?Lang.Get("Не удалось загрузить переписку."):
            !c.Loaded?Lang.Get("Загружаем переписку…"):Lang.Get("В этом диалоге пока нет сообщений.");
        // Fetching the newest page acknowledges the entire thread on the master.
        bool reading=!Normal||(IsActive&&WindowState!=WindowState.Minimized&&c.Detail.IsVisible);
        if(reading&&connected&&!busy&&c.Retry==null&&(!c.Loaded||p.latest>Math.Max(c.Last,c.Acknowledged)||
            p.unread>0&&p.latest!=c.Acknowledged))
            SocialRequest("thread",p.id,"");
    }

    void SocialComposer(){
        var c=social;
        var p=SocialContact(c.Id);
        if(p==null)return;
        bool canWrite=connected&&(IsOnline(p)||p.relation=="friend");
        c.Message.IsReadOnly=!canWrite;
        c.Smile.IsEnabled=canWrite;
        if(!canWrite)c.EmojiPanel.Visibility=Visibility.Collapsed;
        c.Placeholder.Text=!connected?Lang.Get("Нет связи с лобби"):!canWrite?Lang.Get("Вне сети можно писать только друзьям"):
            Lang.Get("Личное сообщение для ")+p.name;
        c.Count.Text=c.Message.Text.Length+" / 240";
        c.Send.IsEnabled=canWrite&&!socialRequests.ContainsKey(p.id)&&!string.IsNullOrWhiteSpace(c.Message.Text);
    }

    void SocialRequest(string action,string target,string value){
        if(social==null||!connected||closing||quitting||wire==null||socialRequests.ContainsKey(target))return;
        socialRequests.Add(target,action);
        social.Error.Text="";
        RefreshSocial();
        Post(action,value,target);
    }
    void SendSocial(){
        var c=social;
        if(c==null||!c.Send.IsEnabled)return;
        string text=c.Message.Text.Trim();
        if(text.Length==0||text.Length>240)return;
        if(TextPolicy.Blocked(text)){c.Error.Text=Lang.Get("Сообщение не отправлено. Уберите запрещённые слова.");c.Message.Focus();return;}
        SocialRequest("dm",c.Id,text);
        c.Message.Focus();
    }
    bool SocialPrevious(){
        var c=social;
        if(c==null||!connected||socialRequests.ContainsKey(c.Id)||c.Retry==null&&!SocialMore)return false;
        string cursor=c.Retry??c.Lines.Keys.First().ToString(CultureInfo.InvariantCulture);
        c.Retry=null;
        SocialRequest("thread",c.Id,cursor);
        return true;
    }

    static string SocialReason(string error){
        switch(error){
            case "rate_limited":return Lang.Get("Подождите немного и повторите попытку.");
            case "player_offline":return Lang.Get("Игрок вне сети. Написать можно только другу.");
            case "blocked_message":return Lang.Get("Сообщение не отправлено. Уберите запрещённые слова.");
            case "invalid_message":return Lang.Get("Введите от 1 до 240 печатных символов.");
            case "friend_conflict":return Lang.Get("Статус заявки уже изменился. Проверьте список.");
            case "contact_not_found":return Lang.Get("Контакт больше недоступен.");
            case "social_unavailable":return Lang.Get("Друзья и сообщения временно недоступны.");
            case "invalid_request":case "unsupported":return Lang.Get("Сервер не поддерживает эту операцию.");
            case "network":case "session_expired":return Lang.Get("Нет связи с лобби. Попробуйте ещё раз.");
            default:return Lang.Get("Не удалось выполнить действие. Повторите попытку.");
        }
    }

    void SocialReply(string action,string target,string value,Conversation conversation,string error){
        if(!socialRequests.TryGetValue(target,out var pendingAction)||pendingAction!=action)return;
        socialRequests.Remove(target);
        bool failed=!string.IsNullOrEmpty(error);
        bool older=action=="thread"&&!string.IsNullOrEmpty(value);
        if(!failed&&action!="friend"&&(conversation?.id!=target||conversation.messages==null||
            conversation.messages.Any(x=>x==null||x.id<=0))){
            failed=true;error="unsupported";
        }
        var c=social;
        if(!failed&&action=="dm"&&socialDrafts.TryGetValue(target,out var draft)&&draft.Trim()==value){
            socialDrafts.Remove(target);
            if(c!=null&&c.Id==target)c.Message.Clear();
        }
        if(c==null)return;
        if(failed){
            if(c.Id==target||action=="friend")c.Error.Text=SocialReason(error);
            if(action=="thread"&&c.Id==target&&(!older||c.Loaded))c.Retry=value??"";
        }else if(c.Id==target&&action!="friend"){
            // A pending older page may finish after the dialog was closed and reopened.
            if(!older||c.Loaded&&c.Lines.Count>0&&value==c.Lines.Keys.First().ToString(CultureInfo.InvariantCulture))
                ShowSocialLines(conversation,older,action=="dm");
        }
        RefreshSocial();
    }

    void ShowSocialLines(Conversation page,bool older,bool sent){
        var c=social;
        double offset=c.History.VerticalOffset,extent=c.History.ExtentHeight;
        bool atEnd=c.History.ScrollableHeight-offset<20;
        var lines=page.messages;
        bool first=c.Lines.Count==0;
        // A full new page without overlap may have a gap. Restart at the newest page
        // so that requesting previous entries can always reach the missing messages.
        bool reset=!older&&!first&&page.more&&lines.Length>0&&lines[0].id-1>c.Last;
        if(reset){c.Lines.Clear();c.Rows.Children.Clear();}
        if(first||reset||older)c.More=page.more&&lines.Length>0;
        int added=0;
        foreach(var line in lines){
            if(c.Lines.ContainsKey(line.id))continue;
            c.Lines.Add(line.id,line);
            if(older)c.Rows.Children.Insert(added,SocialBubble(line));
            else c.Rows.Children.Add(SocialBubble(line));
            added++;
            c.Last=Math.Max(c.Last,line.id);
        }
        if(older&&added==0)c.More=false;
        // Only a latest-page thread request marks incoming lines as read. A DM
        // response can contain a simultaneous incoming message still awaiting a read.
        if(!older&&!sent)c.Acknowledged=Math.Max(c.Last,SocialContact(c.Id)?.latest??0);
        c.Loaded=true;c.Retry=null;
        c.Earlier.Visibility=c.More?Visibility.Visible:Visibility.Collapsed;
        if(added==0)return;
        c.History.UpdateLayout();
        if(older)c.History.ScrollToVerticalOffset(offset+c.History.ExtentHeight-extent);
        else if(first||reset||atEnd||sent)c.History.ScrollToEnd();
        else c.Bottom.Visibility=Visibility.Visible;
    }

    static Border SocialBubble(DirectLine line){
        string time=line.ts>0&&line.ts<=253402300799L?
            DateTimeOffset.FromUnixTimeSeconds(line.ts).ToLocalTime().ToString("dd.MM.yyyy   HH:mm",CultureInfo.InvariantCulture):"";
        var body=new StackPanel();
        var text=ProfileText("",14,CardWhite);
        text.TextTrimming=TextTrimming.None;AppendMessage(text,line.text);
        body.Children.Add(text);
        var stamp=ProfileText((line.own?Lang.Get("Вы    ·    "):"")+time,12,line.own?"#A6E5DD":ProfileDim);
        stamp.Margin=new Thickness(0,4,0,0);stamp.TextAlignment=TextAlignment.Right;
        body.Children.Add(stamp);
        var bubble=SocialFrame(body,line.own?Primer.Raised:Primer.Control);
        bubble.MaxWidth=492;bubble.Padding=new Thickness(13,8,13,7);bubble.Margin=new Thickness(0,3,7,5);
        bubble.HorizontalAlignment=line.own?HorizontalAlignment.Right:HorizontalAlignment.Left;
        return bubble;
    }

    // Exercise the same controls as the user, including eligibility and pending-request checks.
    bool SocialAction(string op){
        if(SocialId.Length==0)return false;
        var button=social?.Actions.Children.OfType<Button>().FirstOrDefault(b=>(string)b.Tag==op);
        if(button==null||!button.IsEnabled)return false;
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        return true;
    }
    bool SocialSend(string text){
        var c=social;
        if(c==null||c.Id.Length==0||string.IsNullOrWhiteSpace(text)||text.Length>240||c.Message.IsReadOnly)return false;
        c.Message.Text=text;
        if(!c.Send.IsEnabled)return false;
        c.Send.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        return true;
    }
}
}

