using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Next {
internal sealed partial class Shell {
    sealed class Download {
        internal readonly MemoryStream Bytes=new MemoryStream();
        internal BattleEntry Entry;
        internal RemoteReplay First;
        internal bool Test;
        internal Button Watch;
        internal int Revision,Parts;
        internal long Started;
    }
    Download download;
    bool ClickNewestReplay(){
        var button=card?.Watch;
        if(button==null||!button.IsEnabled)return false;
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        return download!=null;
    }
    bool CanWatch()=>connected&&!changingView&&!IsViewing&&!placing&&!tablePending&&
        current==null&&myTable==null&&offer==null&&wire!=null&&!SearchBusy&&!AtSpace&&!spacePending;
    static string ReplayFailure(string reason){
        switch(reason){
            case "replay_missing":return Lang.Get("У игрока нет этой записи.");
            case "replay_offline":case "player_offline":case "player_not_found":
                return Lang.Get("Игрок вышел из сети. Скачивание остановлено.");
            case "replay_busy":case "player_busy":case "rate_limited":return Lang.Get("Игрок занят. Попробуйте позже.");
            case "invalid_recording":return Lang.Get("Реплей не прошёл проверку.");
            default:return Lang.Get("Реплей недоступен. Повторите попытку.");
        }
    }
    // The presence update and the Iroh failure may arrive in either order.
    // Close first to invalidate queued chunks and keep the reason on Replays.
    void ReplayOwnerLeft(){
        ClosePlayerCard();
        string message=ReplayFailure("replay_offline");
        if(page=="Replays"&&!replayRunning)ShowReplayStatus(message,false);
        else Info(message);
    }
    void BeginDownload(BattleEntry entry,Button watch){
        if(card?.IsHistory!=true||page!="Replays"||download!=null||closing||quitting||
           !HistoryAvailable||cardAlias==hall.self)return;
        if(!CanWatch()){
            card.Page.Text=Lang.Get("Завершите поиск, выйдите из комнаты или остановите просмотр.");return;
        }
        if(!RemoteReplay.ValidId(cardAlias)||hall?.players?.Any(p=>p.id==cardAlias)!=true){
            ReplayOwnerLeft();return;
        }
        if(entry.technical||!RemoteReplay.ValidId(entry.replay)){
            card.Page.Text=Lang.Get("Нет общедоступной записи");return;
        }
        download=new Download{Entry=entry,Test=hall.testBoard,Revision=cardRevision,Watch=watch,
                              Started=age.ElapsedMilliseconds};
        card.Rows.IsEnabled=false;
        watch.Content="…";
        card.Page.Text=Lang.Get("Подключаемся к игроку через Iroh…");
        Post("replay",cardAlias,entry.replay);
    }

    // Only the active card receives chunks. replay_next asks the local bridge for
    // progress. The server sees a regular lobby poll and never receives the file.
    async void ReplayPart(string id,RemoteReplay r,string error){
        var d=download;
        if(d==null||card==null||d.Entry.replay!=id||d.Revision!=cardRevision)return;
        try{
            if(string.IsNullOrEmpty(error))error=r?.error;
            if(!CanWatch()||hall.testBoard!=d.Test||!string.IsNullOrEmpty(error)||r==null||
                r.id!=id||age.ElapsedMilliseconds-d.Started>60000)throw new IOException();
            if(r.pending){
                if(d.Bytes.Length!=0||age.ElapsedMilliseconds-d.Started>25000)throw new TimeoutException();
                await Task.Delay(300);
                if(closing||quitting||download!=d||card==null||d.Revision!=cardRevision)return;
                if(!CanWatch())throw new IOException();
                Post("replay_next","0",id);
                return;
            }
            if(r.played!=d.Entry.played||r.round!=d.Entry.round||r.round<1||++d.Parts>128)
                throw new InvalidDataException();
            if(d.First==null)d.First=r;
            r.Append(d.Bytes,d.First);
            if(d.Bytes.Length<r.total){
                string progress=100*d.Bytes.Length/r.total+"%";
                d.Watch.Content=progress;
                card.Page.Text=Lang.Get("Загружаем реплей…")+"  "+progress;
                Post("replay_next",d.Bytes.Length.ToString(CultureInfo.InvariantCulture),id);
                return;
            }
            var info=ReplayStore.Receive(d.Bytes.ToArray(),d.Test,r);
            if(Testing)Note("DOWNLOADED IROH round="+r.round+" bytes="+r.total+" end="+r.end+" SHA256_OK");
            ClosePlayerCard();
            ShowPage("Replays");SelectReplay(info.FilePath);PlayReplay(info);
            if(SocialTest&&PlayingReplay)File.WriteAllText(Path.Combine(runDir,"watching"),"");
        }catch(Exception e){
            download=null;
            string message=ReplayFailure(e is InvalidDataException?"invalid_recording":error);
            if(error=="replay_offline"||error=="player_offline"||error=="player_not_found"){
                ReplayOwnerLeft();
            }else if(card!=null){
                card.Rows.IsEnabled=true;d.Watch.Content=Lang.Get("Смотреть");card.Page.Text=message;
            }else Info(message);
            if(Testing){
                Note("ERROR replay download "+e.GetType().Name+" "+error);
                if(SocialTest){Environment.ExitCode=1;Close();}
            }
        }
    }
}
}
