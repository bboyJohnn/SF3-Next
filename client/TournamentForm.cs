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

    static TextBox TourInput(string value,int limit)=>new TextBox{Text=value,MaxLength=limit,FontSize=15,Height=37,Padding=new Thickness(9,4,9,4),VerticalContentAlignment=VerticalAlignment.Center};
    static ComboBox TourCombo(string[] entries,int index=0){
        var b=new ComboBox{Style=(Style)System.Windows.Markup.XamlReader.Parse(PracticePanel.ChoiceTemplate),FontSize=14,Height=37,VerticalContentAlignment=VerticalAlignment.Center};
        foreach(var x in entries)b.Items.Add(x);b.SelectedIndex=index;return b;
    }
    static CheckBox TC(string text,bool value)=>TM(new CheckBox{Content=text,IsChecked=value,FontSize=14,Foreground=BrushOf(White54),VerticalContentAlignment=VerticalAlignment.Center},0,7,0,6);
    static StackPanel TF(string label,UIElement entry)=>TM(TS(TM(TL(label,13,Dim54,true),0,0,0,6),entry),0,0,0,13);
    static Grid TSplit(UIElement a,UIElement b)=>TG("* 12 *",a,null,b);
    static Border TourSection(string name,params UIElement[] fields){
        var contents=TS(TM(TL(name,17,Ice54,true),0,0,0,15));foreach(var field in fields)if(field!=null)contents.Children.Add(field);
        contents.VerticalAlignment=VerticalAlignment.Top;return TB(contents,Surface54,17);
    }
    FrameworkElement TourForm(){
        int mark=0;
        var title=TourInput("",64);var description=TourInput("",360);description.Height=74;description.TextWrapping=TextWrapping.Wrap;description.VerticalContentAlignment=VerticalAlignment.Top;description.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        var when=DateTime.Now.AddHours(1);
        if(tourCalendar&&tourDay.HasValue&&tourDay.Value.Date> DateTime.Today)when=tourDay.Value.Date.AddHours(19);
        var date=TourInput(when.ToString("dd.MM.yyyy"),10);var time=TourInput(when.ToString("HH:mm"),5);
        var count=TourInput("16",3);
        var locked=TourCombo(new[]{TT("Открытый","Open"),TT("Закрытый по коду","Private code")});
        var icons=new UniformGrid{Rows=2,Columns=4};
        Action show=null;show=()=>{
            icons.Children.Clear();
            for(int i=0;i<8;i++){
                int id=i;
                var b=TA("",()=>{mark=id;show();});b.Content=TourEmblem(i,42);b.Height=56;b.Padding=new Thickness(1);
                b.BorderBrush=BrushOf(i==mark?Gold54:Line54);b.Background=BrushOf(i==mark?"#40392E":Ink54);
                b.Margin=new Thickness(2);b.ToolTip=TT("Эмблема ","Emblem ")+(id+1);icons.Children.Add(b);
            }
        };show();
        var formats=new[]{"de","se","rr","swiss","groups"};
        var format=TourCombo(formats.Select(TourKind).ToArray());
        var seed=TourCombo(new[]{TT("Случайный","Random"),TT("По рейтингу","By Elo")});
        var ftChoices=new[]{1,2,3,5,10};
        var ft=TourCombo(ftChoices.Select(x=>"FT"+x).ToArray(),1);
        var ftFinal=TourCombo(ftChoices.Select(x=>"FT"+x).ToArray(),2);
        var tables=TourCombo(Enumerable.Range(1,8).Select(x=>x==1?TT("По очереди","Sequential"):TT("Параллельно  ·  ","Parallel  ·  ")+x+TT(x<5?" пары":" пар"," pairs")).ToArray(),7);
        var reset=TC(TT("Повтор гранд-финала","Grand final reset"),true);
        var serial=TC(TT("Финалы по очереди","Play finals in sequence"),true);
        var lottery=TC(TT("Жеребьёвка сторон P1 / P2","Draw sides P1 / P2"),true);
        var ranks=new[]{"D","C","B","A","S"};
        var min=TourCombo(ranks);var max=TourCombo(ranks,4);
        var region=TourInput("",100);var ping=TourInput("0",4);
        var wifi=TC(TT("Разрешить Wi-Fi","Allow Wi-Fi"),true);
        var mins=new[]{0,5,10,15,30,60};
        var check=TourCombo(mins.Select(x=>x==0?TT("Автоматически","Automatic"):TT("За ","Open ")+x+TT(" минут"," min before")).ToArray(),3);
        var hint=TL("",13,Dim54,false,true);
        Action rules=()=>{
            var f=formats[format.SelectedIndex];reset.IsEnabled=f=="de";ftFinal.IsEnabled=serial.IsEnabled=f!="rr"&&f!="swiss";
            hint.Text=new[]{
                TT("Выбывание после двух проигранных серий. До 128 участников.","Elimination after two lost sets. Up to 128 players."),
                TT("Одна проигранная серия означает вылет. До 128 участников.","Lose a set and exit the bracket. Up to 128 players."),
                TT("Каждый играет с каждым. До 16 участников.","Everyone plays everyone. Up to 16 players."),
                TT("Следующий соперник подбирается по результатам. До 64 участников.","Pairings follow the standings. Up to 64 players."),
                TT("Сначала группы, затем матчи на вылет. До 64 участников.","Groups followed by knockout play. Up to 64 players.")
            }[format.SelectedIndex];
        };
        format.SelectionChanged+=(s,k)=>rules();rules();
        var identity=TourSection(TT("Турнир","Event"),TF(TT("Название","Name"),title),TF(TT("Описание","Description"),description),
            TSplit(TF(TT("Дата  ·  ДД.ММ.ГГГГ","Date  ·  DD.MM.YYYY"),date),TF(TT("Местное время","Local time"),time)),
            TF(TT("Эмблема","Emblem"),icons),TF(TT("Доступ","Visibility"),locked));
        var setup=TourSection(TT("Сетка и серии","Bracket and sets"),TF(TT("Формат","Format"),format),TM(hint,0,0,0,13),
            TSplit(TF(TT("Участников","Players"),count),TF(TT("Посев","Seeding"),seed)),
            TSplit(TF(TT("До побед","Set length"),ft),TF(TT("Финалы","Finals"),ftFinal)),
            TF(TT("Порядок боёв","Concurrent matches"),tables),serial,lottery,reset,
            TM(TL(TT("Если игрок из нижней сетки побеждает, оба играют ещё одну серию с нуля.","If the lower bracket finalist wins, play one more set from zero."),13,Dim54,false,true),0,4));
        var network=TourSection(TT("Участие","Entry"),TF(TT("Подтверждение участия","Check-in"),check),
            TSplit(TF(TT("Ранг от","Minimum rank"),min),TF(TT("До","Maximum"),max)),
            TF(TT("Страны","Countries"),region),TM(TL(TT("Коды через запятую, например RU, KZ. Пустое поле допускает все страны.","Comma-separated codes, e.g. US, CA. Leave blank for all."),13,Dim54,false,true),0,0,0,14),
            TF(TT("Лимит пинга, мс   ·   0 без лимита","Max ping in ms   ·   0 unlimited"),ping),wifi,
            TM(TL(TT("Заполненные турниры принимают заявки в резерв. Турнирные матчи не меняют Elo.","Full events use a waitlist. These matches do not affect Elo."),13,Dim54,false,true),0,10));
        var create=TA(TT("Создать турнир","Create event"),()=>{
            if(string.IsNullOrWhiteSpace(title.Text)){TourNotice(TT("Укажите название.","Enter an event name."));title.Focus();return;}
            if(!DateTime.TryParseExact(date.Text.Trim()+" "+time.Text.Trim(),"dd.MM.yyyy HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var startTime)
                ||TimeZoneInfo.Local.IsInvalidTime(startTime)||startTime<DateTime.Now.AddMinutes(-1)||startTime>DateTime.Now.AddYears(2)){
                TourNotice(TT("Укажите дату и время в ближайшие два года.","Enter a valid local date within two years."));return;}
            int limit=new[]{128,128,16,64,64}[format.SelectedIndex];
            if(!int.TryParse(count.Text,out int n)||n<4||n>limit){TourNotice(TT("Размер турнира от 4 до ","Choose a capacity of 4 to ")+limit);return;}
            if(!int.TryParse(ping.Text,out int rtt)||rtt<0||rtt>2000||min.SelectedIndex>max.SelectedIndex){TourNotice(TT("Проверьте ранг и пинг (0–2000 мс).","Check rank and ping (0–2000 ms)."));return;}
            TourSend("create",new{name=title.Text.Trim(),description=description.Text.Trim(),start=new DateTimeOffset(startTime).ToUnixTimeSeconds(),
                format=formats[format.SelectedIndex],capacity=n,locked=locked.SelectedIndex==1,emblem=mark,ft=ftChoices[ft.SelectedIndex],
                finalFt=ftChoices[ftFinal.SelectedIndex],tables=tables.SelectedIndex+1,serialFinals=serial.IsChecked==true&&serial.IsEnabled,
                sideLottery=lottery.IsChecked==true,seed=seed.SelectedIndex==0?"random":"elo",minRank=ranks[min.SelectedIndex],maxRank=ranks[max.SelectedIndex],
                region=region.Text.Trim().ToUpperInvariant(),maxPing=rtt,wifi=wifi.IsChecked==true,reset=reset.IsChecked==true&&reset.IsEnabled,checkMinutes=mins[check.SelectedIndex]});
        },true);
        return TD(TM(TG("Auto * Auto",TA("‹  "+Lang.Get("Турниры"),TourHome),TM(ArcadeTitle(TT("Новый турнир","New tournament"),22),15),create),0,0,0,14),
            TScroll(TG("* 12 * 12 *",identity,null,setup,null,network)));
    }

}
}
