using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Next {
internal sealed partial class Shell {
    // Lives on the same tournament snapshots as the desk, without subscribing
    // to another stream or disturbing the overview / director tree cameras.
    Window castWindow;
    TourTree castTree;
    Border castMap;
    TextBlock castTitle,castState,castHint;
    string castEvent="",castRound="";
    TournamentDemo castPractice;
    bool castBracket;

    TourEvent CastCurrent=>page!="Tournaments"?null:tourView=="demo"?demoCup?.Event:tourView=="event"?tourEvent:null;
    bool CastSame(TourEvent e)=>e!=null&&castEvent==e.id&&
        (InDemo(e)?ReferenceEquals(castPractice,demoCup):castPractice==null);
    void CloseCastOnExit(object sender,EventArgs args)=>CastClose();
    void CastClose(){
        castWindow?.Close();
        castPractice=null;castEvent=castRound="";castBracket=false;
    }
    void CastSelect(TourMatch chosen){
        var e=CastCurrent;
        if(!CastSame(e)||chosen==null)return;
        var m=e.matches.FirstOrDefault(x=>x.id==chosen.id);
        // A late click during a redraw must not switch to a new pairing.
        if(m==null||m.left!=chosen.left||m.right!=chosen.right||!DirectorCanWatch(e,m))return;
        if(InDemo(e))DemoChoose(m);
        else TourWatch(e,m);
    }
    void CastOpen(TourEvent e){
        if(!CastSame(CastCurrent)||!CastSame(e))return;
        if(castWindow!=null){
            if(castWindow.WindowState==WindowState.Minimized)castWindow.WindowState=WindowState.Normal;
            castWindow.Activate();return;
        }
        var bounds=SystemParameters.WorkArea;
        castTitle=TL(e.name,19,White54,true);
        castState=TL("",14,Green54,true);
        castHint=TL("",13,Dim54,false,true);
        castMap=new Border();
        var title=TM(TG("* Auto",castTitle,TM(castState,14)),5,2,5,12);
        var win=new Window{
            WindowStyle=WindowStyle.SingleBorderWindow,ResizeMode=ResizeMode.CanResize,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,ShowActivated=!Preview,
            MinWidth=560,MinHeight=340,Width=Math.Min(1100,bounds.Width*.91),Height=Math.Min(710,bounds.Height*.9),
            UseLayoutRounding=true,Background=BrushOf(Ink54),
            Content=TM(TD(title,castMap,TM(castHint,5,10,5,1)),14,12,14,12)
        };
        AutomationProperties.SetAutomationId(win,"CastBracketWindow");
        win.PreviewKeyDown+=(s,k)=>{if(k.Key==Key.Escape&&!k.IsRepeat){k.Handled=true;win.Close();}};
        Closed+=CloseCastOnExit;
        win.Closed+=(s,a)=>{
            Closed-=CloseCastOnExit;
            castWindow=null;castTree=null;castMap=null;
            castTitle=castState=castHint=null;
        };
        if(Preview){
            win.WindowStartupLocation=WindowStartupLocation.Manual;win.Left=win.Top=-30000;
        }
        castWindow=win;
        CastRefresh();
        TrackTourFloat(win);
        win.Show();
    }
    void CastRefresh(){
        var e=CastCurrent;
        if(!CastSame(e)){CastClose();return;}
        if(castWindow==null)return;
        castWindow.Title="SF3 Next   /   "+TT("Сетка","Bracket")+"   /   "+e.name;
        castTitle.Text=e.name;
        int live=e.matches.Count(m=>m.state=="playing");
        int completed=e.matches.Count(m=>m.state=="done"||m.state=="bye");
        castState.Text=TourState(e)+(e.matches.Length==0?"":"    ·    "+completed+" / "+e.matches.Length)+
            (live>0?"    ·    "+live+" LIVE":"");
        castState.Foreground=BrushOf(e.state=="done"||e.state=="paused"?Gold54:e.state=="live"?Green54:Dim54);
        castHint.Text=e.matches.Any(m=>DirectorCanWatch(e,m))
            ?TT("Нажмите на активную пару, чтобы переключить эфир.","Click a live match to switch the broadcast.")
            :TT("Сетка обновляется вместе с турниром.","The bracket updates with the tournament.");
        var body=e.state=="open"?SeedBoard(e,DrawView.Window):TourSurface(e,CastSelect,ref castTree,stable:true);
        if(castMap.Child!=body)castMap.Child=body;
    }

    FrameworkElement CastSide(TourEvent e,FrameworkElement tables){
        if(!CastSame(e)){
            CastClose();castEvent=e.id;castPractice=InDemo(e)?demoCup:null;
        }
        Button Tab(string text,string id,bool chosen,Action onClick){
            var b=TLink(text,onClick,chosen);
            b.Margin=new Thickness(0);b.Padding=new Thickness(4,1,4,1);b.FontSize=13;b.Height=32;
            b.HorizontalAlignment=HorizontalAlignment.Stretch;
            AutomationProperties.SetAutomationId(b,id);
            return b;
        }
        void Show(bool value){
            if(castBracket==value)return;
            castBracket=value;TourRender();
        }
        var pop=Tab(TT("В окне  ↗","Pop out  ↗"),"CastOpenBracket",false,()=>CastOpen(e));
        pop.Foreground=BrushOf(Ice54);
        pop.ToolTip=TT("Открыть сетку в отдельном окне","Open the bracket in a separate window");
        AutomationProperties.SetName(pop,pop.ToolTip.ToString());
        var tabs=TG("* 3 * 3 87",
            Tab(TT("Столы","Tables"),"CastTables",!castBracket,()=>Show(false)),null,
            Tab(TT("Сетка","Bracket"),"CastBracket",castBracket,()=>Show(true)),null,pop);
        var body=castBracket?CastRounds(e):tables??TL(TT("Нет активных столов","No live tables"),14,Dim54,true);
        return TD(TM(tabs,0,0,2,8),body);
    }
    // A round at a time keeps names and scores readable in the 254 px rail.
    // The full-size window shows the connectors and all lanes together.
    FrameworkElement CastRounds(TourEvent e){
        tourScroll=null;
        if(e.state=="open")return SeedBoard(e,DrawView.Sidebar);
        if(e.matches.Length==0)return TL(TT("Сетка появится после жеребьёвки.","The bracket will appear after seeding."),14,Dim54,false,true);
        string KeyFor(TourMatch m)=>m.stage+"/"+m.group+"/"+m.round;
        var rounds=e.matches.OrderBy(m=>m.id).GroupBy(KeyFor).ToArray();
        string Caption(TourMatch[] lane){
            var m=lane[0];
            if(m.stage=="upper"&&e.format!="de"){
                if(lane.Length==1)return TT("Финал","Final");
                if(lane.Length==2)return TT("Полуфиналы","Semifinals");
                if(lane.Length==4)return TT("Четвертьфиналы","Quarterfinals");
                return TT("Раунд ","Round ")+m.round;
            }
            if(m.stage=="group")return TourStage(m.stage)+" "+m.group+"   /   "+TT("Тур ","Round ")+m.round;
            if(m.stage=="final"||m.stage=="reset"||m.stage=="bronze")return TourStage(m.stage);
            return TourStage(m.stage)+" "+m.round;
        }
        int selected=Array.FindIndex(rounds,g=>g.Key==castRound);
        int airing=InDemo(e)?demoMain:TourIsWatching(e)?hall.watch.tourMatch:0;
        var active=e.matches.FirstOrDefault(m=>m.id==airing&&m.state=="playing")??
            e.matches.FirstOrDefault(m=>m.state=="playing")??e.matches.FirstOrDefault(m=>m.state=="called");
        if(selected<0)selected=active==null?0:Array.FindIndex(rounds,g=>g.Key==KeyFor(active));
        var picker=TourCombo(rounds.Select(g=>Caption(g.ToArray())).ToArray(),selected);
        AutomationProperties.SetAutomationId(picker,"CastRound");
        picker.SelectionChanged+=(s,a)=>{
            if(picker.SelectedIndex<0)return;
            castRound=rounds[picker.SelectedIndex].Key;TourRender();
        };
        var rows=TS();rows.VerticalAlignment=VerticalAlignment.Top;
        foreach(var m in rounds[selected].OrderBy(x=>x.index).ThenBy(x=>x.id)){
            bool canWatch=DirectorCanWatch(e,m);
            string label=TourStatus(m.state)+(m.table>0&&(m.state=="playing"||m.state=="called")?"  ·  "+Lang.Get("Стол")+" "+m.table:"");
            var badge=TL(label,12,canWatch?Green54:m.state=="review"?Red54:Dim54,true);
            var heading=TG("Auto *",TM(TL("#"+m.id+"   FT"+m.target,12,Dim54,true),0,0,12),badge);
            badge.HorizontalAlignment=HorizontalAlignment.Right;
            FrameworkElement Seat(string id,int from,int score){
                bool known=!string.IsNullOrEmpty(id);
                bool won=known&&m.winner==id;
                bool drop=m.stage=="bronze"||m.stage=="lower"&&e.matches.Any(x=>x.id==from&&x.stage=="upper");
                string name=known?TourName(e,id):from==0?"—":(drop?TT("Проигравший","Loser"):TT("Победитель","Winner"))+" #"+from;
                var text=TL(name,14,won?Green54:known?White54:Dim54,known);
                return TM(TG("* Auto",text,TM(TL(known&&m.state!="bye"?score.ToString():"–",15,won?Green54:Ice54,true),6)),0,3);
            }
            var tile=TB(TS(heading,Seat(m.left,m.fromLeft,m.leftWins),Seat(m.right,m.fromRight,m.rightWins)),
                airing==m.id?"#162E3E":Surface54,9,7,airing==m.id?Ice54:canWatch?Green54:Line54);
            if(!canWatch){rows.Children.Add(TM(tile,0,0,4,7));continue;}
            var choose=TA("",()=>CastSelect(m));
            choose.Height=double.NaN;choose.Margin=choose.Padding=new Thickness(0);
            choose.HorizontalAlignment=HorizontalAlignment.Stretch;choose.VerticalAlignment=VerticalAlignment.Stretch;
            choose.ToolTip=Lang.Get("Смотреть бой")+"   ·   "+TourName(e,m.left)+" vs "+TourName(e,m.right);
            choose.Cursor=Cursors.Hand;
            AutomationProperties.SetName(choose,choose.ToolTip.ToString());
            AutomationProperties.SetAutomationId(choose,"CastMatch_"+m.id);
            tile.IsHitTestVisible=false;
            var layer=new Grid();layer.Children.Add(choose);layer.Children.Add(tile);
            choose.MouseEnter+=(s,a)=>tile.BorderBrush=BrushOf(Gold54);
            choose.MouseLeave+=(s,a)=>tile.BorderBrush=BrushOf(airing==m.id?Ice54:Green54);
            rows.Children.Add(TM(layer,0,0,4,7));
        }
        return TD(TM(picker,0,0,4,8),tourScroll=TScroll(rows));
    }
}
}
