using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Next {
internal sealed partial class Shell {
    // Letters are presentation only. The server owns Elo, match mode and position.
    const int TierStep=2500;
    static readonly string[] TierNames={"D","C","B","A","S"};
    // Clamp the badge index only. Elo can go below zero or keep increasing above 10 000.
    static int TierIndex(int elo)=>Math.Min(TierNames.Length-1,Math.Max(0,elo)/TierStep);
    static string Tier(int elo)=>TierNames[TierIndex(elo)];

    static string TierColor(int elo) {
        switch(Tier(elo)){
            case "S":return "#FFE675";
            case "A":return "#ED9AFF";
            case "B":return "#63E1FF";
            case "C":return "#7FF585";
            default:return "#F5FBFF";
        }
    }

    // Cache one vector drawing per grade, independent of the player's exact Elo.
    static readonly Dictionary<string,DrawingImage> ScaleLetters=new Dictionary<string,DrawingImage>();
    static DrawingImage ScaleLetter(int elo) {
        string rank=Tier(elo);
        if(ScaleLetters.TryGetValue(rank,out var cached))return cached;
        var face=new Typeface(ArcadeRankFont(),FontStyles.Normal,FontWeights.Normal,FontStretches.Normal);
        var text=new FormattedText(rank,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,face,100,Brushes.White,1);
        Geometry shape=text.BuildGeometry(new Point());
        shape.Transform=new SkewTransform(-5,0);
        var tint=(Color)ColorConverter.ConvertFromString(TierColor(elo));
        var edge=(Color)ColorConverter.ConvertFromString(rank=="S"?"#F3441C":rank=="A"?"#9231DA":
            rank=="B"?"#2268E3":rank=="C"?"#168253":"#7788A0");
        var faceBrush=new LinearGradientBrush{StartPoint=new Point(.5,0),EndPoint=new Point(.5,1)};
        faceBrush.GradientStops.Add(new GradientStop(Colors.White,.10));
        faceBrush.GradientStops.Add(new GradientStop(tint,.48));
        faceBrush.GradientStops.Add(new GradientStop(edge,.52));
        faceBrush.GradientStops.Add(new GradientStop(tint,.86));
        var ink=BrushOf("#090719");
        var shadow=new SolidColorBrush(edge);
        var drawing=new DrawingGroup();
        using(var dc=drawing.Open()){
            dc.PushTransform(new TranslateTransform(3,5));
            dc.DrawGeometry(shadow,new Pen(shadow,7){LineJoin=PenLineJoin.Round},shape);
            dc.Pop();
            dc.DrawGeometry(ink,new Pen(ink,7){LineJoin=PenLineJoin.Round},shape);
            dc.DrawGeometry(faceBrush,null,shape);
        }
        var result=new DrawingImage(drawing);
        result.Freeze();
        return ScaleLetters[rank]=result;
    }

    static Border TierBadge(int elo,double size=20,bool scale=false) {
        string rank=Tier(elo),label=Lang.Get("Ранг ")+rank+" · "+elo+" Elo";
        var badge=new Border{Tag="tier:"+rank,ToolTip=label,Width=size,Height=size,
            VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,
            Background=Brushes.Transparent};
        if(scale){
            badge.Child=new Image{Source=ScaleLetter(elo),Stretch=Stretch.Uniform};
        }else{
            // A plain face stays sharp beside a nickname. Centre the painted shape,
            // accounting for the Bangers right overhang and its high baseline.
            badge.Child=new TextBlock{Text=rank,Foreground=BrushOf(TierColor(elo)),FontSize=size*1.1,
                FontFamily=ArcadeRankFont(),FontWeight=FontWeights.Normal,FontStyle=FontStyles.Normal,
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
                TextAlignment=TextAlignment.Center,LineHeight=size,LineStackingStrategy=LineStackingStrategy.BlockLineHeight,
                RenderTransformOrigin=new Point(.5,.5),
                RenderTransform=new MatrixTransform(1,0,-.0875,1,-size*.04,size*.067)};
        }
        AutomationProperties.SetName(badge,label);
        return badge;
    }
    static Border NameTier(int elo,double size=18,double left=0){
        Border b=TierBadge(elo,size);
        b.Margin=new Thickness(left,0,6,0);
        return b;
    }
    static void SetTier(Border slot,int? elo,double size){
        if(!elo.HasValue){
            slot.Child=null;slot.Tag=null;slot.Visibility=Visibility.Collapsed;
        }else if(!Equals(slot.Tag,elo.Value)){
            slot.Child=TierBadge(elo.Value,size);slot.Tag=elo.Value;
            slot.Visibility=Visibility.Visible;
        }
    }
    static int? PlayerElo(PresenceRow row)=>row==null||row.status=="viewer"||row.elo==0&&(row.wins+row.losses)==0?
        (int?)null:row.elo;
    void UpdateOwnTier(){
        SetTier(Q<Border>("HeaderRank"),connected&&hall?.viewerOnly==false?hall.meStats?.elo:null,18);
    }
    static int TierCount(DependencyObject element) {
        if(element is Border badge&&badge.Tag is string tag&&tag.StartsWith("tier:",StringComparison.Ordinal))return 1;
        int n=0;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(element);i++)
            n+=TierCount(VisualTreeHelper.GetChild(element,i));
        return n;
    }

    void CheckTierPreview(){
        if(!Preview)return;
        var samples=new[]{int.MinValue,-1,0,1500,2499,2500,4999,5000,7499,7500,9999,10000,10001,12500,50000,int.MaxValue};
        if(string.Concat(samples.Select(Tier))!="DDDDDCCBBAASSSSS"||
            samples.Select(TierColor).Distinct().Count()!=5)throw new InvalidDataException("tiers");
        var oldHall=hall;bool oldConnection=connected;
        try{
            connected=true;
            const int mine=8;
            var scores=new[]{12500,10000,9999,7500,5000,4999,2500,2499,1500,870};
            var names=scores.Select((score,i)=>i==mine?"Player_1":Lang.Get("Игрок_")+(i+1)).ToArray();
            var sample=scores.Select((score,i)=>new Standing{name=names[i],elo=score,rank=i+1,
                country=new[]{"JP","BR","CA","KR","FR","MX","GB","US","RU",""}[i],
                wins=40-i*3,losses=10+i*2,me=i==mine}).ToArray();
            hall=new LobbyState{avatarWins=new int[Fighters.Length],self="preview",ranking=sample,meStats=sample[mine],testBoard=true,
                players=names.Select((n,i)=>new PresenceRow{name=n,elo=scores[i],id="test"+i,avatar=i}).ToArray()};
            UpdateOwnTier();
            Press("Ratings");
            T("RankScope").Text=Lang.Get("Предпросмотр  ·  10 игроков");
            if(!(Q<Border>("RankCountry").Child is Image selectedFlag)||selectedFlag.Source!=Countries.Load("RU"))
                throw new InvalidDataException("selected flag");
            BoardRows.SelectedIndex=9;
            if(Q<Border>("RankCountry").Child!=null)throw new InvalidDataException("flag not hidden");
            BoardRows.SelectedIndex=mine;
            Capture("tiers-0919");
            CheckPageSizes("Board","ratings");
            BoardRows.SelectedIndex=2;
            rankKey=null;RefreshRanking();
            if(BoardRows.SelectedIndex!=2||T("RankName").Text!=sample[2].name)
                throw new InvalidDataException("Selection lost after roster refresh");
            Press("GoToMyRank");
            if(BoardRows.SelectedIndex!=mine||BoardRows.Items.Count!=10||!B("Ratings").IsVisible||
               T("RankElo").Text!="1500"||T("RankNext").Text!=Lang.Get("До ранга C — 1000 Elo")||
               TierCount(Q<FrameworkElement>("RankScale"))!=5||TierCount(Q<Border>("HeaderRank"))!=1)
                throw new InvalidDataException("ratings layout");
            for(int i=0;i<sample.Length;i++){
                BoardRows.SelectedIndex=i;
                if(T("RankName").Text!=sample[i].name||T("RankElo").Text!=sample[i].elo.ToString()||
                   (((Q<Border>("RankBadge").Child as Border)?.Child as TextBlock)?.Text)!=Tier(sample[i].elo))
                    throw new InvalidDataException("tier detail");
                if(i<=1&&T("RankNext").Text!=Lang.Get("Высший ранг"))throw new InvalidDataException("S ceiling");
                if(i==2&&T("RankNext").Text!=Lang.Get("До ранга S — 1 Elo"))throw new InvalidDataException("S threshold");
                if(i==0)Capture("rank-over-0919");
                if(i==1)Capture("rank-s-0919");
                if(i==2)Capture("rank-a-0919");
            }
            Press("GoToMyRank");
            if(BoardRows.SelectedIndex!=mine)throw new InvalidDataException("own rating");
            hall.ranking=sample.Concat(Enumerable.Range(11,28).Select(n=>new Standing{
                name="Player_"+n,rank=n,elo=850-n,wins=2,losses=n
            })).ToArray();
            RefreshRanking();BoardRows.SelectedIndex=36;
            BoardRows.ScrollIntoView(BoardRows.SelectedItem);ui.UpdateLayout();CheckColumns();
            rankKey=null;RefreshRanking();ui.UpdateLayout();CheckColumns();
            if(BoardRows.SelectedIndex!=36||T("RankName").Text!="Player_37")
                throw new InvalidDataException("Long leaderboard selection");
            hall.ranking=Array.Empty<Standing>();
            hall.meStats=new Standing{name="Player_1",elo=1500,me=true};
            RefreshRanking();Capture("empty-0919");
            if(BoardRows.Items.Count!=0||!Q<FrameworkElement>("EmptyBoard").IsVisible||T("RankPosition").Text!=Lang.Get("Без места"))
                throw new InvalidDataException("empty board");
            hall.meStats=sample[mine];
            hall.ranking=new[]{hall.meStats};
            foreach(int target in new[]{2500,5000,7500,10000}){
                hall.meStats.elo=target-1;
                RefreshRanking();UpdateOwnTier();
                if(T("RankNext").Text!=Lang.Get("До ранга ")+Tier(target)+" — 1 Elo")
                    throw new InvalidDataException("rank progress "+target);
                hall.meStats.elo++;hall.meStats.wins++;
                RefreshRanking();UpdateOwnTier();
                if(T("RankElo").Text!=target.ToString()||
                   (Q<Border>("HeaderRank").Child as Border)?.Tag as string!="tier:"+Tier(target)||
                   T("RankNext").Text!=(target==10000?Lang.Get("Высший ранг"):Lang.Get("До ранга ")+Tier(target+2500)+" — 2500 Elo"))
                    throw new InvalidDataException("rank promotion "+target);
            }
            connected=false;RefreshRanking();
            if(BoardRows.Items.Count!=0)throw new InvalidDataException("stale ranking");
        }finally{
            connected=oldConnection;hall=oldHall;UpdateOwnTier();Press("MainChat");
        }
    }

    void CheckOnlineTiers(){
        Press("MainChat");ui.UpdateLayout();
        var roster=Q<StackPanel>("Roster");
        if(TierCount(roster)!=hall.players.Count(p=>PlayerElo(p).HasValue)||
           TierCount(Q<Border>("HeaderRank"))!=(hall.viewerOnly?0:1))throw new InvalidDataException("online tiers");
        if(account==2)Capture("online-0919");
        Press("Ratings");ui.UpdateLayout();
        if(!B("Ratings").IsVisible||standings.Length!=hall.ranking.Length||
            !standings.Select(x=>x.rank).SequenceEqual(Enumerable.Range(1,standings.Length))||
            !standings.Select(x=>x.elo).SequenceEqual(standings.OrderByDescending(x=>x.elo).Select(x=>x.elo))||
            TierCount(Q<FrameworkElement>("RankScale"))!=5)throw new InvalidDataException("test leaderboard");
        if(account==1)Capture("ranking-0919");
        if(standings.Length>0){
            BoardRows.SelectedIndex=0;
            if(T("RankName").Text!=standings[0].name)throw new InvalidDataException("test selection");
            if(!hall.viewerOnly&&!standings[0].me){
                Press("GoToMyRank");
                if(BoardRows.SelectedIndex!=Array.FindIndex(standings,s=>s.me))throw new InvalidDataException("return");
            }
        }
        Note("BADGES_OK board="+standings.Length+" roster="+hall.players.Length+" viewer="+hall.viewerOnly);
        Press("MainChat");
    }

}
}
