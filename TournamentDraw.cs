using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
namespace Next {
internal sealed partial class Shell {
    string seedPerson="",seedEvent="",manageExtraTab="";
    long seedRevision;
    // Entries are seed indices; preserve the draw's byes rather than assigning
    // a virtual player to them. Groups use snake seeding, like bracket.initialize.
    static IEnumerable<int[]> FirstPairs(int count,string format){
        if(count==0){yield return new[]{-1,-1,0};yield break;}
        if(format=="rr"||format=="groups"){
            int groups=format=="rr"?1:Math.Max(1,count/4);
            for(int g=0;g<groups;g++){
                var pool=Enumerable.Range(0,count).Where(i=>(i/groups%2==0?i%groups:groups-1-i%groups)==g).ToList();
                if(pool.Count%2!=0)pool.Add(-1);
                for(int i=0;i<pool.Count/2;i++)yield return new[]{pool[i],pool[pool.Count-1-i],format=="rr"?0:g+1};
            }
        }else if(format=="swiss"){
            for(int i=0;i<count;i+=2)yield return new[]{i,i+1<count?i+1:-1,0};
        }else{
            int[] slots={1,2};
            while(slots.Length<count){
                int opposite=slots.Length*2+1;
                slots=slots.SelectMany(i=>new[]{i,opposite-i}).ToArray();
            }
            for(int i=0;i<slots.Length;i+=2)yield return new[]{slots[i]-1,slots[i+1]-1,0};
        }
    }
    enum DrawView { Bracket, Overview, Window, Sidebar, Manage }
    bool DrawOwner(TourEvent e)=>e?.state=="open"&&(InDemo(e)?DemoStaff:e.role=="owner"&&e.drawVersion>=1);
    bool DrawEditing(TourEvent e)=>page=="Tournaments"&&DrawOwner(e)&&manageExtraTab=="draw"&&!manageTree&&!manageRoster&&
        (InDemo(e)?demoPanel=="staff":tourView=="event"&&tourTab=="staff"&&tourEvent?.id==e.id&&
          tourEvent.role=="owner"&&tourEvent.state=="open"&&tourEvent.revision==e.revision);
    void ChangeDraw(TourEvent e,string[] order,string value){
        bool local=InDemo(e);
        if(!DrawEditing(e))return;
        if(!local&&(tourBusy||!connected||wire==null)){TourNotice(TT("Дождитесь ответа сервера.","Waiting for server."));return;}
        bool reset=value=="";
        if(!reset&&(seedPerson==""||value==seedPerson)){
            seedPerson=value==seedPerson?"":value;
            seedEvent=e.id;seedRevision=e.revision;TourRender(true);return;
        }
        int a=Array.IndexOf(order,seedPerson),b=Array.IndexOf(order,value);
        if(!reset&&(a<0||b<0||seedEvent!=e.id||seedRevision!=e.revision))return;
        seedPerson="";
        if(local){
            if(!reset){var x=order[a];order[a]=order[b];order[b]=x;}
            e.previewSeeds=reset?Array.Empty<string>():order;
            e.manualDraw=!reset;e.revision++;TourRender(true);
        }else{
            TourSend("get",new{id=e.id,draw=reset?"reset":"swap",left=a,right=b,rev=e.revision});
        }
    }
    FrameworkElement SeedBoard(TourEvent e,DrawView view=DrawView.Bracket){
        bool local=InDemo(e),mini=view==DrawView.Overview,narrow=view==DrawView.Sidebar;
        bool edit=view==DrawView.Manage&&DrawEditing(e);
        var pool=e.players.Where(p=>!p.listed&&p.status!="dq").ToArray();
        if(e.seed=="elo")pool=pool.OrderByDescending(x=>x.elo).ToArray();
        var order=e.previewSeeds.Length>0?e.previewSeeds.ToArray():pool.Select(x=>x.id).ToArray();
        if(local&&e.manualDraw){
            order=order.Where(id=>pool.Any(p=>p.id==id)).ToArray();
            order=pool.Select(p=>p.id).Except(order).Concat(order).ToArray();
        }
        if(edit&&(seedEvent!=e.id||seedRevision!=e.revision||!order.Contains(seedPerson)))seedPerson="";
        var mode=e.manualDraw?(edit?TT("Ручная расстановка","Custom draw"):TT("Пары организатора","Organizer’s draw")):e.seed=="elo"?TT("По рейтингу","Elo seeding"):TT("До жеребьёвки","Provisional draw");
        var caption=TL((narrow?"":TT("Первый тур","Round 1")+"   /   ")+mode+"    ·    "+pool.Length+" / "+e.capacity,14,Gold54,true);
        var actions=TH();
        if(edit&&e.manualDraw){
            var undo=TourSmallLink(TT("Автопосев","Auto seed"),()=>ChangeDraw(e,order,""));
            AutomationProperties.SetAutomationId(undo,"DrawReset");actions.Children.Add(undo);
        }
        if(mini)actions.Children.Add(TourSmallLink(TT("Вся сетка  ↗","Expand  ↗"),()=>{if(local)DemoTab("bracket");else TourTab("bracket");}));
        var hint=seedPerson!=""&&edit?TourName(e,seedPerson)+TT("   →   выберите второго игрока","   →   choose another player"):
            edit?TT("Выберите двух игроков для обмена. При неявке состав может измениться.","Select two players to swap. No-shows may change the draw."):
            TT("Предварительные пары до закрытия регистрации.","Provisional pairs until sign-up closes.");
        var title=TS(TG("* Auto",caption,actions),TM(TL(hint,12,edit&&seedPerson!=""?Ice54:Dim54,false,true),0,1,0,6));
        var grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=narrow?1:mini?2:3,VerticalAlignment=VerticalAlignment.Top};
        UIElement Side(int n){
            var p=n<0||n>=order.Length?null:pool.FirstOrDefault(x=>x.id==order[n]);
            if(p==null)return TM(TL(pool.Length<2?TT("Ожидание","Waiting"):TT("Без соперника","Bye"),13,Dim54),9,5,0,5);
            var active=p.id==seedPerson&&edit;
            var row=TG("34 30 * Auto",TL("#"+(n+1),12,active?Gold54:Dim54),TreeAvatar(p,22),
                TL(p.name,14,active?Gold54:White54,true),TM(TL(p.@checked?"✓":"…",14,p.@checked?Green54:Dim54,true),10));
            var state=p.name+"   ·   "+(p.@checked?TT("Подтверждён","Checked in"):TT("Ожидает подтверждения","Not checked in"));
            if(!edit){
                var item=new Border{Child=row,Padding=new Thickness(8,2,8,2),Height=mini?33:39,Background=BrushOf(Ink54),ToolTip=state};
                AutomationProperties.SetAutomationId(item,"DrawPlayer_"+n);
                AutomationProperties.SetName(item,state);
                return item;
            }
            var button=TA("",()=>ChangeDraw(e,order,p.id));
            button.HorizontalAlignment=HorizontalAlignment.Stretch;button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            button.Padding=new Thickness(7,1,7,1);button.Margin=new Thickness(0);button.Height=mini?33:39;
            button.Background=BrushOf(active?"#634C15":Ink54);
            button.BorderBrush=BrushOf(active?Gold54:Line54);
            button.Content=row;button.ToolTip=state;
            AutomationProperties.SetName(button,p.name);
            AutomationProperties.SetAutomationId(button,"DrawSeed_"+n);return button;
        }
        int idx=0;
        foreach(var pair in FirstPairs(order.Length,e.format)){
            string label=pair[2]>0?"G"+pair[2]:"";
            var number=TL(label+"  "+(++idx).ToString("00"),12,Ice54,true);
            var body=TG("Auto 9 *",number,null,TS(Side(pair[0]),TM((FrameworkElement)Side(pair[1]),0,2)));
            grid.Children.Add(TM(TB(body,Surface54,5),0,0,7,6));
        }
        var sc=TScroll(grid);if(view==DrawView.Bracket||view==DrawView.Manage)tourScroll=sc;
        return TD(title,sc);
    }
}
}
