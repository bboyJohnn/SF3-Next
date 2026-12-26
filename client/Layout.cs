using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Next {
internal sealed partial class Shell {
    string PlayerFilter=>Q<TextBox>("PlayerSearch").Text.Trim();
    bool matchesSelected=true,freeOnly;


    const int RosterMin=296,RosterDefault=344,RosterMax=510,CenterMin=886,DividerWidth=7;
    bool syncingRoster,rosterRight=true,rosterBars;
    int preferredRosterWidth=RosterDefault;
    string rosterPreferences;
    readonly System.Windows.Threading.DispatcherTimer saveRosterTimer=
        new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(280)};

    void InitRosterLayout(){
        var side=Q<ComboBox>("RosterSide");
        var slider=D("RosterWidth");
        var divider=Q<GridSplitter>("RosterDivider");
        if(Normal){
            // The profile lease is acquired before the first ShowPage / StartLobby.
            int profile=startupProfile?.Number??account;
            rosterPreferences=System.IO.Path.Combine(Session.Local,"client","roster-"+profile+".txt");
            ReadRosterPreferences(rosterPreferences);
            saveRosterTimer.Tick+=(s,e)=>SaveRosterPreferences();
            Closed+=(s,e)=>{if(saveRosterTimer.IsEnabled)SaveRosterPreferences();};
        }
        var indicator=Q<ComboBox>("RosterIndicator");
        indicator.Style=WallpaperList.Style;
        indicator.SelectedIndex=rosterBars?1:0;
        void ShowSample(){
            var sample=Q<StackPanel>("RosterSample").Children;
            sample.Clear();
            var ink=BrushOf("#7EE787");
            if(!rosterBars)sample.Add(RosterSignal("wifi",4,ink));
            sample.Add(RosterSignal("cable",4,ink));
            DrawRosterPreview();
        }
        ShowSample();
        indicator.SelectionChanged+=(s,e)=>{
            if(indicator.SelectedIndex<0)return;
            rosterBars=indicator.SelectedIndex==1;
            ShowSample();
            rosterStamp="";
            if(connected&&hall?.players!=null)DrawPlayers();
            RememberRoster();
        };
        side.Style=WallpaperList.Style;
        side.SelectedIndex=rosterRight?1:0;
        side.SelectionChanged+=(s,e)=>{
            if(side.SelectedIndex<0)return;
            rosterRight=side.SelectedIndex==1;
            ArrangeRoster();RememberRoster();
        };
        slider.ValueChanged+=(s,e)=>{
            if(syncingRoster)return;
            preferredRosterWidth=(int)Math.Round(e.NewValue);
            ArrangeRoster();RememberRoster();
        };
        divider.DragCompleted+=(s,e)=>{if(!e.Canceled)CommitDivider();};
        divider.KeyUp+=(s,e)=>{
            if(e.Key==System.Windows.Input.Key.Left||e.Key==System.Windows.Input.Key.Right)CommitDivider();
        };
        divider.MouseDoubleClick+=(s,e)=>{
            preferredRosterWidth=RosterDefault;
            ArrangeRoster();RememberRoster();e.Handled=true;
        };
        ArrangeRoster();
    }
    void ReadRosterPreferences(string path){
        try{
            var file=new System.IO.FileInfo(path);
            if(!file.Exists||file.Length>40||(file.Attributes&System.IO.FileAttributes.ReparsePoint)!=0)return;
            string[] parts=System.IO.File.ReadAllText(file.FullName).Trim().Split(' ');
            // Profiles created before 0.9.51 only store the side and width.
            if((parts.Length!=2&&(parts.Length!=3||parts[2]!="bars"))||
               (parts[0]!="left"&&parts[0]!="right")||
               !int.TryParse(parts[1],out var value)||value<RosterMin||value>RosterMax)return;
            preferredRosterWidth=value;rosterRight=parts[0]=="right";rosterBars=parts.Length==3;
        }catch(System.IO.IOException){}catch(UnauthorizedAccessException){}
    }
    void RememberRoster(){
        if(!Normal)return;
        saveRosterTimer.Stop();saveRosterTimer.Start();
    }
    void SaveRosterPreferences(){
        saveRosterTimer.Stop();
        if(!Normal||string.IsNullOrEmpty(rosterPreferences))return;
        WriteRosterPreferences(rosterPreferences);
    }
    void WriteRosterPreferences(string rosterPreferences){
        try{
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(rosterPreferences));
            string temp=rosterPreferences+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                System.IO.File.WriteAllText(temp,(rosterRight?"right ":"left ")+preferredRosterWidth+(rosterBars?" bars":""));
                if(!System.IO.File.Exists(rosterPreferences))System.IO.File.Move(temp,rosterPreferences);
                else if((System.IO.File.GetAttributes(rosterPreferences)&System.IO.FileAttributes.ReparsePoint)==0)
                    System.IO.File.Replace(temp,rosterPreferences,null);
            }finally{if(System.IO.File.Exists(temp))System.IO.File.Delete(temp);}
        }catch(System.IO.IOException){}catch(UnauthorizedAccessException){}
    }
    int RosterLimit(){
        double width=Q<Grid>("CanvasRoot").Width;
        return Math.Max(RosterMin,Math.Min(RosterMax,(int)Math.Floor(width)-CenterMin-DividerWidth));
    }
    void CommitDivider(){
        var columns=Q<Grid>("Lounge").ColumnDefinitions;
        preferredRosterWidth=Math.Max(RosterMin,Math.Min(RosterLimit(),
            (int)Math.Round(columns[rosterRight?2:0].Width.Value)));
        ArrangeRoster();RememberRoster();
    }
    // Only the appearance panel uses these examples. They never enter the lobby state.
    void DrawRosterPreview(){
        var rows=Q<StackPanel>("SamplePlayers").Children;
        rows.Clear();
        void Example(int face,string status,string label,string link,int ping){
            var name=Lang.Get("Игрок_")+(rows.Count+1);
            var row=new PresenceRow{id="example"+face,name=name,status=status,link=link,lobbyMs=ping};
            var cell=new DockPanel{Height=57};
            var avatar=new Image{Width=34,Height=34,Stretch=System.Windows.Media.Stretch.UniformToFill,
                Margin=new Thickness(0,0,9,0),VerticalAlignment=VerticalAlignment.Center,
                Source=portraits.TryGetValue(face,out var icon)?icon:neutralPortrait};
            cell.Children.Add(avatar);
            var info=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            info.Children.Add(Print(name,14,Primer.Text,true));
            info.Children.Add(PresenceLine(row,false,Lang.Get(label)));
            cell.Children.Add(info);
            rows.Add(new Border{Child=cell,BorderBrush=BrushOf(Primer.Border),BorderThickness=new Thickness(0,1,0,0)});
        }
        Example(0,"online","В сети","cable",32);
        Example(3,"playing","В бою","wifi",115);
        Example(11,"watching","Смотрит","cable",168);
    }
    void ArrangeRoster(){
        int rail=rosterRight?2:0,body=2-rail;
        int maximum=RosterLimit(),width=Math.Min(preferredRosterWidth,maximum);
        var columns=Q<Grid>("Lounge").ColumnDefinitions;
        int sampleSide=rosterRight?1:0;
        var sample=Q<Grid>("AppearancePreview").ColumnDefinitions;
        Grid.SetColumn(Q<Border>("RosterPreview"),sampleSide);
        Grid.SetColumn(Q<Image>("WallpaperPreview"),1-sampleSide);
        sample[sampleSide].Width=new GridLength(width,GridUnitType.Star);
        sample[1-sampleSide].Width=new GridLength(Math.Max(CenterMin,Q<Grid>("CanvasRoot").Width-width),GridUnitType.Star);
        Grid.SetColumn(Q<Border>("RosterPanel"),rail);
        Grid.SetColumn(Q<Grid>("CenterPanel"),body);
        columns[body].MaxWidth=double.PositiveInfinity;
        columns[body].MinWidth=CenterMin;
        columns[body].Width=new GridLength(1,GridUnitType.Star);
        columns[rail].MinWidth=RosterMin;
        columns[rail].MaxWidth=maximum;
        columns[rail].Width=new GridLength(width);
        syncingRoster=true;
        try{
            var slider=D("RosterWidth");
            slider.Maximum=maximum;
            slider.Value=width;
            T("RosterPixels").Text=width.ToString();
        }finally{syncingRoster=false;}
    }


    void InitLayout() {
        InitRosterLayout();
        On("Profile",OpenProfile);
        On("MainChat",()=>{SelectMatches(false);ShowPage("Hall");});
        On("Training",()=>ShowPage("Training"));
        On("StartTraining",()=>Begin(0,null,true));
        On("FreeOnly",()=>{
            freeOnly=!freeOnly;
            B("FreeOnly").Foreground=BrushOf(freeOnly?Primer.Blue:Primer.Muted);
            B("FreeOnly").ToolTip=freeOnly?Lang.Get("Показать всех игроков"):Lang.Get("Показать только свободных игроков");
            rosterStamp="";if(hall!=null&&connected)DrawPlayers();LayoutUpdate();
        });

        var search=Q<TextBox>("PlayerSearch");
        On("ClearSearch",()=>{search.Clear();search.Focus();});
        search.TextChanged+=(s,e)=>{
            See("SearchHint",search.Text.Length==0);
            See("ClearSearch",search.Text.Length!=0);
            rosterStamp="";
            if(hall!=null)DrawPlayers();
            Q<ScrollViewer>("PlayerScroll").ScrollToTop();
            LayoutUpdate();
        };
        SelectMatches(true);
        SizeChanged+=(s,e)=>{
            var root=Q<Grid>("CanvasRoot");
            if(ActualHeight<1||ActualWidth<1)return;
            // Grow text and controls with the window, while retaining the full
            // 1320 x 800 design area even on a compact work area.
            double scale=Math.Min(1.11,Math.Min(ActualWidth/1320,ActualHeight/800));
            root.Width=ActualWidth/scale;
            root.Height=ActualHeight/scale;
            ArrangeRoster();
        };
    }
    void SelectMatches(bool active) {
        if(matchesSelected!=active){
            matchesSelected=active;CloseEmotes();rosterStamp="";
            freeOnly=false;Q<TextBox>("PlayerSearch").Clear();
            B("FreeOnly").Foreground=BrushOf(Primer.Muted);B("FreeOnly").ToolTip=Lang.Get("Показать только свободных игроков");
            if(connected&&hall!=null)DrawPlayers();
        }
        MarkPage();
    }
    void MarkPage(){
        string active=page=="Hall"&&!matchesSelected?"MainChat":page=="Match"?"FindGame":page;
        foreach(string key in NavTabs){
            MarkTab(B(key),key==active,MenuAccent);
            Q<System.Windows.Shapes.Path>(key+"Icon").Fill=key==active?MenuAccent:TabIcon;
        }
        if(page=="Training")RefreshTraining();
        See("TrainingPage",page=="Training");
        See("TournamentsPage",page=="Tournaments");
        LayoutUpdate();
    }
    void LayoutUpdate() {
        bool free=!SearchBusy&&offer==null&&current==null&&myTable==null&&!changingView&&!IsViewing&&hall?.viewerOnly!=true&&!placing&&!tablePending&&!spacePending;
        B("Training").IsEnabled=current==null;
        B("StartTraining").IsEnabled=free&&!AtSpace;
        B("StartTraining").ToolTip=!free||AtSpace?Lang.Get("Выйдите из комнаты и завершите поиск или просмотр перед тренировкой."):Lang.Get("Начать тренировку с этими параметрами");
        UpdateSpaces();RefreshSearch();
        B("MainChat").IsEnabled=current==null||FromHall;
        B("Profile").IsEnabled=current==null||FromHall;
        See("NoPlayers",connected&&Q<StackPanel>("Roster").Children.Count==0);
        if(connected&&!string.IsNullOrEmpty(nickname)){
            var img=Portrait(nickname);
            if(img!=null)Q<Image>("Thumb").Source=img;
        }
    }
}
}
