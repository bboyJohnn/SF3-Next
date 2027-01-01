using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace Next {
internal sealed partial class Shell {
    const int ArtBytes=49152, ArtPart=3072;
    string artOwner="",artDigest="",artPending="",artPayload="",artRequest="",artWant="",artFailed="";
    int artOffset,artExpected;
    byte[] createArtwork;
    bool artFromCreate;
    long artRetry;
    BitmapSource artTexture,artCandidate;
    string demoArtDigest="";
    BitmapSource demoArtTexture;
    TextBlock artProgress;
    static string ArtDigest(byte[] bytes){
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
    }
    BitmapSource ArtImage(TourEvent e){
        if(e==null||e.artHash=="")return null;
        return InDemo(e)?(e.artHash==demoArtDigest?demoArtTexture:null):e.artHash==artDigest?artTexture:null;
    }
    static BitmapSource ArtDecode(byte[] bytes,bool received){
        if(bytes.Length<24||bytes.Length>(received?ArtBytes:12582912))throw new InvalidDataException();
        bool jpg=bytes[0]==255&&bytes[1]==216&&bytes[2]==255;
        if(!jpg&&(received||!bytes.Take(8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})))throw new InvalidDataException();
        using(var input=new MemoryStream(bytes,false)){
            BitmapDecoder decoder=jpg?(BitmapDecoder)new JpegBitmapDecoder(input,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.None):
                new PngBitmapDecoder(input,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.None);
            var first=decoder.Frames[0];
            int w=first.PixelWidth,h=first.PixelHeight;
            if(w<1||h<1||w>(received?1280:8192)||h>(received?720:8192)||(long)w*h>26000000)throw new InvalidDataException();
            var normalized=new FormatConvertedBitmap(first,PixelFormats.Bgr32,null,0);
            byte[] pixels=new byte[w*h*4];
            normalized.CopyPixels(pixels,w*4,0);
            var img=BitmapSource.Create(w,h,96,96,PixelFormats.Bgr32,null,pixels,w*4);
            img.Freeze();return img;
        }
    }
    static byte[] ArtEncode(BitmapSource src){
        foreach(int w in new[]{1280,960,720,512}){
            int h=w*9/16;
            double scale=Math.Max((double)w/src.PixelWidth,(double)h/src.PixelHeight);
            var visual=new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual,BitmapScalingMode.HighQuality);
            using(var dc=visual.RenderOpen()){
                double width=src.PixelWidth*scale,height=src.PixelHeight*scale;
                dc.DrawImage(src,new Rect((w-width)/2,(h-height)/2,width,height));
            }
            var target=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            target.Render(visual);
            var rgb=new FormatConvertedBitmap(target,PixelFormats.Bgr32,null,0);
            foreach(int quality in new[]{85,71,55,40,28}){
                var enc=new JpegBitmapEncoder{QualityLevel=quality};
                enc.Frames.Add(BitmapFrame.Create(rgb));
                using(var output=new MemoryStream()){
                    enc.Save(output);
                    if(output.Length<=ArtBytes)return output.ToArray();
                }
            }
        }
        throw new InvalidDataException();
    }
    byte[] ArtPick(){
        var picker=new Microsoft.Win32.OpenFileDialog{Title=TT("Фон эфира","Broadcast artwork"),Filter="PNG, JPEG|*.jpg;*.jpeg;*.png",CheckFileExists=true};
        if(picker.ShowDialog(this)!=true)return null;
        try{
            byte[] bytes;
            using(var file=File.OpenRead(picker.FileName)){
                if(file.Length>12582912)throw new InvalidDataException();
                using(var bin=new BinaryReader(file))bytes=bin.ReadBytes((int)file.Length);
            }
            return ArtEncode(ArtDecode(bytes,false));
        }catch(Exception err)when(err is IOException||err is InvalidDataException||err is NotSupportedException||err is UnauthorizedAccessException||
            err is System.Runtime.InteropServices.COMException||err is ArgumentException||err is InvalidOperationException||err is OverflowException){
            TourNotice(TT("Не удалось открыть фон. Выберите PNG или JPEG до 12 МБ и 26 Мп.","Cannot open artwork. Use a JPEG or PNG up to 12 MB and 26 MP."));
            return null;
        }
    }
    void ArtSelect(TourEvent e){
        var payload=ArtPick();
        if(payload==null)return;
        if(!InDemo(e)&&!TourConfirm(TT("Участники и зрители турнира получат уменьшенную копию этого фона. Сохранить?","Players and viewers will receive a resized copy. Save this backdrop?")))return;
        ArtSave(e,payload);
    }
    // A confirmed draft belongs only to the owner's successful create reply.
    // Upload the small JPEG through the existing chunked protocol, never in create.
    void ArtCreated(TourEvent e,byte[] payload){
        if(string.IsNullOrEmpty(e.id)||e.role!="owner"||e.artVersion!=1||e.state!="open"||artPending!=""){
            TourNotice(TT("Турнир создан без фона. Проверьте раздел «Управление → Оформление».",
                          "Event created without artwork. Check Manage → Artwork."));
            return;
        }
        ArtUpload(e,payload,true);
    }
    void ArtSave(TourEvent e,byte[] payload){
        if(InDemo(e)){
            if(!DemoStaff)return;
            demoArtTexture=payload==null?null:ArtDecode(payload,true);
            demoArtDigest=e.artHash=payload==null?"":ArtDigest(payload);
            e.revision++;TourRender(true);return;
        }
        if(tourView!="event"||tourEvent?.id!=e.id||tourEvent.role!="owner"||page!="Tournaments"||artPending!=""||tourEvent.artVersion!=1)return;
        if(!connected||wire==null||tourEvent.state=="done"||tourEvent.state=="cancelled"){TourNotice(TourError("tour_closed"));return;}
        ArtUpload(e,payload,false);
    }
    bool ArtCurrent=>tourView=="event"&&tourEvent?.id==artOwner;
    void ArtUpload(TourEvent e,byte[] payload,bool created){
        artFromCreate=created;
        artOwner=e.id;artWant=payload==null?"":ArtDigest(payload);
        artCandidate=payload==null?null:ArtDecode(payload,true);
        artPayload=payload==null?"":Convert.ToBase64String(payload);
        artOffset=0;artPending=payload==null?"remove":"put";
        if(created)TourNotice(TT("Турнир создан. Загружаем фон…","Event created. Uploading artwork…"));
        else TourRender(true);
        ArtPump();
    }
    void ArtPump(){
        if(artRequest!=""||tourBusy||tourFocus!=""||tourPendingOpen!=""||pending>0||closing||quitting||!connected||wire==null||hall?.tourVersion!=1||
            Preview||current!=null||offer!=null||tourWatchRequest!="")return;
        var e=tourEvent;
        if(artPending!=""&&!artFromCreate&&(!ArtCurrent||page!="Tournaments")){ArtClear();return;}
        if(artFromCreate&&tourView=="demo")return;
        if(artPending!=""&&artPending!="fetch"){
            artRequest=artPending;
            if(artRequest=="remove")TourSend("get",new{id=artOwner,art="remove"});
            else{
                string data=artPayload.Substring(artOffset,Math.Min(ArtPart,artPayload.Length-artOffset));
                artExpected=artOffset+data.Length;
                TourSend("get",new{id=artOwner,art="put",hash=artWant,offset=artOffset,data,last=artExpected==artPayload.Length});
            }
            return;
        }
        if(tourView!="event"||page!="Tournaments"||e?.artVersion!=1||e.artHash?.Length!=64||ArtImage(e)!=null||
            (artFailed==e.artHash&&age.ElapsedMilliseconds<artRetry))return;
        artOwner=e.id;artWant=e.artHash;
        artRequest=artPending="fetch";
        TourSend("get",new{id=e.id,art="fetch",hash=artWant});
    }
    void ArtClear(){
        artPending=artRequest=artPayload=artOwner=artWant="";artCandidate=null;artFromCreate=false;
    }
    bool ArtReply(string op,LobbyState r){
        if(op!="get"||artRequest=="")return false;
        string action=artRequest;
        artRequest="";
        bool show=ArtCurrent&&(artFromCreate||page=="Tournaments");
        if(!show&&!artFromCreate){ArtClear();return true;}
        bool ok=r!=null&&string.IsNullOrEmpty(r.error);
        if(ok&&action=="put"&&r.artNext==artExpected&&artExpected<artPayload.Length){
            artOffset=artExpected;
            string progress=TT("Загрузка фона   ","Uploading artwork   ")+(artOffset*100/artPayload.Length)+"%";
            if(show&&artProgress!=null)artProgress.Text=progress;
            if(show&&artFromCreate)TourNotice(progress);
            return true;
        }
        ok=ok&&r.artHash==artWant;
        if(action=="fetch"){
            ok=ok&&tourEvent.artHash==artWant&&r.artData!=null&&r.artData.Length<=65536;
            if(ok)try{
                var bytes=Convert.FromBase64String(r.artData);
                ok=ArtDigest(bytes)==artWant;
                if(ok)artCandidate=ArtDecode(bytes,true);
            }catch(Exception err)when(err is FormatException||err is InvalidDataException||err is IOException||err is NotSupportedException||
                err is ArgumentException||err is InvalidOperationException||err is System.Runtime.InteropServices.COMException){ok=false;}
        }else ok=ok&&r.artNext==artPayload.Length&&(action!="put"||artExpected==artPayload.Length);
        if(!show){
            ArtClear();tourNext=0;return true;
        }
        if(ok){
            artTexture=artCandidate;artDigest=tourEvent.artHash=artWant;
            artFailed="";
        }else{artFailed=artWant;artRetry=age.ElapsedMilliseconds+30000;}
        bool created=artFromCreate;
        ArtClear();tourNext=0;
        if(tourTab=="staff"&&manageExtraTab=="art")TourRender(true);
        if(created&&!ok)TourNotice(TT("Турнир создан. Загрузите фон ещё раз в разделе «Управление → Оформление».",
                                       "Event created. Retry the upload in Manage → Artwork."));
        else if(action!="fetch")TourNotice(ok?TT("Фон эфира сохранён.","Broadcast artwork saved."):
            TT("Не удалось изменить фон. Повторите попытку.","Artwork was not changed. Try again."));
        return true;
    }
    FrameworkElement ArtEditor(TourEvent e){
        var example=e.matches.FirstOrDefault(x=>x.state=="playing");
        var preview=CastTitle(e,example,false);
        var pick=TA(TT("Выбрать фон","Choose artwork"),()=>ArtSelect(e),true);
        var clear=TA(TT("Стандартный фон","Default backdrop"),()=>ArtSave(e,null));
        AutomationProperties.SetAutomationId(pick,"EventImage");
        AutomationProperties.SetAutomationId(clear,"EventImageReset");
        bool busy=!InDemo(e)&&e.id==artOwner&&artPending!="";
        pick.IsEnabled=!busy;clear.IsEnabled=!busy&&e.artHash!="";
        artProgress=TL(busy?TT("Загрузка…","Loading…"):"",13,Gold54,true);
        var controls=TS(TL(TT("Заставка смены стола","Table transition"),19,White54,true),
            TM(TL(TT("JPEG или PNG до 12 МБ. Кадр 16∶9, края обрезаются по центру.","JPEG or PNG up to 12 MB. Center cropped to 16∶9."),14,Dim54,false,true),0,8),
            TM(TL(InDemo(e)?TT("Пробный фон виден только на этом ПК.","Only this computer sees the demo image."):
                TT("Зрители и участники получат копию до 48 КБ без метаданных. Она доступна до конца турнира.","Viewers and players receive a copy up to 48 KB without metadata until the event ends."),14,Ice54,false,true),0,9,0,14),
            pick,TM(clear,0,8),TM(artProgress,0,8));
        return TG("* 18 268",TB(preview,Ink54,6),null,TScroll(controls));
    }
}
}
