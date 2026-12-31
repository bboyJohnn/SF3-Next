using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;

namespace Next {
internal sealed class TableMember {
    public string id {get;set;}
    public string name {get;set;}
    public int side {get;set;}
    public bool ready {get;set;}
}
internal sealed class ArcadeTable {
    public int watchers {get;set;}
    public bool live {get;set;}
    public int number {get;set;}
    public string state {get;set;}
    public TableMember[] seats {get;set;}
    public TableMember[] queue {get;set;}
    internal bool Contains(string id)=>seats.Concat(queue).Any(m=>m.id==id);
}
internal sealed partial class Shell {
    string lastTables="";
    readonly Button[] tableButtons=new Button[8];
    ArcadeTable myTable;
    readonly int testSeat;
    bool FourTest=>testSeat>0;
    bool tablePending,tableCaptured;
    int slotStep;
    TextBlock Print(string label,double size,string color,bool bold=false) {
        return new TextBlock{Text=label,FontSize=size,Foreground=BrushOf(color),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
            TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
    }
    Image Head(string name,int size) {
        var image=new Image{Source=Portrait(name),Width=size,Height=size,Margin=new Thickness(0,0,9,0),VerticalAlignment=VerticalAlignment.Center};
        RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
        if(image.Source==null)image.Visibility=Visibility.Collapsed;
        return image;
    }
    FrameworkElement RoundHead(string name,int size) {
        var head=Head(name,size);
        head.Margin=new Thickness(0);
        head.Stretch=Stretch.UniformToFill;
        head.Clip=new RectangleGeometry(new Rect(0,0,size,size),6,6);
        return new Border{Child=head,Width=size+2,Height=size+2,Background=BrushOf(Primer.Border),
            HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,CornerRadius=new CornerRadius(6)};
    }
    FrameworkElement SeatCell(TableMember person,int side,bool active,Button ready=null,Button stand=null) {
        var cell=new DockPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,2,0)};
        var player=person==null?null:hall?.players?.FirstOrDefault(p=>p.id==person.id);
        if(person!=null){
            cell.Children.Add(RoundHead(person.name,25));
            var elo=PlayerElo(player);
            if(elo.HasValue)cell.Children.Add(NameTier(elo.Value,19,6));
            AddFlag(cell,player?.country);
        }
        var name=Print(person==null?(AtSpace?(side==1?Lang.Get("P1  ·  Слева"):Lang.Get("P2  ·  Справа")):Lang.Get("Свободно")):(!active&&person.ready?"✓  ":"")+person.name,14,person==null?Primer.Muted:!active&&person.ready?"#77E8B3":Primer.Text,person!=null);
        name.Margin=new Thickness(1,0,0,0);
        if(person!=null)name.ToolTip=person.name+"  ·  P"+side+(person.ready&&!active?Lang.Get("  ·  Готов"):"");
        if(player!=null)name.ToolTip+="\n"+ConnectionSummary(player,player.id==hall.self);
        if(ready!=null){
            name.MaxWidth=118;
            name.VerticalAlignment=VerticalAlignment.Center;
            cell.Children.Add(name);
            var actions=new StackPanel{Orientation=Orientation.Horizontal};
            actions.Children.Add(ready);actions.Children.Add(stand);
            cell.Children.Add(actions);
            name.Cursor=System.Windows.Input.Cursors.Hand;
            name.MouseLeftButtonUp+=(s,e)=>{if(connected){e.Handled=true;OpenPlayerCard(person.id);}};
            return cell;
        }
        cell.Children.Add(name);
        if(person!=null){
            string peerId=person.id;
            cell.Background=Brushes.Transparent;
            cell.Cursor=System.Windows.Input.Cursors.Hand;
            cell.ToolTip=Lang.Get("Профиль ")+person.name;
            cell.MouseLeftButtonUp+=(s,e)=>{if(connected){e.Handled=true;OpenPlayerCard(peerId);}};
        }
        return cell;
    }
    Button standControl;
    Button TableButton(string name,string action,int number,int width,bool gold=false,int side=0){
        var b=new Button{Content=name,Width=width,Height=29,Style=(Style)B("Hall").FindResource(gold?"Primary":"Secondary"),
            FontSize=13,Padding=new Thickness(2,0,2,0),Margin=new Thickness(4,0,0,0)};
        b.Click+=(s,e)=>{
            if(!connected||changingView||tablePending||placing||current!=null||offer!=null)return;
            tablePending=true;lastTables="";b.IsEnabled=false;
            Post(action,"",action=="sit"?number.ToString()+(side==0?"":":"+side):"");
        };
        return b;
    }
    void DrawTables() {
        var all=hall.tables;
        if(all==null||all.Length<1||all.Length>8){T("TableCount").Text=Lang.Get("Ожидаем данные мастера");return;}
        myTable=all.FirstOrDefault(t=>t.Contains(hall.self));
        int games=all.Count(t=>t.state=="playing");
        T("TableCount").Text=Lang.Get("Активные бои   ")+games+" / "+all.Length;
        string stamp=hall.space?.id+"|"+string.Join(";",all.Select(t=>t.number+t.state+t.watchers+t.live+"|"+string.Join(",",t.seats.Select(m=>m.id+m.name+m.ready+m.side))+
            "/"+string.Join(",",t.queue.Select(m=>m.id+m.name))))+"|"+hall.watch?.table+hall.viewerOnly+IsViewing;
        var other=myTable?.seats.FirstOrDefault(m=>m.id!=hall.self);
        var reading=other==null?null:hall.players.FirstOrDefault(p=>p.id==other.id)?.quality;
        if(reading?.Unstable==true)stamp+="|warning:"+reading.Stamp;
        if(lastTables==stamp)return;
        standControl=null;lastTables=stamp;var tables=Q<StackPanel>("Tables");tables.Children.Clear();Array.Clear(tableButtons,0,8);Array.Clear(watchButtons,0,8);Array.Clear(seatActions,0,16);
        foreach(var t in all.OrderBy(a=>a.number)){

            bool mine=t==myTable,ongoing=t.state=="playing"||t.state=="pending",viewed=hall.watch?.table==t.number;
            var row=new Grid{Height=AtSpace?41:43,Margin=new Thickness(12,0,12,0)};
            bool seatControls=AtSpace&&mine&&!ongoing&&t.seats.Any(p=>p.id==hall.self);
            int actionWidth=AtSpace&&myTable!=null&&myTable.seats.Any(p=>p.id==hall.self)?0:hall.viewerOnly?117:217;
            foreach(int width in new[]{AtSpace?90:103,AtSpace?110:129,0,36,0,actionWidth==0?-1:actionWidth})row.ColumnDefinitions.Add(new ColumnDefinition{Width=width==0?new GridLength(1,GridUnitType.Star):new GridLength(Math.Max(0,width))});
            Action<int,FrameworkElement> add=(i,e)=>{Grid.SetColumn(e,i);row.Children.Add(e);};
            var accent=new[]{Primer.Blue,Primer.Loss,Primer.Heading,"#AB9CFF"}[(t.number-1)%4];
            var tag=new StackPanel{Orientation=Orientation.Horizontal};
            tag.Children.Add(new System.Windows.Shapes.Path{
                Data=(Geometry)Q<Grid>("CanvasRoot").FindResource("Ph_gamepad"),Stretch=Stretch.Uniform,
                Width=19,Height=19,Fill=BrushOf(accent),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(3,0,10,0)});
            tag.Children.Add(Print(Lang.Get("Стол ")+t.number.ToString("00"),14,Primer.Text,true));add(0,tag);
            string state=viewed?Lang.Get("Просмотр"):mine&&t.state=="playing"&&t.seats.Any(m=>m.id==hall.self)?Lang.Get("Ваш стол"):t.state=="playing"?Lang.Get("В матче"):t.state=="pending"?Lang.Get("Вызов"):t.seats.Length==0?Lang.Get("Свободен"):t.seats.Length==2?Lang.Get("Подготовка"):Lang.Get("Ждёт игрока");
            var status=Print(state+(t.watchers>0?"   ·   "+t.watchers+Lang.Get(" зр."):"")+(t.queue.Length>0?"   ·   +"+t.queue.Length:""),13,t.state=="playing"?Primer.Heading:Primer.Muted);
            status.ToolTip=Lang.Get("Зрителей  ")+t.watchers+Lang.Get("    Очередь  ")+t.queue.Length;
            if(mine&&!ongoing&&reading?.Unstable==true&&t.seats.Any(p=>p.id==hall.self)){
                var warning=Print("⚠ Relay",12,"#F3CB62",true);
                warning.ToolTip=reading.Warning;
                System.Windows.Automation.AutomationProperties.SetName(warning,reading.Warning);
                var stateGroup=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                stateGroup.Children.Add(status);stateGroup.Children.Add(warning);
                add(1,stateGroup);
            }else add(1,status);
            FrameworkElement Seat(int side){
                var person=AtSpace?t.seats.FirstOrDefault(x=>x.side==side):t.seats.ElementAtOrDefault(side-1);
                if(AtSpace&&person==null&&!hall.viewerOnly&&myTable==null&&offer==null&&!IsViewing&&current==null){
                    var seat=TableButton(side==1?Lang.Get("Сесть слева  ·  P1"):Lang.Get("Сесть справа  ·  P2"),"sit",t.number,151,false,side);
                    seat.Height=29;seat.Foreground=BrushOf(ProfileAccent);seat.BorderBrush=BrushOf("#547875");
                    seat.Background=BrushOf(Primer.Control);
                    seatActions[t.number-1,side-1]=seat;return seat;
                }
                if(seatControls&&person?.id==hall.self){
                    var ready=TableButton(person.ready?Lang.Get("Не готов"):Lang.Get("Готов"),"confirm",t.number,person.ready?79:68,!person.ready);
                    var stand=TableButton(Lang.Get("Встать"),"stand",t.number,70);
                    standControl=stand;
                    stand.BorderBrush=BrushOf("#996077");stand.Foreground=BrushOf("#FFD6DD");
                    tableButtons[t.number-1]=ready;
                    return SeatCell(person,side,ongoing,ready,stand);
                }
                return SeatCell(person,side,ongoing);
            }
            add(2,Seat(1));
            add(3,Print("VS",13,Primer.Muted,true));
            add(4,Seat(2));
            var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
            TableMember seated=t.seats.FirstOrDefault(m=>m.id==hall.self);
            int position=Array.FindIndex(t.queue,m=>m.id==hall.self);
            Button primary=null;
            bool canView=offer==null&&seated==null&&(myTable==null||myTable.queue.Any(m=>m.id==hall.self));
            if(mine&&position>=0){
                buttons.Children.Add(Print("№ "+(position+1),14,"#7AD6FF",true));
                primary=TableButton(Lang.Get("Из очереди"),"stand",t.number,105);
            }else if(!AtSpace&&mine&&!ongoing&&seated!=null){
                buttons.Children.Add(TableButton(Lang.Get("Встать"),"stand",t.number,84));
                primary=TableButton(seated.ready?Lang.Get("Не готов"):Lang.Get("Готов"),"confirm",t.number,108,!seated.ready);
            }else if((!AtSpace||t.seats.Length==2)&&!hall.viewerOnly&&myTable==null&&offer==null&&(!IsViewing||t.seats.Length==2)){
                primary=TableButton(t.seats.Length<2?Lang.Get("Сесть"):Lang.Get("В очередь"),"sit",t.number,103,t.seats.Length<2);
            }
            if(primary!=null){
                buttons.Children.Add(primary);tableButtons[t.number-1]=primary;
            }
            if(canView&&t.live&&!viewed){
                var button=WatchButton(t.number,false);
                buttons.Children.Add(button);
                watchButtons[t.number-1]=button;
            }
            add(5,buttons);
            tables.Children.Add(new Border{Child=row,
                Background=BrushOf(viewed?"#2D3050":mine?Primer.Raised:"Transparent"),
                BorderThickness=new Thickness(0,0,0,1),BorderBrush=BrushOf(Primer.Border)});
        }
        See("EmptyTables",tables.Children.Cast<UIElement>().All(e=>e.Visibility==Visibility.Collapsed));
    }
    readonly bool RoomTablesTest;
    bool JoinTestTables(){
        if(AtSpace)return hall.space.capacity==8&&hall.space.members.Length==8;
        if(spacePending||SpaceFormVisible||hall.spaces==null||!hall.testBoard||hall.players.Length!=8)return false;
        if(!Enumerable.Range(1,8).All(n=>hall.players.Any(p=>p.name==TestPlayer(n))))return false;
        if(testSeat==1){
            Press("NewRoom");Press("PublicSpace");
            Q<TextBox>("SpaceName").Text=OpenTestRoom;
            for(int i=0;i<8&&spaceCapacity<8;i++)Press("MoreTables");
            Press("DialogApply");
        }else{
            string owner=hall.players.Single(p=>p.name==TestPlayer(1)).id;
            var found=hall.spaces.SingleOrDefault(x=>x.owner==owner&&x.capacity==8&&x.name==OpenTestRoom);
            if(found!=null)ClickSpace(found.id);
        }
        return false;
    }
    // Eight clients seat themselves through the visible WPF controls. Each round trip goes to the live master.
    void TestTables() {
        if(File.Exists(Path.Combine(runDir,"end"))||age.Elapsed.TotalSeconds>(WatchTest?300:165)){
            if(current!=null){if(!current.Stopping)Press("Stop");}
            else{Environment.ExitCode=1;Close();}
            return;
        }
        if(!connected||hall?.tables==null||pending!=0)return;
        if(RoomTablesTest&&!JoinTestTables())return;
        int idx=RoomTablesTest?(testSeat-1)/2*2+1:(testSeat-1)/2;
        var t=hall.tables.Single(row=>row.number==idx+1);
        if(slotStep==0){
            if(hall.players.Length!=(WatchTest?9:8)||!Enumerable.Range(1,8).All(n=>hall.players.Any(p=>p.name==TestPlayer(n))))return;
            if(testSeat%2==0&&(t.seats.Length!=1||t.seats[0].name!=TestPlayer(testSeat-1)))return;
            if(RoomTablesTest){
                if(ClickSeat(idx+1,testSeat%2==1?1:2))slotStep=1;
                return;
            }
            if(tableButtons[idx]==null)return;
            tableButtons[idx].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));slotStep=1;return;
        }
        if(slotStep==1&&t.seats.Any(p=>p.id==hall.self)){
            Note("SEATED "+t.number);slotStep=2;
        }
        if(slotStep==2&&t.seats.Length==2&&tableButtons[idx]!=null){
            Note("READY "+t.number);slotStep=3;
            tableButtons[idx].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        if(slotStep==3&&current!=null&&current.Running&&current.Details.Contains(Lang.Get("мс"))&&offer?.table==t.number){
            if(RoomTablesTest&&(current.Side!=(testSeat%2==1?1:2)||!AtSpace))return;
            Note("GAME "+current.Details);passed=true;slotStep=4;
        }
        if(testSeat==1&&!WatchTest&&!tableCaptured&&hall.tables.Count(x=>x.state=="playing")==4&&current?.Running==true&&current.Details.Contains(Lang.Get("мс"))){
            Directory.CreateDirectory(PreviewDir);Capture(RoomTablesTest?"four-tables-095":"four-tables");tableCaptured=true;
        }
    }
}
}
