using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Next {
internal sealed partial class Shell {
    // The lobby replaces snapshots, but the surface keeps the current camera and
    // focused controls. The server owns every slot, result and qualification.
    TourTree fullTree,overviewTree,directorTree;
    string TreeIdentity(TourEvent e)=>InDemo(e)?DemoIdentity:TourMe;
    FrameworkElement TournamentBracket(TourEvent e,Action<TourMatch> select=null,bool compact=false,bool side=false){
        if(side)return TourSurface(e,select,ref directorTree,side:true);
        if(compact)return TourSurface(e,select,ref overviewTree,compact:true);
        return TourSurface(e,select,ref fullTree);
    }
    FrameworkElement TourSurface(TourEvent e,Action<TourMatch> select,ref TourTree lastTree,bool compact=false,bool side=false,bool stable=false){
        var matches=(e.matches??Array.Empty<TourMatch>()).Where(m=>m!=null&&m.id>0)
            .GroupBy(m=>m.id).Select(g=>g.First()).OrderBy(m=>m.id).ToArray();
        if(matches.Length==0){
            lastTree=null;
            return new Border{Background=BrushOf(Primer.Canvas),CornerRadius=new CornerRadius(8),
                Padding=new Thickness(25),Child=TourTree.Caption(
                TT("Сетка появится после жеребьёвки","The bracket will appear after seeding"),16,Primer.Muted,true)};
        }
        var shape=e.format+";"+string.Join(";",matches.Select(m=>string.Join("/",m.id,m.stage,m.round,m.index,m.group,m.fromLeft,m.fromRight)));
        if(lastTree==null||lastTree.EventId!=e.id||lastTree.Shape!=shape||lastTree.Language!=Lang.Code||
            lastTree.PaletteIndex!=Palette.Current||lastTree.Me!=TreeIdentity(e)){
            var before=lastTree?.EventId==e.id?lastTree:null;
            lastTree=new TourTree(this,e,matches,shape,before,compact,side);

        }
        lastTree.Refresh(e,matches,select);
        return lastTree.ShellView(stable);
    }

    sealed class TourTree {
        const double Card=212,DX=244;
        double HeaderHeight=>compact?18:22;
        double RowHeight=>compact?25:30;
        double High=>HeaderHeight+2*RowHeight+2;
        double DY=>compact?77:96;
        const string Gold="#FFD268",Green="#6ADDAD",Pink="#F79A92";
        internal readonly string EventId,Shape,Me,Language=Lang.Code;
        internal readonly int PaletteIndex=Palette.Current;
        readonly Shell owner;
        readonly DockPanel root=new DockPanel{LastChildFill=true};
        readonly Canvas map=new Canvas{Background=BrushOf(Primer.Canvas)};
        readonly ScrollViewer scroll=new ScrollViewer{HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=BrushOf(Primer.Canvas),CanContentScroll=false};
        readonly ScaleTransform scale;
        readonly bool compact,side;
        bool manualZoom;
        double firstLane;
        readonly TextBlock zoomLabel;
        readonly Button mine;
        readonly Dictionary<int,Slot> slots=new Dictionary<int,Slot>();
        readonly List<Wire> lines=new List<Wire>();
        readonly List<Tuple<string,double,double>> jumps=new List<Tuple<string,double,double>>();
        Dictionary<string,TourPlayer> roster;
        Action<TourMatch> select;
        Slot mySlot;
        sealed class Slot {
            internal TourMatch Model;
            internal readonly Button Tile=new Button{Width=Card,Padding=new Thickness(0),
                Margin=new Thickness(0),BorderThickness=new Thickness(1)};
            internal string A,B;
            internal object Stamp;
            internal double X,Y;
            internal int Lane;
        }
        sealed class Wire {
            internal Slot From;
            internal Polyline Path;
        }
        internal static TextBlock Caption(string s,double size,string color,bool bold=false){
            var t=ProfileText(s,size,color,bold);
            t.HorizontalAlignment=HorizontalAlignment.Center;
            t.TextAlignment=TextAlignment.Center;
            return t;
        }
        static void Put(Canvas parent,FrameworkElement child,double x,double y){
            Canvas.SetLeft(child,x);Canvas.SetTop(child,y);parent.Children.Add(child);
        }
        static string Tint(string color,string alpha)=>"#"+alpha+color.Substring(1);
        static Button Command(string title,Action click,string color=Primer.Text){
            var b=new Button{Content=title,Height=28,MinWidth=30,Padding=new Thickness(9,1,9,1),FontSize=13,
                Background=BrushOf(Primer.Control),Foreground=BrushOf(color),Margin=new Thickness(0,0,5,0)};
            b.Click+=(sender,args)=>click();
            return b;
        }
        internal TourTree(Shell shell,TourEvent e,TourMatch[] matches,string shape,TourTree old,bool compact,bool side){
            this.compact=compact;this.side=side;
            owner=shell;Me=owner.TreeIdentity(e);Shape=shape;EventId=e.id;
            double factor=old?.scale.ScaleX??1;
            scale=new ScaleTransform(factor,factor);
            map.LayoutTransform=scale;
            Arrange(e,matches,old);
            var controls=new DockPanel{Margin=new Thickness(9,7,4,7)};
            DockPanel.SetDock(controls,Dock.Top);root.Children.Add(controls);
            var tools=new StackPanel{Orientation=Orientation.Horizontal};DockPanel.SetDock(tools,Dock.Right);
            controls.Children.Add(tools);
            mine=Command(TT("Мой матч","My match"),()=>Jump(mySlot.X-12,mySlot.Y-34),Primer.MenuActive);
            tools.Children.Add(mine);
            var less=Command("−",()=>Zoom(-.1));
            var more=Command("+",()=>Zoom(.1));
            AutomationProperties.SetName(less,TT("Уменьшить","Zoom out"));
            AutomationProperties.SetName(more,TT("Увеличить","Zoom in"));
            if(!compact)tools.Children.Add(less);
            zoomLabel=Caption(Math.Round(factor*100)+"%",12,Primer.Muted,true);zoomLabel.Width=46;
            var reset=Command("",()=>Zoom(1-scale.ScaleX));reset.Content=zoomLabel;reset.Padding=new Thickness(0);
            if(compact){
                var open=Command(TT("Вся сетка  ↗","Full bracket  ↗"),()=>owner.TourTab("bracket"),Primer.Blue);
                AutomationProperties.SetAutomationId(open,"TournamentExpandBracket");
                tools.Children.Add(open);
                scroll.SizeChanged+=(s,a)=>FitPreview();
                scroll.Loaded+=(s,a)=>FitPreview();
            }else{
                reset.ToolTip=TT("Исходный размер","Actual size");tools.Children.Add(reset);tools.Children.Add(more);
                if(side){
                    scroll.SizeChanged+=(s,a)=>FitDirector();
                    scroll.Loaded+=(s,a)=>FitDirector();
                }
            }
            var sections=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
            foreach(var jump in jumps.OrderBy(j=>j.Item2>0?1:0))sections.Children.Add(Command(jump.Item1,()=>Jump(jump.Item2,jump.Item3),Primer.Blue));
            controls.Children.Add(sections);
            scroll.Content=map;root.Children.Add(scroll);
            scroll.PreviewMouseWheel+=(s,a)=>{
                if(compact)return;
                if((Keyboard.Modifiers&ModifierKeys.Control)!=0){Zoom(a.Delta>0?.1:-.1);a.Handled=true;}
                else if((Keyboard.Modifiers&ModifierKeys.Shift)!=0||scroll.ScrollableHeight==0){
                    scroll.ScrollToHorizontalOffset(scroll.HorizontalOffset-a.Delta);a.Handled=true;
                }
            };
            if(old!=null){
                scroll.ScrollToHorizontalOffset(old.scroll.HorizontalOffset);
                scroll.ScrollToVerticalOffset(old.scroll.VerticalOffset);
            }
        }
        void FitDirector(){
            if(manualZoom||scroll.ActualWidth<50||scroll.ActualHeight<50||map.Width<1||map.Height<1)return;
            double fit=Math.Min((scroll.ActualWidth-4)/map.Width,(scroll.ActualHeight-4)/map.Height);
            double z=Math.Max(.78,Math.Min(1,Math.Floor(fit*100)/100));
            if(Math.Abs(scale.ScaleX-z)>.001)scale.ScaleX=scale.ScaleY=z;
            zoomLabel.Text=Math.Round(z*100)+"%";
        }
        void FitPreview(){
            if(scroll.ActualWidth<50||scroll.ActualHeight<50||map.Width<1||firstLane<1)return;
            // Keep each round in sight horizontally. Long brackets scroll by lane.
            double width=(scroll.ActualWidth-SystemParameters.VerticalScrollBarWidth-3)/map.Width;
            double height=Math.Max(.70,(scroll.ActualHeight-1)/firstLane);
            var z=Math.Min(1,Math.Min(width,height));
            if(Math.Abs(scale.ScaleX-z)>.001)scale.ScaleX=scale.ScaleY=z;
        }
        void Jump(double x,double y){
            scroll.ScrollToHorizontalOffset(Math.Max(0,x*scale.ScaleX));
            scroll.ScrollToVerticalOffset(Math.Max(0,y*scale.ScaleY));
        }
        void Zoom(double step){
            manualZoom=true;
            double z=scale.ScaleX, next=Math.Round(Math.Max(.4,Math.Min(1.6,z+step)),1);
            if(next==z)return;
            double x=(scroll.HorizontalOffset+scroll.ViewportWidth/2)/z;
            double y=(scroll.VerticalOffset+scroll.ViewportHeight/2)/z;
            scale.ScaleX=scale.ScaleY=next;zoomLabel.Text=Math.Round(next*100)+"%";
            scroll.ScrollToHorizontalOffset(x*next-scroll.ViewportWidth/2);
            scroll.ScrollToVerticalOffset(y*next-scroll.ViewportHeight/2);
        }
        internal FrameworkElement ShellView(bool stable){
            if(stable&&root.Parent is Border attached)return attached;
            if(root.Parent is Border previous)previous.Child=null;
            return new Border{Background=BrushOf(Primer.Surface),BorderBrush=BrushOf(Primer.Border),
                BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),Child=root,MinHeight=compact?98:140};
        }

        // Lanes use an independent depth per round. Loser drops between lanes
        // are shown as source labels, never as lines crossing unrelated matches.
        void Arrange(TourEvent e,TourMatch[] matches,TourTree old){
            double top=0,wide=0;
            int lane=0;
            void Part(IEnumerable<TourMatch> source,string title,string accent,bool jump=true){
                var columns=source.GroupBy(m=>new{m.stage,m.round})
                    .OrderBy(g=>g.Key.stage=="final"?1:g.Key.stage=="reset"?2:g.Key.stage=="bronze"?3:0)
                    .ThenBy(g=>g.Key.round).Select(g=>g.OrderBy(m=>m.index).ThenBy(m=>m.id).ToArray()).ToArray();
                if(columns.Length==0)return;
                lane++;
                if(jump)jumps.Add(Tuple.Create(title,0d,top));
                double n=columns.Max(col=>col.Length),area=n*DY;
                wide=Math.Max(wide,columns.Length*DX-DX+Card+32);
                var rule=new Border{Width=3,Height=16,Background=BrushOf(accent),CornerRadius=new CornerRadius(1)};
                Put(map,rule,16,top+(compact?9:13));
                var laneName=Caption(title,15,accent,true);
                Put(map,laneName,25,top+(compact?6:10));
                for(int c=0;c<columns.Length;c++){
                    var col=columns[c];double x=16+c*DX;
                    var m=col[0];bool isGrand=m.stage=="final"||m.stage=="reset";
                    string label=m.stage=="final"?TT("Гранд-финал","Grand final"):
                        m.stage=="reset"?TT("Решающий финал","Grand final reset"):
                        m.stage=="bronze"?TT("За 3-е место","Third place"):
                        m.stage=="lower"&&col.Length==1&&c==columns.Length-1?TT("Финал нижней сетки","Lower final"):
                        m.stage=="upper"&&col.Length==1?(e.format=="de"?TT("Финал верхней сетки","Upper final"):TT("Финал","Final")):
                        m.stage=="upper"&&col.Length==2?TT("Полуфинал","Semifinals"):
                        m.stage=="upper"&&col.Length==4?TT("Четвертьфинал","Quarterfinals"):
                        TT("Раунд ","Round ")+m.round;
                    if(m.stage=="final")jumps.Add(Tuple.Create(TT("Финал","Final"),x-16,Math.Max(top,top+area/2-110)));
                    var cap=Caption(label,13,isGrand?Gold:Primer.Muted,true);
                    cap.Width=Card;cap.TextAlignment=TextAlignment.Left;
                    Put(map,cap,x,top+(compact?27:36));
                    for(int i=0;i<col.Length;i++){
                        var model=col[i];
                        double y=top+(compact?46:60)+Math.Round((i+.5)*area/col.Length-High/2);
                        var slot=new Slot{Model=model,X=x,Y=y,Lane=lane};
                        if(old!=null&&old.slots.TryGetValue(model.id,out var prev)){slot.A=prev.A;slot.B=prev.B;}
                        slot.Tile.Height=High;slots[model.id]=slot;
                        slot.Tile.Click+=(s,a)=>select?.Invoke(slot.Model);
                        AutomationProperties.SetAutomationId(slot.Tile,"TournamentMatch"+model.id);
                        Put(map,slot.Tile,x,y);
                    }
                }
                top+=area+(compact?54:70);
                if(lane==1)firstLane=top;
            }
            var groups=matches.Where(m=>m.stage=="group").GroupBy(m=>m.group).OrderBy(g=>g.Key).ToArray();
            if(groups.Length>0)jumps.Add(Tuple.Create(TT("Группы","Groups"),0d,top));
            foreach(var g in groups)Part(g,TT("Группа ","Group ")+g.Key,Primer.Blue,false);
            Part(matches.Where(m=>m.stage=="rr"),TT("Круговой турнир","Round robin"),Primer.Blue);
            Part(matches.Where(m=>m.stage=="swiss"),TT("Швейцарская система","Swiss"),Primer.Blue);
            Part(matches.Where(m=>m.stage=="upper"||m.stage=="final"||m.stage=="reset"||m.stage=="bronze"),
                e.format=="de"?TT("Верхняя сетка","Winners"):TT("Плей-офф","Playoffs"),Primer.Blue);
            Part(matches.Where(m=>m.stage=="lower"),TT("Нижняя сетка","Losers"),Primer.Line);
            map.Height=top;map.Width=wide;
            foreach(var s in slots.Values){
                if(s.Model.stage=="bronze")continue;
                foreach(int id in new[]{s.Model.fromLeft,s.Model.fromRight}.Distinct()){
                    if(!slots.TryGetValue(id,out var src)||src.Lane!=s.Lane||s.X-src.X!=DX)continue;
                    double x=src.X+Card, y=src.Y+High/2, mid=x+(DX-Card)/2, end=s.Y+High/2;
                    var line=new Polyline{StrokeThickness=2,StrokeLineJoin=PenLineJoin.Round,
                        Points=new PointCollection{new Point(x,y),new Point(mid,y),new Point(mid,end),new Point(s.X,end)},
                        IsHitTestVisible=false};
                    Panel.SetZIndex(line,-1);map.Children.Add(line);lines.Add(new Wire{From=src,Path=line});
                }
            }
        }

        TourPlayer Player(string id)=>!string.IsNullOrEmpty(id)&&roster.TryGetValue(id,out var p)?p:null;
        static bool Over(TourMatch m)=>m.state=="done"||m.state=="bye";
        static string Status(TourMatch m){
            switch(m.state){
                case "done":return TT("Завершён","Complete");
                case "bye":return TT("Проход","Bye");
                case "called":return TT("Сбор","Ready check");
                case "playing":return TT("В бою","Live")+(m.table>0?"  ·  "+TT("Стол ","Table ")+m.table:"");
                case "review":return TT("У судьи","In review");
                case "held":return TT("Пауза","Held");
                case "queued":return TT("В очереди","Queued");
                default:return TT("Ожидание","Waiting");
            }
        }
        static string StateColor(TourMatch m){
            switch(m.state){
                case "playing":return Green;
                case "review":return Pink;
                case "held":return Gold;
                case "called":case "queued":return Primer.Blue;
                default:return Primer.Muted;
            }
        }
        string EmptySlot(TourMatch m,int source){
            if(source!=0&&slots.TryGetValue(source,out var before)){
                bool drop=m.stage=="bronze"||m.stage=="lower"&&before.Model.stage=="upper";
                if(m.stage=="reset")return TT("Финалист","Finalist");
                return (drop?TT("Проигравший","Loser"):TT("Победитель","Winner"))+" #"+source;
            }
            return m.state=="bye"?TT("Без соперника","Bye"):TT("Ожидание","Waiting");
        }
        internal void Refresh(TourEvent e,TourMatch[] matches,Action<TourMatch> action){
            select=action;
            roster=(e.players??Array.Empty<TourPlayer>()).Where(p=>p!=null&&!string.IsNullOrEmpty(p.id))
                .GroupBy(p=>p.id).ToDictionary(g=>g.Key,g=>g.First());
            foreach(var m in matches)slots[m.id].Model=m;
            foreach(var m in matches){
                var s=slots[m.id];var a=Player(m.left);var b=Player(m.right);
                s.Tile.IsHitTestVisible=s.Tile.Focusable=action!=null;
                var stamp=new {selected=side&&owner.directorPick==m.id,m.left,m.right,m.leftWins,m.rightWins,m.target,m.winner,m.state,
                    m.leftReady,m.rightReady,m.table,m.reason,m.watchers,
                    an=a?.name,ac=a?.country,av=a?.avatar,ao=a?.online,ast=a?.status,
                    bn=b?.name,bc=b?.country,bv=b?.avatar,bo=b?.online,bst=b?.status};
                if(stamp.Equals(s.Stamp))continue;
                UpdateSlot(s,a,b);
                s.A=m.left??"";s.B=m.right??"";s.Stamp=stamp;
            }
            foreach(var line in lines){
                var m=line.From.Model;
                line.Path.Stroke=BrushOf(string.IsNullOrEmpty(m.winner)?Primer.Border:
                    m.winner==Me?Primer.MenuActive:"#8A79C0FF");
            }
            mySlot=Me.Length==0?null:slots.Values.Where(s=>s.Model.left==Me||s.Model.right==Me)
                .OrderBy(s=>Over(s.Model)?2:s.Model.state=="playing"||s.Model.state=="called"?0:1)
                .ThenByDescending(s=>s.Model.id).FirstOrDefault();
            mine.Visibility=mySlot==null?Visibility.Collapsed:Visibility.Visible;
        }
        void UpdateSlot(Slot slot,TourPlayer a,TourPlayer b){
            var m=slot.Model;
            string state=Status(m),accent=StateColor(m);
            bool mineHere=Me.Length!=0&&(m.left==Me||m.right==Me),playing=m.state=="playing";
            var tile=slot.Tile;
            bool selected=side&&owner.directorPick==m.id;
            tile.Background=BrushOf(selected?"#203851":Primer.Panel);
            tile.BorderBrush=BrushOf(selected?Gold:mineHere?Primer.MenuActive:playing?Green:
                m.state=="review"?Pink:m.state=="called"?Primer.Blue:Primer.Border);
            var body=new StackPanel{Width=Card-2,Height=High-2};
            var header=new DockPanel{Height=HeaderHeight,Background=BrushOf(playing?"#144DDBA2":Primer.Control)};
            var number=Caption("#"+m.id+"   ·   FT"+m.target,11,mineHere?Primer.MenuActive:Primer.Muted,true);
            number.Margin=new Thickness(9,0,6,0);header.Children.Add(number);
            var badge=Caption((playing?"●  ":"")+state,11,accent,true);
            badge.HorizontalAlignment=HorizontalAlignment.Right;badge.Margin=new Thickness(0,0,9,0);
            header.Children.Add(badge);body.Children.Add(header);
            string first=a?.name??EmptySlot(m,m.fromLeft),second=b?.name??EmptySlot(m,m.fromRight);
            var topRow=Row(m,a,first,true);var bottomRow=Row(m,b,second,false);
            body.Children.Add(topRow);body.Children.Add(bottomRow);
            tile.Content=body;
            var hint="#"+m.id+"   ·   FT"+m.target+"   ·   "+state+"\n"+first+"    "+m.leftWins+" – "+m.rightWins+"    "+second;
            if(!Over(m)){
                string Activity(TourPlayer p,bool ready){
                    if(!p.online)return TT("Не в сети","Offline");
                    if(m.state=="called")return ready?TT("Готов","Ready"):TT("Ожидаем ответ","Awaiting response");
                    if(m.state=="playing"||p.status=="playing")return TT("В бою","Playing");
                    if(p.status=="watching")return TT("Смотрит","Watching");
                    return TT("В сети","Online");
                }
                if(a!=null)hint+="\n"+first+"   ·   "+Activity(a,m.leftReady);
                if(b!=null)hint+="\n"+second+"   ·   "+Activity(b,m.rightReady);
            }
            if(m.watchers>0)hint+="\n"+TT("Зрителей","Viewers")+"  "+m.watchers;
            if(!string.IsNullOrWhiteSpace(m.reason))hint+="\n"+m.reason;
            tile.ToolTip=hint;
            AutomationProperties.SetName(tile,hint);
            if(!SystemParameters.ClientAreaAnimation)return;
            if(slot.A!=null&&slot.A!=m.left&&a!=null)Advance(slot,m.fromLeft,topRow,a,0);
            if(slot.B!=null&&slot.B!=m.right&&b!=null)Advance(slot,m.fromRight,bottomRow,b,1);
        }
        Border Row(TourMatch m,TourPlayer p,string label,bool left){
            bool won=p!=null&&p.id==m.winner,me=p!=null&&p.id==Me,finished=Over(m);
            var grid=new DockPanel{Height=RowHeight-1,LastChildFill=true};
            string color=won?Green:me?Primer.MenuActive:Primer.Text;
            var score=Caption(p==null||m.state=="bye"?"–":(left?m.leftWins:m.rightWins).ToString(),
                15,won?Green:finished||p==null?Primer.Muted:Primer.Text,true);
            var block=new Border{Child=score,Width=30,Background=BrushOf(won?"#214CE4AE":"#650D1117")};
            DockPanel.SetDock(block,Dock.Right);grid.Children.Add(block);
            if(p!=null){
                var head=owner.TreeAvatar(p,22);head.Margin=new Thickness(6,0,6,0);
                grid.Children.Add(head);
                var flag=CountryFlag(p.country,15);
                if(flag!=null)grid.Children.Add(flag);
                bool ready=m.state=="called"&&(left?m.leftReady:m.rightReady);
                if(won||ready||(!finished&&m.state=="called")){
                    var indicator=Caption(won||ready?"✓":p.online?"○":"×",13,won||ready?Green:p.online?Primer.Muted:Pink,true);
                    indicator.Width=19;DockPanel.SetDock(indicator,Dock.Right);grid.Children.Add(indicator);
                }
            }
            var name=ProfileText(label,p==null?12:13,p==null||finished&&!won?Primer.Muted:color,p!=null);
            name.Margin=new Thickness(p==null?9:0,0,3,0);
            grid.Children.Add(name);
            return new Border{Child=grid,Height=RowHeight,Background=BrushOf(won?"#134CE4AE":me?"#13EAC54F":Primer.Panel),
                BorderThickness=new Thickness(0,left?0:1,0,0),BorderBrush=BrushOf(Primer.Raised)};
        }
        // A short flight follows confirmed advances only. Skipping remote lanes
        // avoids creating long animations that obscure the rest of the board.
        void Advance(Slot to,int source,Border row,TourPlayer p,int side){
            bool next=slots.TryGetValue(source,out var from)&&from.Lane==to.Lane&&to.X-from.X==DX&&
                Math.Abs(from.Y-to.Y)<DY*3&&map.IsVisible;
            var travel=new TranslateTransform();
            row.RenderTransform=travel;
            var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
            var duration=TimeSpan.FromMilliseconds(next?460:250);
            var delay=TimeSpan.FromMilliseconds(next?150:0);
            travel.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(-28,0,duration){EasingFunction=ease,
                BeginTime=delay,FillBehavior=FillBehavior.Stop});
            row.Opacity=0;
            var appear=new DoubleAnimation(0,1,duration){BeginTime=delay,EasingFunction=ease};
            appear.Completed+=(s,a)=>{row.Opacity=1;row.BeginAnimation(UIElement.OpacityProperty,null);};
            row.BeginAnimation(UIElement.OpacityProperty,appear);
            if(!next)return;
            double x=from.X+Card-11,y=from.Y+High/2-11,dy=to.Y+HeaderHeight+RowHeight*(.5+side)-10-y;
            var token=owner.TreeAvatar(p,22);
            token.RenderTransform=new TranslateTransform();
            token.IsHitTestVisible=false;
            Panel.SetZIndex(token,8);Put(map,token,x,y);
            var move=(TranslateTransform)token.RenderTransform;
            move.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(0,dy,duration){EasingFunction=ease});
            var glide=new DoubleAnimation(0,to.X+7-x,duration){EasingFunction=ease};
            glide.Completed+=(sender,args)=>map.Children.Remove(token);
            move.BeginAnimation(TranslateTransform.XProperty,glide);
        }
    }

    Border TreeAvatar(TourPlayer p,double size){
        var face=new Image{Source=p!=null&&p.avatar>=0&&portraits.TryGetValue(p.avatar,out var image)?image:neutralPortrait,
            Width=size,Height=size,Stretch=Stretch.UniformToFill,Clip=new EllipseGeometry(new Point(size/2,size/2),size/2,size/2)};
        RenderOptions.SetBitmapScalingMode(face,BitmapScalingMode.HighQuality);
        return new Border{Width=size,Height=size,CornerRadius=new CornerRadius(size/2),
            Background=BrushOf(Primer.Border),Child=face,VerticalAlignment=VerticalAlignment.Center};
    }

    Border medalFrame;
    object medalStamp;
    FrameworkElement TournamentPodium(TourEvent e){
        TourPlayer Winner(int place)=>e.players?.FirstOrDefault(p=>p!=null&&p.place==place);
        var podium=new[]{Winner(3),Winner(1),Winner(2)};
        if(podium[1]==null)return new Border{Visibility=Visibility.Collapsed};
        object Key(TourPlayer p)=>p==null?null:new{p.name,p.id,p.avatar,p.country};
        var stamp=new {e.id,palette=Palette.Current,Lang.Code,a=Key(podium[0]),b=Key(podium[1]),c=Key(podium[2])};
        if(!stamp.Equals(medalStamp)){
            medalStamp=stamp;
            medalFrame=new Border{Child=BuildMedals(podium),Background=BrushOf(Primer.Canvas),
                CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),BorderBrush=BrushOf(Primer.Raised)};
        }
        if(medalFrame.Parent is Border previous)previous.Child=null;
        return new Border{Child=medalFrame,MaxHeight=252};
    }
    FrameworkElement BuildMedals(TourPlayer[] podium){
        var board=new Canvas{Width=960,Height=248,ClipToBounds=true};
        void Place(FrameworkElement child,double x,double y){
            Canvas.SetLeft(child,x);Canvas.SetTop(child,y);board.Children.Add(child);
        }
        // Draw the stage as a single visual, so its highlights and confetti
        // cannot intercept clicks or run timers during play.
        var art=new DrawingGroup();
        var positions=new[]{3,1,2};
        var metals=new[]{Color.FromRgb(238,154,99),Color.FromRgb(255,209,94),Color.FromRgb(191,216,239)};
        var plinthY=new[]{204,164,188};
        var centerX=new[]{212,480,748};
        var centers=new[]{117,81,101};
        var radii=new[]{34,45,38};
        Color Alpha(Color c,byte a)=>Color.FromArgb(a,c.R,c.G,c.B);
        Color Base(string code)=>((SolidColorBrush)BrushOf(code)).Color;
        Brush Metal(Color c,byte a=255)=>new SolidColorBrush(Alpha(c,a));
        Point Pt(double x,double y)=>new Point(x,y);
        using(var dc=art.Open()){
            dc.PushClip(new RectangleGeometry(new Rect(0,0,960,248)));
            var baseColor=Base(Primer.Canvas);
            dc.DrawRectangle(new RadialGradientBrush(Palette.Mix(baseColor,metals[1],.13),baseColor){
                RadiusX=.44,RadiusY=.95,GradientOrigin=Pt(.5,.4),Center=Pt(.5,.4)},null,new Rect(0,0,960,248));
            for(int i=0;i<3;i++){
                if(podium[i]==null)continue;
                Color tone=metals[i];double cx=centerX[i],cy=centers[i],r=radii[i],y=plinthY[i];
                var halo=new RadialGradientBrush(Alpha(tone,52),Alpha(tone,0));
                dc.DrawEllipse(halo,null,Pt(cx,cy),r*2.35,r*2.35);
                // Open radial markers and two laurel branches.
                for(int sign=-1;sign<=1;sign+=2){
                    for(int j=0;j<7;j++){
                        double phi=(j-3)*Math.PI/21,length=j%3==0?11:5;
                        Point Ray(double span)=>Pt(cx+Math.Cos(phi)*span*sign,cy+Math.Sin(phi)*span);
                        dc.DrawLine(new Pen(Metal(tone,96),1.2),Ray(r+10),Ray(r+10+length));
                    }
                    if(i==1){
                        for(int j=0;j<6;j++){
                            double x=cx+sign*(67+3*j-.69*j*j),yy=cy+35-j*11;
                            dc.PushTransform(new RotateTransform(sign*(48-j*6),x,yy));
                            dc.DrawEllipse(Metal(tone,(byte)(200-j*16)),null,Pt(x,yy),2.6,7);
                            dc.Pop();
                        }
                    }
                }
                dc.DrawEllipse(Metal(tone,36),new Pen(Metal(tone,114),1),Pt(cx,cy),r+6,r+6);
                dc.DrawEllipse(Metal(baseColor),new Pen(Metal(tone),2.2),Pt(cx,cy),r+2,r+2);
                // Tapered, graduated steps. The platform and the numeral have
                // independent labels so a long nickname never covers a medal.
                double w=260;
                dc.DrawRectangle(new LinearGradientBrush(Palette.Mix(baseColor,tone,.25),
                    Palette.Mix(baseColor,tone,.04),90),null,new Rect(cx-w/2,y,w,249-y));
                dc.DrawRectangle(new LinearGradientBrush(Alpha(tone,52),Alpha(tone,192),0),null,new Rect(cx-w/2,y,w,3));
                for(int s=-1;s<=1;s+=2){
                    double x=cx+s*w/2;
                    dc.DrawLine(new Pen(Metal(tone,96),1),Pt(x,y+3),Pt(x,248));
                    for(int j=0;j<6;j++){
                        double a=cx+s*(58+j*11);
                        dc.DrawLine(new Pen(Metal(tone,33),3),Pt(a,y+9),Pt(a-s*6,y+19));
                    }
                }
            }
            var crown=Geometry.Parse("M 461 12 L 472 18 L 480 6 L 488 18 L 499 12 L 494 27 H 466 Z M 467 29 H 493 V 32 H 467 Z");
            dc.DrawGeometry(new LinearGradientBrush(Color.FromRgb(255,237,152),metals[1],90),null,crown);
            var spark=new Random(54);
            for(int k=0;k<64;k++){
                int x=spark.Next(18,943),y=spark.Next(8,214);
                if(Math.Abs(x-centerX[1])<35||Enumerable.Range(0,3).Any(i=>Math.Abs(x-centerX[i])<101&&y>centers[i]-radii[i]-15))continue;
                var tone=metals[spark.Next(3)];
                double h=spark.Next(1,5);
                dc.PushTransform(new RotateTransform(spark.Next(-55,55),x,y));
                dc.DrawRectangle(Metal(tone,(byte)spark.Next(50,175)),null,new Rect(x,y,1.9,h+1));
                dc.Pop();
            }
            dc.Pop();
        }
        Place(new Image{Source=new DrawingImage(art),Width=960,Height=248,Stretch=Stretch.Fill,
            IsHitTestVisible=false},0,0);
        for(int i=0;i<3;i++){
            var entrant=podium[i];
            if(entrant==null)continue;
            int x=centerX[i],y=plinthY[i],r=radii[i];
            var avatar=TreeAvatar(entrant,2*r);
            Place(avatar,x-r,centers[i]-r);
            var label=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,
                VerticalAlignment=VerticalAlignment.Center};
            var flag=CountryFlag(entrant.country,i==1?23:19);
            if(flag!=null)label.Children.Add(flag);
            var name=ProfileText(entrant.name,i==1?19:16,Primer.Heading,true);
            name.MaxWidth=224;name.ToolTip=entrant.name;label.Children.Add(name);
            var names=new Grid{Width=260,Height=31};names.Children.Add(label);
            Place(names,x-130,y-33);
            var mark=TourTree.Caption(positions[i].ToString(),i==1?66:i==2?44:34,Primer.Heading);
            mark.Foreground=Metal(metals[i]);mark.FontFamily=ArcadeRankFont();
            var rank=new Grid{Width=130,Height=248-y-1};rank.Children.Add(mark);
            Place(rank,x-65,y+2);
            AutomationProperties.SetName(avatar,positions[i]+". "+entrant.name);
            if(!SystemParameters.ClientAreaAnimation)continue;
            foreach(var element in new FrameworkElement[]{avatar,names,rank}){
                var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
                var lift=new TranslateTransform();
                element.RenderTransform=lift;
                var duration=TimeSpan.FromMilliseconds(i==1?520:390);
                lift.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(i==1?24:12,0,duration){
                    EasingFunction=ease,FillBehavior=FillBehavior.Stop});
                element.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0,1,duration){
                    EasingFunction=ease,FillBehavior=FillBehavior.Stop});
            }
        }
        return new Viewbox{Child=board,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly};
    }
}
}
