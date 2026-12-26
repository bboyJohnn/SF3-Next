using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Next {
internal sealed partial class Shell {
    int news;
    // Screenshots are rendered once from the player's own verified game, only while idle.
    static readonly int[] newsFrames={0,3,1,4,2};
    static readonly string[] newsTabs={"Hall","FindGame","Settings","Tournaments","Training"};
    static readonly string[] newsTitles={"Добро пожаловать в SF3 Next!","Рейтинговые бои","Настройте игру под себя","Путь к финалу","Тренировочный зал"};
    static readonly string[] newsActions={"Перейти в лобби","Найти соперника","Открыть настройки","Календарь турниров","Перейти к тренировке"};
    static readonly string[] newsDetails={
        "Матчи, лобби, турниры и тренировки. Попробуйте альфа-версию и поделитесь впечатлениями.",
        "Поиск подбирает соперника по пингу и Elo. Серия идёт до двух побед. Рейтинг меняется за каждый бой.",
        "Выберите тему и язык, назначьте кнопки геймпада и решите, что показывать во время боя.",
        "Запишитесь на турнир, подтвердите участие перед стартом и следите за сеткой в прямом эфире.",
        "Выберите бойца, манекен и арену. Запишите атаку и повторяйте её, пока не найдёте защиту."};
    const string GithubUrl="https://github.com/bboyJohnn/SF3-Next",DiscordUrl="https://discord.gg/NkuJc5cvu";
    readonly ImageSource[] bannerImages=new ImageSource[ReplayFrames.BannerCount];
    readonly ImageSource[] bannerFallbacks=new ImageSource[ReplayFrames.BannerCount];
    readonly System.Collections.Generic.List<int> pendingBanners=Enumerable.Range(0,ReplayFrames.BannerCount).ToList();
    string roomFeedStamp="";
    bool roomPosting;
    TextBox RoomTalk=>Q<TextBox>("RoomSay");
    void ClearRoomChat(){
        RoomTalk.Clear();roomFeedStamp="";
        Q<StackPanel>("RoomFeed").Children.Clear();See("RoomQuiet",true);
        See("RoomSmileBox",false);
    }
    void InitChat(){
        On("ReadNews",OpenNews);
        On("NewsGithub",()=>CommunityLink(GithubUrl));
        On("NewsDiscord",()=>CommunityLink(DiscordUrl));
        B("NewsGithub").ToolTip=GithubUrl;
        B("NewsDiscord").ToolTip=DiscordUrl;
        On("NextNews",()=>BannerPage(news+1));
        On("PrevNews",()=>BannerPage(news-1));
        BannerPage(0);
        On("RoomSend",()=>{
            string message=RoomTalk.Text.Trim();
            if(!AtSpace||page!="Hall"||!matchesSelected||!connected||roomPosting||message.Length==0)return;
            if(TextPolicy.Blocked(message)){Info(Lang.Get("Сообщение не отправлено. Уберите запрещённые слова."));RoomTalk.Focus();return;}
            roomPosting=true;SendFlag();Post("space_chat",message,hall.space.id);
        });
        RoomTalk.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){Press("RoomSend");e.Handled=true;}};
        RoomTalk.TextChanged+=(s,e)=>{See("RoomSayPrompt",RoomTalk.Text.Length==0);SendFlag();};
        BindEmoji("",Talk);BindEmoji("Room",RoomTalk);
    }
    void BindEmoji(string prefix,TextBox input){
        SetSmileIcon(B(prefix+"Smile"),prefix.Length==0?Lang.Get("Смайлики в общем чате"):Lang.Get("Смайлики в чате комнаты"));
        On(prefix+"Smile",()=>See(prefix+"SmileBox",Q<Border>(prefix+"SmileBox").Visibility!=Visibility.Visible));
        FillReactions(Q<UniformGrid>(prefix+"Emotes"),input,prefix.Length>0);
        input.TextChanged+=(s,e)=>{
            int left=input.MaxLength-input.Text.Length;
            T(prefix+"LengthLeft").Text=left<=40?left.ToString():"";
        };
        input.GotKeyboardFocus+=(s,e)=>CloseEmotes();
    }
    bool CloseEmotes(){
        if(social?.EmojiPanel.Visibility==Visibility.Visible){
            social.EmojiPanel.Visibility=Visibility.Collapsed;return true;
        }
        var box=Q<Border>("RoomSmileBox");
        if(box.Visibility!=Visibility.Visible)box=Q<Border>("SmileBox");
        if(box.Visibility!=Visibility.Visible)return false;
        box.Visibility=Visibility.Collapsed;return true;
    }
    void CommunityLink(string address){
        if(Preview||news!=0||(address!=GithubUrl&&address!=DiscordUrl))return;
        try{
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(address){UseShellExecute=true});
        }catch(Exception ex)when(ex is System.ComponentModel.Win32Exception||ex is InvalidOperationException||ex is System.Security.SecurityException){
            MessageBox.Show(this,address,"SF3 Next",MessageBoxButton.OK,MessageBoxImage.Information);
        }
    }
    void OpenNews(){
        if(page!="Hall"||matchesSelected)return;
        // Don't discard a tournament draft, a pending check-in, or a match in progress.
        if(newsTabs[news]=="Tournaments"&&tourView=="list"&&!tourCodeEntry){
            tourCalendar=true;tourDay=null;tourMonth=new DateTime(DateTime.Today.Year,DateTime.Today.Month,1);
        }
        Press(newsTabs[news]);
    }
    void BannerPage(int index){
        int total=bannerImages.Length;
        news=(index%total+total)%total;
        T("BuildTag").Text=Lang.Get("3RD STRIKE    /    АЛЬФА")+"  "+typeof(Shell).Assembly.GetName().Version.ToString(3);
        T("NewsTitle").Text=Lang.Get(newsTitles[news]);T("NewsText").Text=Lang.Get(newsDetails[news]);
        T("NewsIndex").Text=(news+1)+" / "+total;
        T("NewsAction").Text=Lang.Get(newsActions[news]);
        System.Windows.Automation.AutomationProperties.SetName(B("ReadNews"),T("NewsTitle").Text+". "+T("NewsAction").Text);
        See("NewsGithub",news==0);See("NewsDiscord",news==0);
        ImageSource source=bannerImages[news];
        bool inGame=source!=null;
        if(!inGame){
            var names=new[]{"select.jpg","search.jpg","cabinets.jpg","poster.jpg","select.jpg"};
            source=bannerFallbacks[news]??(bannerFallbacks[news]=UserArtwork(names[news]));
        }
        Q<Border>("NewsArt").Background=source==null?null:new ImageBrush(source){
            Stretch=Stretch.UniformToFill,
            Viewbox=inGame?new Rect(0,news==1?.335:.275,1,.65):new Rect(0,0,1,1),
            ViewboxUnits=BrushMappingMode.RelativeToBoundingBox};
    }
    void DrawChat(){
        DrawFeed("",hall.messages??Array.Empty<ChatLine>(),ref feedStamp);
        if(AtSpace)DrawFeed("Room",hall.spaceMessages??Array.Empty<ChatLine>(),ref roomFeedStamp);
    }
    void DrawFeed(string prefix,ChatLine[] messages,ref string oldStamp){
        var stamp=nickname+"#"+hall?.testBoard+"#"+messages.Length+"#"+messages.LastOrDefault()?.id+"#"+messages.LastOrDefault()?.ts;
        if(stamp==oldStamp)return;
        oldStamp=stamp;
        bool compact=prefix.Length!=0;
        var stack=Q<StackPanel>(prefix+"Feed");var scroll=Q<ScrollViewer>(prefix+"FeedScroll");
        bool atBottom=scroll.VerticalOffset>=scroll.ScrollableHeight-10||messages.LastOrDefault()?.name==nickname;
        stack.Children.Clear();See(prefix+"Quiet",messages.Length==0);
        foreach(var m in messages){
            var row=new DockPanel{Margin=new Thickness(0,compact?3:6,0,compact?3:6)};
            var avatar=(Border)RoundHead(m.name,compact?25:34);
            ((Image)avatar.Child).Source=ServerPortrait(m.avatar);
            avatar.VerticalAlignment=VerticalAlignment.Top;
            avatar.Margin=new Thickness(0,2,11,0);row.Children.Add(avatar);
            if(compact){
                var line=new TextBlock{VerticalAlignment=VerticalAlignment.Center,FontSize=14};
                var stampText=DateTimeOffset.FromUnixTimeSeconds(m.ts).ToLocalTime().ToString("HH:mm");
                line.Inlines.Add(new System.Windows.Documents.Run(stampText+"   "){Foreground=BrushOf(Primer.Muted),FontSize=12});
                if(m.elo.HasValue)line.Inlines.Add(new System.Windows.Documents.InlineUIContainer(NameTier(m.elo.Value)){
                    BaselineAlignment=BaselineAlignment.Center});
                var icon=CountryFlag(m.country);
                if(icon!=null)line.Inlines.Add(new System.Windows.Documents.InlineUIContainer(icon){BaselineAlignment=BaselineAlignment.Center});
                line.Inlines.Add(new System.Windows.Documents.Run(m.name+"   "){Foreground=BrushOf(m.name==nickname?Primer.Blue:Primer.Heading),FontWeight=FontWeights.SemiBold});
                AppendMessage(line,m.text,stampText+" "+m.name+" ");
                row.Children.Add(line);stack.Children.Add(row);continue;
            }
            var contents=new StackPanel();
            var header=new StackPanel{Orientation=Orientation.Horizontal};
            var who=Print(m.name,14,m.name==nickname?Primer.Blue:Primer.Heading,true);
            if(m.elo.HasValue)header.Children.Add(NameTier(m.elo.Value,19));
            AddFlag(header,m.country);header.Children.Add(who);
            var time=Print(DateTimeOffset.FromUnixTimeSeconds(m.ts).ToLocalTime().ToString("HH:mm"),12,Primer.Muted);
            time.Margin=new Thickness(11,1,0,0);header.Children.Add(time);contents.Children.Add(header);
            var message=new TextBlock{Foreground=BrushOf(Primer.Text),FontSize=14,Margin=new Thickness(0,2,0,0)};
            AppendMessage(message,m.text);contents.Children.Add(message);
            row.Children.Add(contents);stack.Children.Add(row);
        }
        if(atBottom)scroll.ScrollToEnd();
    }
    void CheckGeneralChat(){
        NetworkLink.SelfTest();
        // Offline fixtures only. Preview never opens a wire or publishes a message.
        if(!Preview)return;
        long ts=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        hall=new LobbyState{avatarWins=new int[Fighters.Length],messages=new[]{
            new ChatLine{id=1,elo=10500,avatar=3,country="JP",name=Lang.Get("Игрок_1"),text=Lang.Get("Привет! Кто сыграет до трёх побед? 👊"),ts=ts-80},
            new ChatLine{id=2,elo=1500,avatar=11,country="BR",name=Lang.Get("Игрок_2"),text=Lang.Get("Я в деле! 👍"),ts=ts}}};
        var savedCount=T("MainCount").Text;var savedLabel=T("Presence").Text;
        T("MainCount").Text=Lang.Get("Предпросмотр  ·  2 игрока");T("Presence").Text=Lang.Get("Предпросмотр");
        hall.self="p2";hall.players=hall.messages.Select((m,i)=>new PresenceRow{
            id="p"+(i+1),name=m.name,avatar=m.avatar,country=m.country,link=i==0?"wifi":"cable",lobbyMs=i==0?(int?)48:null,status="online",elo=m.elo.Value}).ToArray();
        connected=true;DrawPlayers();
        CheckChallengeAvailability();
        DrawChat();CheckCompactRoster();CheckSessionStrip();CheckNoto();Press("Smile");Capture("emotes-0919");
        ClickControl((Button)Q<UniformGrid>("Emotes").Children[0]);
        if(Talk.Text!="😀"||Q<StackPanel>("Feed").Children.Count!=2)throw new IOException("Chat preview");
        var host=Talk.Template?.FindName("DraftLayer",Talk) as Grid;
        var draft=host?.Children.OfType<DraftReactions>().FirstOrDefault();
        void CheckDraft(int count){
            ui.UpdateLayout();
            if(draft?.VisibleCount!=count)throw new IOException("Noto draft expected "+count+", got "+draft?.VisibleCount);
        }
        CheckDraft(1);
        Talk.Text=Lang.Get("Отличный бой! 😀 Ещё один? 👊");
        Talk.Select(Talk.Text.IndexOf("😀",StringComparison.Ordinal),2);
        ClickControl((Button)Q<UniformGrid>("Emotes").Children[18]);
        if(Talk.Text!=Lang.Get("Отличный бой! 🔥 Ещё один? 👊"))throw new IOException("Noto replace");
        CheckDraft(2);
        Capture("draft-0919");
        Talk.Clear();Keyboard.ClearFocus();Capture("main-0919");
        if(TierCount(Q<StackPanel>("Feed"))!=2)throw new InvalidDataException("chat badges");
        Press("PrevNews"); if(news!=newsTabs.Length-1)throw new InvalidDataException("Previous banner");
        Press("NextNews");
        for(int i=0;i<newsTabs.Length;i++){
            ui.UpdateLayout();
            if(news!=i||B("NewsGithub").IsVisible!=(i==0)||B("NewsDiscord").IsVisible!=(i==0)||
                string.IsNullOrEmpty(T("NewsAction").Text)||T("NewsText").ActualHeight>60)
                throw new InvalidDataException("Banner "+i);
            Capture("banner-"+i+"-0957");
            Press("ReadNews");
            if(page!=(i==1?"Match":newsTabs[i])||(i==0&&!matchesSelected)||(i==3&&!tourCalendar))
                throw new InvalidDataException("Banner destination "+i);
            Press("MainChat");Press("NextNews");
        }
        tourCalendar=false;
        if(news!=0)throw new InvalidDataException("Next banner");
        hall.space=new Space{id="demo",name=Lang.Get("Клуб 3rd Strike"),owner="p1",capacity=4,members=new[]{"p1","p2"}};
        hall.tables=Enumerable.Range(1,4).Select(n=>new ArcadeTable{
            number=n,state="open",seats=Array.Empty<TableMember>(),queue=Array.Empty<TableMember>()}).ToArray();
        hall.tables[1].seats=hall.players.Select((p,i)=>new TableMember{id=p.id,name=p.name,side=i+1,ready=i==0}).ToArray();
        hall.spaceMessages=new[]{
            new ChatLine{id=1,elo=10500,avatar=3,country="JP",name=Lang.Get("Игрок_1"),text=Lang.Get("Второй стол, я слева. 👊"),ts=ts-60},
            new ChatLine{id=2,elo=1500,avatar=11,country="BR",name=Lang.Get("Игрок_2"),text=Lang.Get("Договорились! 🔥"),ts=ts}};
        SelectMatches(true);DrawTables();DrawChat();LayoutUpdate();
        Capture("space-0919");CheckPrivateInvitePreview();
        var roomRows=Q<StackPanel>("RoomFeed");
        var inlineImages=roomRows.Children.OfType<DockPanel>().SelectMany(r=>r.Children.OfType<TextBlock>())
            .SelectMany(l=>l.Inlines.OfType<System.Windows.Documents.InlineUIContainer>())
            .Select(c=>c.Child).OfType<Image>().ToArray();
        if(roomRows.Children.Count!=2||TierCount(roomRows)!=2||inlineImages.Length!=4||
           !inlineImages.Any(i=>i.Source==Countries.Load("JP"))||!inlineImages.Any(i=>i.Source==Countries.Load("BR")))
           throw new IOException("Room chat badges, flags or Noto: rows="+roomRows.Children.Count+" ranks="+TierCount(roomRows));
        Press("RoomSmile");Capture("room-emotes-0919");CloseEmotes();
        myTable=null;lastTables="";hall.space=null;ClearRoomChat();connected=false;
        SelectMatches(false);rosterStamp="";Q<StackPanel>("Roster").Children.Clear();
        T("MainCount").Text=savedCount;T("Presence").Text=savedLabel;BannerPage(0);hall=null;feedStamp="";Q<StackPanel>("Feed").Children.Clear();See("Quiet",true);
    }
}
}
