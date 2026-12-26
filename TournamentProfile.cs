using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Media;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
namespace Next {
internal sealed partial class Shell {

    Border tourMini;
    TextBlock tourMiniStatus;
    string miniAccount="",tourRequestAccount="";
    bool tourMiniPending;
    string TourPlace(TourHistory r)=>r.place>0?r.place+TT(" место из "," of ")+r.count:TT("Участник","Entrant");
    Border TourMini(string id){
        miniAccount=id??"";tourMiniStatus=TL(TT("Загрузка…","Loading…"),13,Dim54);
        tourMini=TM(TB(tourMiniStatus,Ink54,6),0,8);
        if(Preview)TourMiniFill();
        else if(miniAccount!=""&&connected) {
            tourMiniPending=true;TourRequestHistory();
        }else tourMiniStatus.Text="—";
        return tourMini;
    }
    void TourRequestHistory(){
        if(!tourMiniPending||tourBusy||!connected||hall?.tourVersion!=1)return;
        tourMiniPending=false;tourRequestAccount=miniAccount;TourSend("history",new{player=miniAccount});
    }
    void TourMiniFill(){
        if(tourMini==null)return;
        var list=TH(TM(TL(Lang.Get("Турниры"),14,White54,true),6,0,13));
        int place=0;
        foreach(var color in new[]{Gold54,"#CFD9E7","#E99D6C"}){
            place++;list.Children.Add(TM(TL("#"+place+"   "+tourRows.Count(x=>x.place==place),14,color,true),4,0,11));
        }
        var pick=tourRows.FirstOrDefault(x=>x.featured);
        var star=pick==null?(FrameworkElement)TL(""):TG("38 *",TourEmblem(pick.emblem,29),TL(pick.name+"   ·   "+TourPlace(pick),13,Gold54,true));
        var all=TA(TT("Все турниры","All events")+"   "+tourRows.Length,()=>{
            if(tourBusy)return;
            tourAccount=miniAccount;ClosePlayerCard();CloseProfile();
            CancelTourReturn();tourView="history";tourMessage="";tourNext=0;ShowPage("Tournaments");
        });
        tourMini.Child=TG("Auto * Auto",list,star,all);
    }
    FrameworkElement TourHistoryPage(){
        var who=hall?.players?.FirstOrDefault(x=>x.accountId==tourAccount)?.name??(tourAccount==TourMe?nickname:tourAccount);
        var top=TH(TA("‹   "+Lang.Get("Турниры"),TourHome),TM(ArcadeTitle(TT("Участие","Entries")+"   /   "+who,21),14));
        var rows=new StackPanel();
        foreach(var r in tourRows.OrderByDescending(x=>x.featured).ThenByDescending(x=>x.start)){
            var more=TH();
            if(tourAccount==TourMe)more.Children.Add(TA(r.featured?TT("Снять с профиля","Unpin"):TT("В профиль","Pin to profile"),()=>{
                tourRequestAccount=tourAccount;TourSend("feature",new{id=r.featured?"":r.id});
            },r.featured));
            more.Children.Add(TA(TT("Итоги","Results"),()=>TourOpen(r.id)));
            rows.Children.Add(TM(TB(TG("72 * 180 Auto",TourEmblem(r.emblem,45),
                TS(TL(r.name,16,r.featured?Gold54:White54,true),TL(TourDate(r.start).ToString("dd.MM.yyyy"),13,Dim54)),
                TL(TourPlace(r),15,r.place>0&&r.place<=3?Gold54:White54,true),more)),0,0,5,7));
        }
        if(tourRows.Length==0)rows.Children.Add(TL(TT("Завершённых турниров пока нет.","No completed tournaments yet."),15,Dim54));
        return TD(TM(top,0,0,0,18),tourScroll=TScroll(rows));
    }

}
}
