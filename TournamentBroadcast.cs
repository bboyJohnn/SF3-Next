using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
namespace Next {
internal sealed partial class Shell {
    Grid castScreen,castWindowScreen;
    FrameworkElement castCover,castPopCover,castCleanCover;
    TourMatch castTarget;
    TourEvent castCoverEvent;
    long castBegan,castReady;
    bool castObsTitle=true;
    readonly DispatcherTimer castSweep=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(45)};
    static void CastFade(FrameworkElement el,double from,double to,int duration){
        el.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(duration)));
    }
    FrameworkElement CastTitle(TourEvent e,TourMatch m,bool animated,ImageSource draft=null){
        var scene=new Grid{Width=960,Height=540,Background=BrushOf("#0A101D"),ClipToBounds=true};
        var art=draft??ArtImage(e);
        if(art!=null)scene.Children.Add(new Image{Source=art,Stretch=Stretch.UniformToFill});
        else{
            scene.Background=new LinearGradientBrush(Color.FromRgb(11,30,61),Color.FromRgb(42,17,51),25);
            var pattern=new Canvas();
            for(int i=-1;i<13;i++){
                var slash=new Border{Width=i%4==0?83:3,Height=720,Background=BrushOf(i%3==0?"#31BCED":"#ED4679"),Opacity=i%4==0?.14:.24,RenderTransform=new SkewTransform(-28,0)};
                Canvas.SetLeft(slash,i*110+80);pattern.Children.Add(slash);
            }
            scene.Children.Add(pattern);
            var emblem=TourEmblem(e.emblem,330);
            emblem.HorizontalAlignment=HorizontalAlignment.Right;emblem.Opacity=.32;
            scene.Children.Add(TM(emblem,0,0,55));
        }
        scene.Children.Add(new Border{Background=new LinearGradientBrush(Color.FromArgb(34,7,10,19),Color.FromArgb(244,7,11,21),90)});
        string a=m!=null?TourName(e,m.left):"P1",b=m!=null?TourName(e,m.right):"P2";
        var cap=TH(TB(TL("SF3 NEXT",17,"#091421",true),Gold54,7,2,Gold54),
            TM(TL(TT("ТУРНИР","TOURNAMENT")+"     /     "+Lang.Get("Стол").ToUpperInvariant()+"  "+(m?.table??1)+"     ·     FT"+(m?.target??e.ft),18,White54,true),15));
        var title=TL(e.name,54,White54,true,true);title.MaxHeight=144;title.TextTrimming=TextTrimming.CharacterEllipsis;
        if(e.name.Length>40)title.FontSize=39;
        var pair=TG("* Auto *",TL(a,29,Ice54,true),TM(TL("VS",21,Gold54,true),18,0,18),TL(b,29,"#FF99B5",true));
        ((TextBlock)pair.Children[2]).TextAlignment=TextAlignment.Right;
        var band=TM(TS(cap,TM(title,0,11,0,16),new Border{Height=2,Background=BrushOf("#657289")},TM(pair,0,14)),55,12,55,48);
        band.VerticalAlignment=VerticalAlignment.Bottom;scene.Children.Add(band);
        var track=new Grid{Height=6,ClipToBounds=true,VerticalAlignment=VerticalAlignment.Bottom,Background=BrushOf("#21344C")};
        var marker=new Border{Background=BrushOf(Gold54),Width=280,HorizontalAlignment=HorizontalAlignment.Left};
        track.Children.Add(marker);scene.Children.Add(track);
        if(animated&&SystemParameters.ClientAreaAnimation){
            var sweep=new TranslateTransform();marker.RenderTransform=sweep;
            sweep.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(-280,970,TimeSpan.FromMilliseconds(960)){RepeatBehavior=RepeatBehavior.Forever});
            double f=Math.Max(0,1-(age.ElapsedMilliseconds-castBegan)/270.0);
            if(f>0){
                var slide=new TranslateTransform();band.RenderTransform=slide;
                slide.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(32*f,0,TimeSpan.FromMilliseconds(270*f)){DecelerationRatio=.8});
                CastFade(band,1-.75*f,1,(int)(270*f));
            }
        }
        var host=new Grid{Background=Brushes.Black,ClipToBounds=true,IsHitTestVisible=false};
        host.Children.Add(new Viewbox{Stretch=Stretch.Uniform,Child=scene});
        AutomationProperties.SetAutomationId(host,"TableTransition");
        return host;
    }
    static void CastDetach(ref FrameworkElement surface){
        if(surface?.Parent is Grid parent)parent.Children.Remove(surface);
        surface=null;
    }
    void CastAttach(Grid area,bool separate=false){
        if(separate){CastDetach(ref castPopCover);castWindowScreen=area;}
        else{CastDetach(ref castCover);castScreen=area;}
        if(castTarget==null)return;
        var layer=CastTitle(castCoverEvent,castTarget,true);
        area.Children.Add(layer);
        if(separate)castPopCover=layer;else castCover=layer;
    }
    void CastObs(){
        if(tourOutput==null)return;
        if(castObsTitle&&castTarget!=null){
            castCleanCover=CastTitle(castCoverEvent,castTarget,true);tourOutput.Content=castCleanCover;
        }else{tourOutput.Content=tourOutputPicture;castCleanCover=null;}
    }
    Button CastObsButton(){
        var b=ManageButton("",null);
        void Paint(){
            b.Content=(castObsTitle?"✓  ":"")+TT("Заставка в OBS","OBS transition");
            b.Foreground=BrushOf(castObsTitle?Gold54:Dim54);
        }
        Paint();
        b.Click+=(s,a)=>{castObsTitle=!castObsTitle;Paint();CastObs();};
        AutomationProperties.SetAutomationId(b,"CastObsTitle");
        return b;
    }
    void CastStart(TourEvent e,TourMatch m){
        CastStop();
        castTarget=m;castCoverEvent=e;castBegan=age.ElapsedMilliseconds;castReady=-1;
        if(castScreen!=null)CastAttach(castScreen);
        if(castWindowScreen!=null)CastAttach(castWindowScreen,true);
        CastObs();
        castSweep.Tick+=CastTick;castSweep.Start();
    }
    void CastStop(){
        castSweep.Stop();castSweep.Tick-=CastTick;
        castTarget=null;castCoverEvent=null;
        CastDetach(ref castCover);CastDetach(ref castPopCover);
        if(castCleanCover!=null)CastObs();
        castCleanCover=null;
    }
    void CastArrived(int id){
        if(castTarget?.id==id&&castReady<0)castReady=age.ElapsedMilliseconds;
    }
    void CastTick(object sender,EventArgs args){
        var now=age.ElapsedMilliseconds;
        var e=tourView=="demo"?demoCup?.Event:tourView=="event"?tourEvent:null;
        if(closing||quitting||page!="Tournaments"||castTarget==null||e==null||e.id!=castCoverEvent.id||
            now-castBegan>=10000||!e.matches.Any(x=>x.id==castTarget.id&&DemoActive(x))){CastStop();return;}
        if(castReady<0)return;
        long diff=now-Math.Max(castBegan+610,castReady);
        if(diff<0)return;
        if(diff>=140||!SystemParameters.ClientAreaAnimation){CastStop();return;}
        if(castCover!=null)castCover.Opacity=1-diff/140.0;
        if(castPopCover!=null)castPopCover.Opacity=1-diff/140.0;
    }
}
}
