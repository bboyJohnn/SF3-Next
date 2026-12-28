using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Next {
internal sealed partial class Shell {
    bool searchPending;
    bool SearchBusy=>searchPending||hall?.searching==true;
    void InitMatchmaking(){
        var art=arts.FirstOrDefault(x=>x.EndsWith(@"Online-Edition\Key-Art.jpg",StringComparison.OrdinalIgnoreCase));
        Q<Image>("SearchArt").Source=UserArtwork("search.jpg")??(art!=null?LoadImage(art,0):null);
        On("FindGame",()=>ShowPage("Match"));
        On("ToggleSearch",()=>{
            if(searchPending||!connected||hall?.searchingCount==null||hall.searchMaxPing<=0||page!="Match")return;
            if(!hall.searching&&!CanQueue)return;
            Info("");
            searchPending=true;
            requestedSearch=!hall.searching;
            LayoutUpdate();
            Post(hall.searching?"cancel_search":"search");
        });
    }
    bool CanQueue=>!AtSpace&&!spacePending&&offer==null&&myTable==null&&current==null&&
        !placing&&!tablePending&&!IsViewing&&!changingView&&hall?.viewerOnly==false&&!PlayingReplay;
    void RefreshSearch(){
        B("FindGame").IsEnabled=current==null||FromHall;
        See("QueueDot",SearchBusy);
        if(page!="Match")return;
        bool ready=connected&&hall?.searchingCount!=null&&hall.searchMaxPing>0,queued=ready&&hall.searching;
        bool ranked=offer?.matched==true;
        int elo=hall?.meStats?.elo??0;
        bool available=ready&&!hall.viewerOnly&&hall.meStats!=null;
        var peer=available&&ranked?hall.players?.FirstOrDefault(p=>p.id==offer.peer):null;
        var ping=!available?default(PingEstimate):ranked?OfferPing(offer,peer):
            queued&&hall.probe==null?new PingEstimate(hall.lastGeoMs,hall.lastPing):default(PingEstimate);
        T("MySearchElo").Text=available?elo.ToString():"—";
        T("SearchWindow").Text=!available?"—":ranked?(peer?.elo.ToString()??"—"):
            (elo-hall.searchEloGap)+" – "+(elo+hall.searchEloGap);
        T("SearchPing").Text=!available?"—":ranked?ping.Text:Lang.Get("до ")+hall.searchMaxPing+Lang.Get(" мс");
        T("SearchPingLabel").Text=Lang.Get(ranked?"Оценка пинга":"Пинг");
        SetPingInfo(T("SearchPing"),ping,available&&ranked?offer.quality:null);
        T("NowPlaying").Text=ready?hall.playingCount.ToString():"—";
        T("NowSearching").Text=ready?hall.searchingCount.Value.ToString():"—";
        var btn=B("ToggleSearch");
        btn.IsEnabled=ready&&!searchPending&&(queued||CanQueue);
        btn.Content=searchPending?Lang.Get("Обновляем…"):queued?Lang.Get("Отменить поиск"):Lang.Get("Найти матч");
        btn.Background=BrushOf(queued?"#402839":Primer.Blue);
        btn.BorderBrush=BrushOf(queued?"#E7839A":Primer.Blue);
        btn.Foreground=BrushOf(queued?"#FFC2CE":Primer.Canvas);
        string title=Lang.Get("Рейтинговый матч"),help=Lang.Get("Каждые 20 секунд расширяем диапазон Elo и пинга. Бой начнётся, когда оба игрока примут матч.");
        if(ready&&CanQueue&&!queued){
            title+="   ·   FT2";
            help=Lang.Get("До двух побед. После каждого матча можно выйти без штрафа. Elo начисляется за каждый матч.");
        }
        if(!ready){
            title=connected?Lang.Get("Поиск недоступен"):Lang.Get("Подключаемся…");
            help=connected?Lang.Get("Для поиска нужен мастер 0.9.6."):Lang.Get("Ждём данные об игроках от сервера.");
        }else if(queued){
            int seconds=Math.Max(0,hall.searchSeconds);
            title=(hall.probe!=null?Lang.Get("Проверяем пинг"):Lang.Get("Ищем соперника"))+"    ·    "+(seconds/60).ToString("00")+":"+(seconds%60).ToString("00");
            help=hall.probe!=null?Lang.Get("Измеряем связь между игроками перед боем. "):
                ping.Ms>0?Lang.Get("Последняя оценка — ")+"~"+ping.Ms+Lang.Get(" мс. Поиск продолжается. "):
                hall.lastPing==0?Lang.Get("Нет ответа от соперника. Поиск продолжается. "):Lang.Get("Можно перейти в общий чат. ");
            help+=hall.searchExpandIn>0?Lang.Get("Следующее расширение через ")+hall.searchExpandIn+Lang.Get(" с."):Lang.Get("Достигнут максимальный диапазон.");
        }else if(hall.viewerOnly){
            title=Lang.Get("Профиль зрителя");help=Lang.Get("Для участия в матче войдите с игрового профиля.");
        }else if(ranked){
            title=(offer.joined?Lang.Get("Рейтинговый бой"):Lang.Get("Соперник найден"))+"   ·   FT2   "+offer.setLeft+":"+offer.setRight;
            help=Lang.Get("Соперник — ")+offer.name+"    ·    "+Lang.Get("До двух побед");
        }else if(AtSpace){
            title=Lang.Get("Вы в комнате");help=Lang.Get("Для поиска выйдите из комнаты во вкладке «Лобби».");
        }else if(!CanQueue){
            title=offer!=null&&offer.joined?Lang.Get("Матч идёт"):Lang.Get("Вы заняты");help=Lang.Get("Завершите текущую игру, просмотр или вызов в «Лобби».");
        }
        if(queued&&hall.pairLimit&&!ranked)help+=(Lang.Code=="ru"?" Лимит серий с недавним соперником. Ищем другого.":" Recent opponent limit reached. Looking for a different player.");
        T("SearchState").Text=title;T("SearchHelp").Text=help;
        T("SearchNotice").Text=T("Notice").Text;
    }
}
}
