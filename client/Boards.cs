using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Next {
internal sealed partial class Shell {
    ListBox BoardRows=>Q<ListBox>("BoardRows");
    ComboBox HistoryPlayer=>Q<ComboBox>("HistoryPlayer");
    string SelectedHistoryPlayer=>(HistoryPlayer.SelectedItem as ComboBoxItem)?.Tag as string;
    bool HistoryAvailable=>connected&&hall!=null&&(!hall.testBoard||Testing);
    void UpdateHistoryControls(){
        if(page!="Replays")return;
        bool available=HistoryAvailable&&HistoryPlayer.Items.Count>0;
        HistoryPlayer.Visibility=available?Visibility.Visible:Visibility.Collapsed;
        HistoryPlayer.IsEnabled=available&&!replayRunning;
        B("MatchHistory").IsEnabled=HistoryPlayer.IsEnabled&&SelectedHistoryPlayer!=null;
        B("MatchHistory").ToolTip=available?null:Lang.Get("Статистика доступна при подключении к лобби.");
    }
    void RefreshHistoryPlayers(){
        if(page!="Replays")return;
        var list=HistoryPlayer;
        var rows=HistoryAvailable&&hall.players!=null?hall.players
            .Where(p=>p.elo>0&&!string.IsNullOrEmpty(p.id))
            .OrderByDescending(p=>p.id==hall.self)
            .ThenBy(p=>p.name,StringComparer.CurrentCultureIgnoreCase)
            .Select(p=>(id:p.id,label:p.name+(p.id==hall.self?Lang.Get("   (вы)"):""))).ToArray()
            :Array.Empty<(string id,string label)>();
        // Keep selection attached to the session identity across renames and reordering.
        // Never replace a departed opponent with another player at the same index.
        if(!rows.SequenceEqual(list.Items.OfType<ComboBoxItem>().Select(x=>((string)x.Tag,(string)x.Content)))){
            string previous=SelectedHistoryPlayer;
            list.Items.Clear();
            foreach(var row in rows)list.Items.Add(new ComboBoxItem{Tag=row.id,Content=row.label,ToolTip=row.label});
            list.SelectedIndex=previous==null?(rows.Length==0?-1:0):Array.FindIndex(rows,p=>p.id==previous);
        }
        UpdateHistoryControls();
    }
    void OpenMatchHistory(){
        var alias=SelectedHistoryPlayer;
        if(page!="Replays"||replayRunning||!HistoryAvailable||alias==null||
           hall.players?.Any(p=>p.id==alias&&p.elo>0)!=true)return;
        OpenPlayerDialog(alias,true);
    }
    bool replayRunning;
    string rankKey,selectedRecording;
    Standing[] standings=new Standing[0];
    ReplayInfo[] recordings=new ReplayInfo[0];
    static readonly CultureInfo Russian=CultureInfo.GetCultureInfo("ru-RU");
    static readonly int[] RankWidths={64,274,74,80,104,108};
    static readonly int[] TapeWidths={133,347,118,112};

    readonly System.Collections.Generic.List<ReplayInfo> pendingFrames=new System.Collections.Generic.List<ReplayInfo>();
    CancellationTokenSource preloadJob;
    Task<System.Windows.Media.Imaging.BitmapSource> preloadTask;
    string preloading;
    bool scannedFrames;
    DateTime retryFrames;
    bool FramesIdle=>current==null&&viewSession==null&&!replayRunning&&!closing&&!quitting&&
        !SearchBusy&&offer==null&&!OwnedWindows.OfType<StartupDialog>().Any();
    void QueueFrame(ReplayInfo clip,bool first){
        if(closing||quitting||clip.Test)return;
        pendingFrames.RemoveAll(t=>t.FilePath==clip.FilePath);
        if(first)pendingFrames.Insert(0,clip);else pendingFrames.Add(clip);
        if(pendingFrames.Count>ReplayFrames.Preload)pendingFrames.RemoveAt(pendingFrames.Count-1);
    }
    void SavedFrame(ReplayInfo clip){
        // Save is used for both local sets and public recordings downloaded from a profile.
        if(Dispatcher.CheckAccess())QueueFrame(clip,true);
        else Dispatcher.BeginInvoke(new Action(()=>QueueFrame(clip,true)));
    }
    async void PrepareFrames(object sender,EventArgs args){
        if(!FramesIdle){
            preloadJob?.Cancel();
            return;
        }
        if(frameJob!=null||preloadJob!=null||DateTime.UtcNow<retryFrames)return;
        // Use the existing idle worker so previews never run alongside a match.
        if(page=="Hall"&&!matchesSelected&&pendingBanners.Count!=0){
            int index=pendingBanners.Contains(news)?news:pendingBanners[0];
            var bannerJob=preloadJob=new CancellationTokenSource();
            try{
                var folder=GameSetup.Active;
                int epoch=ReplayFrames.Generation;
                var token=bannerJob.Token;
                var frame=await Task.Run(()=>ReplayFrames.Banner(newsFrames[index],folder,token,epoch),token);
                token.ThrowIfCancellationRequested();
                bannerImages[index]=frame;
                pendingBanners.Remove(index);
                if(news==index&&!closing&&!quitting)BannerPage(index);
            }catch(OperationCanceledException){
                retryFrames=DateTime.UtcNow.AddSeconds(1);
            }catch(Exception){
                // If FBNeo or its files are unavailable, retain the local artwork.
                pendingBanners.Remove(index);
            }finally{
                preloadJob=null;
                bannerJob.Dispose();
            }
            return;
        }
        if(!scannedFrames){
            scannedFrames=true;
            try{
                var latest=await Task.Run(()=>ReplayStore.List(false).Take(ReplayFrames.Preload).ToArray());
                foreach(var clip in latest)if(!pendingFrames.Any(t=>t.FilePath==clip.FilePath))QueueFrame(clip,false);
            }catch(Exception){/* Startup remains usable if the replay directory is unavailable. */}
            return;
        }
        if(pendingFrames.Count==0)return;
        var item=pendingFrames[0];
        pendingFrames.RemoveAt(0);
        preloading=item.FilePath;
        var job=preloadJob=new CancellationTokenSource();
        var cancel=job.Token;
        try{
            var folder=GameSetup.Active;
            int epoch=ReplayFrames.Generation;
            preloadTask=Task.Run(()=>ReplayFrames.Read(item,folder,cancel,epoch),cancel);
            await preloadTask;
            if(page=="Replays"&&frameSelection==item.FilePath&&frameJob==null&&
               frameMessage.Visibility==Visibility.Visible&&FramesIdle){
                frameSelection=null;
                ShowFrame(item);
            }
        }catch(OperationCanceledException){
            QueueFrame(item,false);
            retryFrames=DateTime.UtcNow.AddSeconds(1);
        }catch(Exception){/* The selected row can still retry a failed thumbnail later. */}
        finally{
            preloading=null;
            preloadTask=null;
            preloadJob=null;
            job.Dispose();
        }
    }
    CancellationTokenSource frameJob;
    string frameSelection;
    TextBlock frameMessage;
    void InitReplayFrames(){
        var image=Q<Image>("BoardArt");
        var panel=(Grid)image.Parent;
        frameMessage=BoardText("",14,Primer.Muted);
        frameMessage.HorizontalAlignment=HorizontalAlignment.Center;
        frameMessage.VerticalAlignment=VerticalAlignment.Center;
        frameMessage.Visibility=Visibility.Collapsed;
        panel.Children.Add(frameMessage);
        if(!Normal)return;
        ReplayStore.Saved+=SavedFrame;
        timer.Tick+=PrepareFrames;
        Closing+=(s,e)=>{CancelFrame();preloadJob?.Cancel();};
        Closed+=(s,e)=>{
            timer.Tick-=PrepareFrames;
            ReplayStore.Saved-=SavedFrame;
            CancelFrame();preloadJob?.Cancel();
        };
    }
    void CancelFrame(){
        var job=frameJob;
        frameJob=null;frameSelection=null;
        job?.Cancel();
        frameMessage.Visibility=Visibility.Collapsed;
    }
    async void ShowFrame(ReplayInfo tape){
        if(!Normal||frameSelection==tape.FilePath)return;
        CancelFrame();
        var image=Q<Image>("BoardArt");
        image.Tag=null;image.Source=null;image.ToolTip=null;
        frameSelection=tape.FilePath;
        frameMessage.Visibility=Visibility.Collapsed;
        var job=frameJob=new CancellationTokenSource();
        var cancel=job.Token;
        try{
            var frame=await Task.Run(()=>ReplayFrames.Cached(tape,cancel),cancel);
            cancel.ThrowIfCancellationRequested();
            if(frame==null){
                if(!FramesIdle)throw new OperationCanceledException();
                frameMessage.Visibility=Visibility.Visible;
                frameMessage.Text=Lang.Get("Готовим кадр боя…");
                if(preloading==tape.FilePath&&preloadTask!=null&&!preloadJob.IsCancellationRequested)
                    frame=await preloadTask;
                else{
                    // Cached hits never interrupt an unrelated in-progress render.
                    preloadJob?.Cancel();
                    pendingFrames.RemoveAll(t=>t.FilePath==tape.FilePath);
                    await Task.Delay(90,cancel);
                    if(!FramesIdle)throw new OperationCanceledException();
                    var folder=GameSetup.Active;
                    int epoch=ReplayFrames.Generation;
                    frame=await Task.Run(()=>ReplayFrames.Read(tape,folder,cancel,epoch),cancel);
                }
            }
            if(!ReferenceEquals(frameJob,job)||page!="Replays"||closing||quitting)return;
            image.Stretch=Stretch.Uniform;
            image.Margin=new Thickness(0,0,0,32);
            image.Source=frame;
            image.ToolTip=Lang.Get("Кадр из реплея");
            frameMessage.Visibility=Visibility.Collapsed;
        }catch(Exception failure){
            if(ReferenceEquals(frameJob,job)){
                if(failure is OperationCanceledException)QueueFrame(tape,true);
                frameMessage.Visibility=Visibility.Visible;
                frameMessage.Text=Lang.Get("Кадр недоступен");
            }
        }finally{
            if(ReferenceEquals(frameJob,job))frameJob=null;
            job.Dispose();
        }
    }

    void InitBoards(){
        InitReplayFrames();
        On("GoToMyRank",()=>{
            if(page!="Ratings")return;
            int own=Array.FindIndex(standings,r=>r.me);
            BoardRows.SelectedIndex=own;
            if(own>=0)BoardRows.ScrollIntoView(BoardRows.SelectedItem);
        });
        On("RescanReplays",LoadReplays);
        On("StopSelected",StopReplay);
        On("PlaySelected",()=>{
            int i=BoardRows.SelectedIndex;
            if(page=="Replays"&&!replayRunning&&i>=0&&i<recordings.Length)PlayReplay(recordings[i]);
        });
        HistoryPlayer.Style=(Style)System.Windows.Markup.XamlReader.Parse(PracticePanel.ChoiceTemplate);
        On("MatchHistory",OpenMatchHistory);
        HistoryPlayer.SelectionChanged+=(s,e)=>UpdateHistoryControls();
        BoardRows.SelectionChanged+=(s,e)=>ShowDetail();
        // Keep the header above the row content, excluding the native scrollbar and RowShell.
        BoardRows.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler((s,e)=>{
            var scroll=e.OriginalSource as ScrollViewer;
            if(scroll==null||scroll.ViewportWidth<=0||BoardRows.Items.Count==0)return;
            var gutter=Math.Max(0,BoardRows.ActualWidth-scroll.ViewportWidth);
            Q<Grid>("ColumnNames").Margin=new Thickness(1,0,3+gutter,0);
        }));
        BoardRows.PreviewKeyDown+=(s,e)=>{
            if(page=="Replays"&&e.Key==Key.Enter){
                Press("PlaySelected");e.Handled=true;
            }
        };
        BoardRows.MouseDoubleClick+=(s,e)=>{
            if(page=="Replays"&&e.ChangedButton==MouseButton.Left&&
                ItemsControl.ContainerFromElement(BoardRows,e.OriginalSource as DependencyObject) is ListBoxItem) {
                Press("PlaySelected");e.Handled=true;
            }
        };
    }

    void ShowBoards(string next){
        bool ratings=next=="Ratings",active=ratings||next=="Replays";
        if(next!="Replays"&&card?.IsHistory==true)ClosePlayerCard();
        CancelFrame();
        See("Board",active);
        if(!active)return;
        BoardRows.IsHitTestVisible=ratings||!replayRunning;
        BoardRows.IsTabStop=ratings||!replayRunning;
        See("ReplayTools",!ratings);See("Playback",!ratings);See("RankScope",ratings);
        T("BoardTitle").Text=ratings?Lang.Get("Рейтинг игроков"):Lang.Get("Реплеи");
        AutomationProperties.SetName(BoardRows,T("BoardTitle").Text);
        var columns=Q<Grid>("ColumnNames");
        columns.Children.Clear();columns.ColumnDefinitions.Clear();
        var labels=ratings?new[]{Lang.Get("Место"),Lang.Get("Игрок"),"Elo",Lang.Get("Победы"),Lang.Get("Поражения"),Lang.Get("% побед")}:new[]{Lang.Get("Записан"),Lang.Get("Игроки"),Lang.Get("Победитель"),Lang.Get("Время")};
        SetWidths(columns,ratings?RankWidths:TapeWidths);
        for(int i=0;i<labels.Length;i++)AddBoardCell(columns,i,BoardText(labels[i],14,Primer.Muted,true),i==1);
        var image=Q<Image>("BoardArt");
        image.Stretch=Stretch.UniformToFill;image.Margin=new Thickness(0);image.ToolTip=null;
        string tail=ratings?@"Arcade-JP\Select.jpg":@"Arcade-JP\Makoto-Dudley.jpg";
        var file=!ratings&&Normal?null:arts.FirstOrDefault(x=>x.EndsWith(tail,StringComparison.OrdinalIgnoreCase));
        if(file==null||(string)image.Tag!=file){
            image.Source=file==null?null:LoadImage(file,716);
            image.Tag=file;
        }
        if(ratings){RefreshRanking(true);}
        else {RefreshHistoryPlayers();LoadReplays();}
    }

    void RefreshRanking(bool entering=false){
        var own=hall?.meStats;
        if(page=="Replays"){RefreshHistoryPlayers();return;}
        if(page!="Ratings")return;
        bool online=connected&&hall?.ranking!=null;
        var entries=online?hall.ranking.ToArray():new Standing[0];
        string key=online?hall.testBoard+"|"+RankStamp(own)+"|"+string.Join("|",entries.Select(RankStamp)):"offline";
        if(!entering&&rankKey==key)return;
        int previous=BoardRows.SelectedIndex;
        bool inView=previous>=0&&BoardRows.ItemContainerGenerator.ContainerFromIndex(previous) is ListBoxItem visible&&
            visible.IsVisible&&visible.TranslatePoint(new Point(),BoardRows).Y>=0&&
            visible.TranslatePoint(new Point(),BoardRows).Y<BoardRows.ActualHeight;
        var selected=!entering&&previous>=0&&previous<standings.Length?standings[previous]:null;
        rankKey=key;
        standings=entries;
        T("RankScope").Text=!online?Lang.Get("Нет связи с лобби"):Lang.Get("Общий зачёт")+Lang.Get("   ·   Игроков ")+entries.Length;
        T("RankScope").Foreground=BrushOf(Primer.Muted);
        bool empty=entries.Length==0;
        SetEmpty(empty,"\uE7C1",online?Lang.Get("Рейтинговых боёв пока нет"):Lang.Get("Нет связи с сервером"),
            online?Lang.Get("Первая завершённая игра через «Поиск матча» добавит обоих соперников в таблицу."):Lang.Get("После подключения таблица обновится автоматически."));
        int index=selected==null?-1:Array.FindIndex(entries,r=>r.me==selected.me&&(r.me||r.name==selected.name));
        if(index<0)index=Array.FindIndex(entries,r=>r.me);
        if(index<0&&entries.Length>0&&own==null)index=0;
        BoardRows.ItemsSource=entries.Select(RankRow).ToArray();
        BoardRows.SelectedIndex=index;
        if((entering||inView)&&index>=0)BoardRows.ScrollIntoView(BoardRows.SelectedItem);
        ShowDetail();
    }

    static string RankStamp(Standing s)=>s==null?"-":string.Join("/",s.name,s.rank,s.elo,s.wins,s.losses,s.me,s.country);

    static void SetWidths(Grid row,int[] widths){
        foreach(var width in widths)row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(width,GridUnitType.Star)});
    }
    static void AddBoardCell(Grid row,int index,FrameworkElement cell,bool left=false){
        Grid.SetColumn(cell,index);
        cell.HorizontalAlignment=left?HorizontalAlignment.Stretch:HorizontalAlignment.Center;
        cell.VerticalAlignment=VerticalAlignment.Center;
        row.Children.Add(cell);
    }
    static TextBlock BoardText(string text,double size=16,string color=Primer.Text,bool bold=false){
        return new TextBlock{Text=text,FontSize=size,Foreground=BrushOf(color),
            VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,
            FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal};
    }

    static string RankPercent(Standing item){
        long total=(long)item.wins+item.losses;
        return total==0?"—":(100.0*item.wins/total).ToString("0.#",Russian)+"%";
    }

    Grid RankRow(Standing item){
        var row=new Grid{Height=48};
        SetWidths(row,RankWidths);
        if(item.me){
            var band=new Border{Background=BrushOf("#1579C0FF"),CornerRadius=new CornerRadius(6),
                BorderBrush=BrushOf(Primer.Blue),BorderThickness=new Thickness(3,0,0,0)};
            Grid.SetColumnSpan(band,RankWidths.Length);row.Children.Add(band);
        }
        string accent=item.rank==1?Primer.Heading:item.rank<=3?Primer.Text:Primer.Muted;
        AddBoardCell(row,0,BoardText(item.rank>0?item.rank.ToString():"—",17,accent,true));
        var player=new DockPanel{Margin=new Thickness(0,0,8,0),ToolTip=item.name};
        player.Children.Add(RoundHead(item.name,32));
        player.Children.Add(NameTier(item.elo,21,9));
        AddFlag(player,item.country);
        var nick=BoardText(item.name,16,item.me?Primer.Blue:Primer.Text,true);
        if(item.me)nick.Inlines.Add(new System.Windows.Documents.Run(Lang.Get("   (вы)")){FontSize=13});
        player.Children.Add(nick);
        AddBoardCell(row,1,player,true);
        AddBoardCell(row,2,BoardText(item.elo.ToString(),17,Primer.Text,true));
        AddBoardCell(row,3,BoardText(item.wins.ToString(),16,"#7FF585"));
        AddBoardCell(row,4,BoardText(item.losses.ToString(),16,Primer.Loss));
        AddBoardCell(row,5,BoardText(RankPercent(item)));
        AutomationProperties.SetName(row,Lang.Get("Место ")+item.rank+", "+item.name+Lang.Get(", ранг ")+Tier(item.elo)+", "+
            item.elo+Lang.Get(" Elo, побед ")+item.wins+Lang.Get(", поражений ")+item.losses);
        return row;
    }

    void ShowRankScale(Standing row){
        var scale=Q<UniformGrid>("RankScale");
        scale.Children.Clear();
        var next=T("RankNext");
        next.Text="";
        scale.Columns=TierNames.Length;
        for(int i=0;i<TierNames.Length;i++){
            int score=i*TierStep;
            bool last=i==TierNames.Length-1;
            bool current=row!=null&&TierIndex(row.elo)==i;
            string label=i==0?Lang.Get("до ")+(TierStep-1):last?score.ToString("N0",Russian)+"+":Lang.Get("от ")+score;
            string rangeText=i==0?label:last?Lang.Get("от ")+score:score+"–"+(score+TierStep-1);
            string description=Lang.Get("Ранг ")+TierNames[i]+" · "+rangeText+" Elo";
            var group=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            var badge=TierBadge(score,42,scale:true);
            badge.ToolTip=description;
            AutomationProperties.SetName(badge,description);
            group.Children.Add(badge);
            var range=BoardText(label,12,current?TierColor(score):Primer.Muted,current);
            range.Margin=new Thickness(0,4,0,0);
            range.TextAlignment=TextAlignment.Center;
            group.Children.Add(range);
            var cell=new Border{Child=group,ToolTip=description,CornerRadius=new CornerRadius(4),
                Margin=new Thickness(1,0,1,0)};
            if(current){
                cell.BorderThickness=new Thickness(0,0,0,2);
                cell.BorderBrush=BrushOf(TierColor(score));
                cell.Background=BrushOf("#16FFFFFF");
                next.Foreground=cell.BorderBrush;
                if(last)next.Text=Lang.Get("Высший ранг");
                else{
                    int target=score+TierStep;
                    next.Text=Lang.Get("До ранга ")+Tier(target)+" — "+((long)target-row.elo)+" Elo";
                }
            }
            scale.Children.Add(cell);
        }
    }

    void ShowRankDetail(Standing row){
        bool own=row!=null&&(row.me||row==hall.meStats);
        bool showMine=row!=null&&!own&&hall.meStats!=null;
        See("ScoreDetail",true);
        See("RankStats",row!=null);
        See("RankHint",row==null);
        See("GoToMyRank",showMine);
        ShowRankScale(row);
        var info=T("ScoreInfo");
        Grid.SetRowSpan(info,showMine?1:2);
        info.Text=Lang.Get("Elo меняют только бои через «Поиск матча». У лобби своя статистика в профиле.");
        if(row==null){
            T("DetailTitle").Text=Lang.Get("Как считается рейтинг");
            T("RankHint").Text=Lang.Get("Все игроки начинают с 1500 Elo. Победа приносит очки, поражение их отнимает. Чем сильнее соперник, тем больше очков за победу.");
            return;
        }
        T("DetailTitle").Text=own?Lang.Get("Моя статистика"):Lang.Get("Статистика игрока");
        Q<Border>("RankAvatar").Child=RoundHead(row.name,46);
        SetTier(Q<Border>("RankBadge"),row.elo,24);
        Q<Border>("RankCountry").Child=CountryFlag(row.country,24);
        T("RankName").Text=row.name;T("RankName").ToolTip=row.name;
        T("RankPosition").Text=row.rank>0?Lang.Get("Место  ")+row.rank:Lang.Get("Без места");
        T("RankWins").Text=row.wins.ToString();
        T("RankLosses").Text=row.losses.ToString();
        T("RankElo").Text=row.elo.ToString();
        T("RankRate").Text=RankPercent(row);
    }

    void SetEmpty(bool empty,string glyph,string title,string hint){
        See("EmptyBoard",empty);See("BoardRows",!empty);
        if(empty)Q<Grid>("ColumnNames").Margin=new Thickness(1,0,3,0);
        T("BoardEmptyIcon").Text=glyph;
        T("BoardEmptyTitle").Text=title;
        T("BoardEmptyHint").Text=hint;
    }

    void ShowDetail(){
        bool rating=page=="Ratings";
        int i=BoardRows.SelectedIndex;
        See("ScoreDetail",false);See("ReplayDetail",false);See("BoardDetailHint",false);
        if(rating){
            var row=connected&&hall?.ranking!=null?(i>=0&&i<standings.Length?standings[i]:hall.meStats):null;
            ShowRankDetail(row);
        }else if(page=="Replays"){
            string path=i>=0&&i<recordings.Length?recordings[i].FilePath:null;
            if(!replayRunning&&!string.Equals(selectedRecording,path,StringComparison.OrdinalIgnoreCase))
                ShowReplayStatus(null,false);
            if(path==null){
                CancelFrame();if(Normal){var img=Q<Image>("BoardArt");img.Source=null;img.Tag=null;img.ToolTip=null;}
                selectedRecording=null;
                DetailHint(Lang.Get("Просмотр в FBNeo"),Lang.Get("Записи хранятся на этом ПК. Для просмотра нужны игровые файлы. Подключение к серверу не требуется."));
                return;
            }
            var tape=recordings[i];selectedRecording=tape.FilePath;See("ReplayDetail",true);
            ShowFrame(tape);
            T("DetailTitle").Text=Lang.Get("Бой ")+tape.Round;
            FillSide("FirstSide",tape.P1,"P1",Primer.Heading);
            FillSide("SecondSide",tape.P2,"P2",Primer.Blue);
            T("ReplayWinner").Text=WinnerName(tape);T("ReplayWinner").ToolTip=WinnerName(tape);
            T("ReplayWhen").Text=tape.When.ToString("dd.MM.yyyy   HH:mm",Russian);
            T("ReplayLength").Text=TapeLength(tape);
        }
    }

    void DetailHint(string title,string copy){
        T("DetailTitle").Text=title;
        T("BoardDetailHint").Text=copy;See("BoardDetailHint",true);
    }
    void FillSide(string panel,string player,string tag,string accent){
        var side=Q<DockPanel>(panel);
        side.Children.Clear();
        side.Children.Add(RoundHead(player,36));
        var label=BoardText(tag,13,accent,true);label.Margin=new Thickness(10,0,10,0);
        side.Children.Add(label);
        var name=BoardText(player,17,Primer.Text,true);name.ToolTip=player;side.Children.Add(name);
    }

    static string WinnerName(ReplayInfo info)=>string.IsNullOrEmpty(info.Winner)?"—":info.Winner;
    static string TapeLength(ReplayInfo info){
        var time=TimeSpan.FromSeconds(info.Frames/60.0);
        return time.ToString(time.TotalHours>=1?@"h\:mm\:ss":@"mm\:ss");
    }
    Grid ReplayRow(ReplayInfo clip){
        var row=new Grid{Height=63};
        SetWidths(row,TapeWidths);
        var date=new StackPanel();
        date.Children.Add(BoardText(clip.When.ToString("dd.MM.yyyy",Russian),15));
        date.Children.Add(BoardText(clip.When.ToString("HH:mm",Russian),13,Primer.Muted));
        AddBoardCell(row,0,date);
        var matchup=new StackPanel{ToolTip=clip.P1+"   vs   "+clip.P2};
        var pair=new Grid();
        SetWidths(pair,new[]{1,1,1});
        pair.ColumnDefinitions[1].Width=new GridLength(34);
        AddBoardCell(pair,0,BoardText(clip.P1,16,Primer.Text,true),true);
        AddBoardCell(pair,1,BoardText("VS",12,Primer.Muted,true));
        AddBoardCell(pair,2,BoardText(clip.P2,16,Primer.Text,true),true);
        matchup.Children.Add(pair);
        matchup.Children.Add(BoardText(Lang.Get("Бой ")+clip.Round,13,Primer.Muted));
        AddBoardCell(row,1,matchup,true);
        var winner=BoardText(WinnerName(clip),15,Primer.Heading,true);
        winner.Margin=new Thickness(5,0,5,0);winner.ToolTip=winner.Text;AddBoardCell(row,2,winner);
        AddBoardCell(row,3,BoardText(TapeLength(clip),15,Primer.Text));
        AutomationProperties.SetName(row,clip.P1+Lang.Get(" против ")+clip.P2+Lang.Get(", бой ")+clip.Round);
        return row;
    }
    void LoadReplays(){
        if(page!="Replays")return;
        string selected=selectedRecording;
        bool error=false;
        try{
            // Real sessions never enumerate the test directory. Only the isolated
            // replay harness may request its own fixtures, without a UI switch.
            recordings=Preview?PreviewReplays(previewClips):
                ReplayStore.List(ReplayTest||SocialTest,out error);
        }catch(Exception e)when(e is IOException||e is UnauthorizedAccessException||e is InvalidDataException){
            recordings=new ReplayInfo[0];error=true;
        }
        BoardRows.ItemsSource=recordings.Select(ReplayRow).ToArray();
        SetEmpty(recordings.Length==0,"\uE8B2",error?Lang.Get("Не удалось прочитать записи"):Lang.Get("Здесь пока нет реплеев"),
            error?Lang.Get("Проверьте доступ к папке с реплеями и обновите список."):Lang.Get("Завершите бой через поиск матча или за столом в лобби. Его запись появится здесь."));
        if(!SelectReplay(selected)&&recordings.Length>0){
            BoardRows.SelectedIndex=0;
            BoardRows.ScrollIntoView(BoardRows.SelectedItem);
        }
        ShowDetail();
        if(error&&recordings.Length>0&&!replayRunning)ShowReplayStatus(Lang.Get("Не все записи удалось прочитать."),false);
    }
    bool SelectReplay(string filePath){
        if(page!="Replays"||string.IsNullOrEmpty(filePath))return false;
        int index=Array.FindIndex(recordings,x=>string.Equals(x.FilePath,filePath,StringComparison.OrdinalIgnoreCase));
        if(index<0)return false;
        BoardRows.SelectedIndex=index;
        BoardRows.ScrollIntoView(BoardRows.SelectedItem);
        return true;
    }
    void ShowReplayStatus(string message,bool running){
        replayRunning=running;
        UpdateHistoryControls();B("RescanReplays").IsEnabled=!running;
        See("StopSelected",running);See("PlaySelected",!running);
        T("ReplayStatus").Text=message??"";T("ReplayStatus").ToolTip=message;
        T("ReplayStatus").Foreground=BrushOf(running?Primer.Blue:Primer.Text);
        if(page=="Replays"){
            // Disabling the WPF ListBox replaces its dark background with system white.
            BoardRows.IsHitTestVisible=!running;BoardRows.IsTabStop=!running;
            if(running)B("StopSelected").Focus();
        }
    }
}
}

