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
    static T TourField<T>(T field,string id,string label) where T:FrameworkElement {
        System.Windows.Automation.AutomationProperties.SetAutomationId(field,id);
        System.Windows.Automation.AutomationProperties.SetName(field,label);
        return field;
    }

    // Expand inside the form, so the existing keyboard and gamepad navigation
    // sees these controls, and a narrow window can scroll to the whole picker.
    FrameworkElement TourDateMenu(TextBox edit,Action close){
        var culture=CultureInfo.GetCultureInfo(TT("ru-RU","en-US"));
        var first=DateTime.Today;
        var last=first.AddYears(2);
        if(!DateTime.TryParseExact(edit.Text.Trim(),"dd.MM.yyyy",CultureInfo.InvariantCulture,DateTimeStyles.None,out var selected)
            ||selected<first||selected>last)selected=first;
        var month=selected.AddDays(1-selected.Day);
        var title=TL("",15,White54,true);
        title.HorizontalAlignment=HorizontalAlignment.Center;
        var days=new UniformGrid{Columns=7};
        void Pick(DateTime d){
            edit.Text=d.ToString("dd.MM.yyyy",CultureInfo.InvariantCulture);
            close();
        }
        var previous=TourField(TM(TA("‹",null,false,32)),"TourPrevMonth",TT("Предыдущий месяц","Previous month"));
        var next=TourField(TM(TA("›",null,false,32)),"TourNextMonth",TT("Следующий месяц","Next month"));
        void ShowMonth(){
            title.Text=month.ToString("MMMM yyyy",culture);
            previous.IsEnabled=month>first;
            next.IsEnabled=month.AddMonths(1)<=last;
            days.Children.Clear();
            for(int i=0;i<7;i++){
                var label=TL(culture.DateTimeFormat.AbbreviatedDayNames[(i+1)%7],12,Dim54,true);
                label.HorizontalAlignment=HorizontalAlignment.Center;
                days.Children.Add(label);
            }
            int offset=((int)month.DayOfWeek+6)%7;
            int cells=((offset+DateTime.DaysInMonth(month.Year,month.Month)+6)/7)*7;
            for(int i=0;i<cells;i++){
                var day=month.AddDays(i-offset);
                string text=day.ToString("dd.MM.yyyy",CultureInfo.InvariantCulture);
                var b=TourField(TA(day.Day.ToString(),()=>Pick(day),day==selected),"TourDay"+text,text);
                b.ToolTip=text;b.Height=29;b.FontSize=13;b.Padding=new Thickness(0);b.MinWidth=0;b.Margin=new Thickness(1);
                if(day!=selected){
                    b.Background=Brushes.Transparent;b.BorderBrush=day==first?BrushOf(Gold54):Brushes.Transparent;
                    if(day.Month!=month.Month)b.Foreground=BrushOf(Dim54);
                }
                b.IsEnabled=day>=first&&day<=last;
                days.Children.Add(b);
            }
        }
        previous.Click+=(s,k)=>{month=month.AddMonths(-1);ShowMonth();};
        next.Click+=(s,k)=>{month=month.AddMonths(1);ShowMonth();};
        ShowMonth();
        return TS(TM(TG("Auto * Auto",previous,title,next),0,0,0,6),days,
            TM(TSplit(TM(TA(TT("Сегодня","Today"),()=>Pick(first))),TM(TA(TT("Завтра","Tomorrow"),()=>Pick(first.AddDays(1))))),0,5));
    }

    FrameworkElement TourTimeMenu(TextBox edit,Action close){
        if(!DateTime.TryParseExact(edit.Text.Trim(),"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var selection))
            selection=DateTime.Now.AddHours(1);
        ComboBox Pick(int count,int current,string id,string caption){
            var box=TourField(TourCombo(Enumerable.Range(0,count).Select(i=>i.ToString("00",CultureInfo.InvariantCulture)).ToArray(),current),id,caption);
            box.MaxDropDownHeight=235;
            return box;
        }
        string hoursLabel=TT("Часы","Hours"),minutesLabel=TT("Минуты","Minutes");
        var hours=Pick(24,selection.Hour,"TourHours",hoursLabel);
        var minutes=Pick(60,selection.Minute,"TourMinutes",minutesLabel);
        void Apply(){edit.Text=hours.SelectedItem+":"+minutes.SelectedItem;}
        hours.SelectionChanged+=(s,k)=>Apply();
        minutes.SelectionChanged+=(s,k)=>Apply();
        var quick=new UniformGrid{Columns=4};
        for(int i=0;i<60;i+=15){
            int n=i;
            var b=TA(":"+n.ToString("00"),()=>{minutes.SelectedIndex=n;Apply();});
            b.Padding=new Thickness(0);b.Margin=new Thickness(2);b.Height=29;
            quick.Children.Add(b);
        }
        return TS(TSplit(TF(hoursLabel,hours),TF(minutesLabel,minutes)),quick,
            TM(TA(TT("Готово","Done"),()=>{Apply();close();},true),0,7));
    }

    static string[] TourCountryCodes(string value)=>value.ToUpperInvariant()
        .Split(new[]{',',';',' ','\t','\n','\r'},StringSplitOptions.RemoveEmptyEntries).Distinct().ToArray();

    FrameworkElement TourCountryMenu(TextBox edit,Action close){
        var search=TourField(TourInput("",80),"TourCountrySearch",TT("Найти страну","Find country"));
        var rows=TS();
        var list=TScroll(rows);list.MaxHeight=204;
        var empty=TL(TT("Ничего не найдено","No countries found"),13,Dim54);
        var boxes=new Dictionary<string,CheckBox>();
        foreach(var pair in Countries.Names.OrderBy(p=>p.Value,StringComparer.CurrentCultureIgnoreCase)){
            var code=pair.Key;
            var box=TourField(TC("",false),"TourCountry"+code,pair.Value);
            box.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            box.Margin=new Thickness(1,4,0,4);box.ToolTip=pair.Value;
            box.Content=TG("Auto * 28",TM(CountryFlag(code),4,0,7),TL(pair.Value,14),TL(code,12,Dim54,true));
            box.Click+=(s,k)=>{
                var selected=TourCountryCodes(edit.Text).ToList();
                if(box.IsChecked==true)selected.Add(code);else selected.Remove(code);
                edit.Text=string.Join(", ",selected);
                Sync();
            };
            boxes.Add(code,box);rows.Children.Add(box);
        }
        rows.Children.Add(empty);
        void Sync(){
            var codes=new HashSet<string>(TourCountryCodes(edit.Text));
            foreach(var pair in boxes)pair.Value.IsChecked=codes.Contains(pair.Key);
        }
        void UpdateList(){
            string term=search.Text.Trim();
            bool any=false;
            foreach(var pair in boxes){
                bool show=pair.Key.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0||
                    Countries.Names[pair.Key].IndexOf(term,StringComparison.CurrentCultureIgnoreCase)>=0;
                pair.Value.Visibility=show?Visibility.Visible:Visibility.Collapsed;
                any|=show;
            }
            empty.Visibility=any?Visibility.Collapsed:Visibility.Visible;
            list.ScrollToTop();
        }
        search.TextChanged+=(s,k)=>UpdateList();
        UpdateList();Sync();
        var clear=TA(TT("Все страны","All countries"),()=>{edit.Clear();search.Clear();Sync();});
        clear.Padding=new Thickness(4);clear.Margin=new Thickness(0);
        return TS(TM(TL(TT("Поиск по названию или коду","Search by name or code"),13,Dim54),0,0,0,5),
                  search,TM(list,0,5,0,7),TSplit(clear,TM(TA(TT("Готово","Done"),close,true))));
    }

    static FrameworkElement TourCountrySummary(TextBox edit){
        var flags=TH();
        var text=TL("",13,Dim54);
        void Update(){
            flags.Children.Clear();
            var codes=TourCountryCodes(edit.Text);
            var unknown=codes.FirstOrDefault(c=>!Countries.Valid(c));
            text.Foreground=BrushOf(unknown==null?Dim54:Red54);
            text.Text=unknown!=null?TT("Неизвестный код  ·  ","Unknown code  ·  ")+unknown:
                codes.Length==0?TT("Все страны","All countries"):
                codes.Length==1?Countries.Names[codes[0]]:TT("Выбрано  ·  ","Selected  ·  ")+codes.Length;
            foreach(string code in codes.Where(Countries.Valid).Take(5))AddFlag(flags,code);
        }
        edit.TextChanged+=(s,k)=>Update();Update();
        return TM(TG("Auto *",flags,text),0,0,0,6);
    }

    FrameworkElement TourForm(Func<byte[]> chooseArtwork){
        int mark=0;
        var title=TourField(TourInput("",64),"TourTitle",TT("Название","Name"));var description=TourInput("",360);description.Height=60;description.TextWrapping=TextWrapping.Wrap;description.VerticalContentAlignment=VerticalAlignment.Top;description.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        var when=DateTime.Now.AddHours(1);
        if(tourCalendar&&tourDay.HasValue&&tourDay.Value.Date> DateTime.Today)when=tourDay.Value.Date.AddHours(19);
        var date=TourField(TourInput(when.ToString("dd.MM.yyyy",CultureInfo.InvariantCulture),10),"TourDate",TT("Дата","Date"));
        var time=TourField(TourInput(when.ToString("HH:mm",CultureInfo.InvariantCulture),5),"TourTime",TT("Местное время","Local time"));
        var region=TourField(TourInput("",Countries.Names.Count*4),"TourCountries",TT("Коды стран","Country codes"));
        var calendar=new StackPanel();
        var countries=new StackPanel();
        Button openButton=null;
        void HideMenu(){
            calendar.Children.Clear();countries.Children.Clear();
            if(openButton!=null)openButton.ClearValue(Button.BorderBrushProperty);
            openButton=null;
        }
        FrameworkElement PickField(TextBox edit,string id,string label,string glyph,StackPanel host,Func<TextBox,Action,FrameworkElement> menu){
            var button=TourField(TM(TA(glyph,null,false,34)),id,label);
            button.Padding=new Thickness(0);button.FontFamily=new FontFamily("Segoe MDL2 Assets");
            button.FontSize=16;button.Height=37;button.ToolTip=label;
            edit.Padding=new Thickness(6,3,5,3);edit.FontSize=14;
            edit.GotKeyboardFocus+=(s,k)=>HideMenu();
            button.Click+=(s,k)=>{
                bool hide=openButton==button;
                HideMenu();
                if(hide)return;
                openButton=button;button.BorderBrush=BrushOf(Ice54);
                var panel=menu(edit,()=>{HideMenu();button.Focus();});
                host.Children.Add(TM(TB(panel,Ink54,9),0,0,0,12));
                host.UpdateLayout();host.BringIntoView();
            };
            return TG("* 4 Auto",edit,null,button);
        }
        var dateField=PickField(date,"TourDatePicker",TT("Выбрать дату","Choose date"),"\uE787",calendar,TourDateMenu);
        var timeField=PickField(time,"TourTimePicker",TT("Выбрать время","Choose time"),"\uE823",calendar,TourTimeMenu);
        var regionField=PickField(region,"TourCountriesPicker",TT("Выбрать страны","Select countries"),"\uE774",countries,TourCountryMenu);
        var count=TourInput("16",3);
        var locked=TourCombo(new[]{TT("Открытый","Open"),TT("Закрытый по коду","Private code")});
        byte[] artwork=null;
        ImageSource draftImage=null;
        var preview=TB(null,Ink54,1,3);
        var icons=new UniformGrid{Rows=1,Columns=8};
        void ShowEmblems(){
            icons.Children.Clear();
            for(int i=0;i<8;i++){
                int id=i;
                var icon=TourEmblem(i,30);icon.Width=double.NaN;
                var b=TA("",()=>{mark=id;ShowEmblems();PreviewArt();});
                b.Content=icon;b.Height=40;b.MinWidth=0;b.Padding=new Thickness(1);
                b.BorderBrush=BrushOf(i==mark?Gold54:Line54);b.Background=BrushOf(i==mark?"#40392E":Ink54);
                b.Margin=new Thickness(2);b.ToolTip=TT("Эмблема ","Emblem ")+(id+1);icons.Children.Add(b);
            }
        }
        var formats=new[]{"de","se","rr","swiss","groups"};
        var format=TourCombo(formats.Select(TourKind).ToArray());
        var seed=TourCombo(new[]{TT("Случайный","Random"),TT("По рейтингу","By Elo")});
        var ftChoices=new[]{1,2,3,5,10};
        var ft=TourCombo(ftChoices.Select(x=>"FT"+x).ToArray(),1);
        var ftFinal=TourCombo(ftChoices.Select(x=>"FT"+x).ToArray(),2);
        void PreviewArt(){
            var sample=new TourEvent{name=string.IsNullOrWhiteSpace(title.Text)?TT("Название турнира","Event name"):title.Text.Trim(),
                emblem=mark,ft=ftChoices[ft.SelectedIndex]};
            preview.Child=CastTitle(sample,null,false,draftImage);
        }
        ShowEmblems();
        title.TextChanged+=(s,k)=>PreviewArt();
        ft.SelectionChanged+=(s,k)=>PreviewArt();
        var restore=TourField(TA(TT("Сбросить","Reset"),null),"TourArtReset",TT("Стандартный фон","Default backdrop"));
        var select=TourField(TA(TT("Выбрать…","Choose…"),null),"TourArtPick",TT("Выбрать фон эфира","Choose broadcast artwork"));
        select.Padding=restore.Padding=new Thickness(8,2,8,2);
        TM(restore);
        var info=TL("",12,Dim54,false,true);
        void SetArtwork(byte[] bytes){
            artwork=bytes;
            draftImage=bytes==null?null:ArtDecode(bytes,true);
            restore.IsEnabled=bytes!=null;
            info.Text=bytes==null?TT("Для смены стола  ·  JPEG или PNG до 12 МБ  ·  16∶9","Table transitions  ·  JPEG or PNG up to 12 MB  ·  16∶9"):
                TT("Заставка для участников и зрителей  ·  ","For players and viewers  ·  ")+((bytes.Length+1023)/1024)+TT(" КБ"," KB");
            PreviewArt();
        }
        select.Click+=(s,k)=>{
            HideMenu();
            var bytes=chooseArtwork();
            if(bytes!=null){TourNotice("");SetArtwork(bytes);}
        };
        restore.Click+=(s,k)=>SetArtwork(null);
        SetArtwork(null);
        var backdrop=TS(TG("* Auto Auto",TL(TT("Фон эфира","Backdrop"),14,Ice54,true),select,restore),
            TM(info,0,4,0,6),preview);
        var tables=TourCombo(Enumerable.Range(1,8).Select(x=>x==1?TT("По очереди","Sequential"):TT("Параллельно  ·  ","Parallel  ·  ")+x+TT(x<5?" пары":" пар"," pairs")).ToArray(),7);
        var reset=TC(TT("Повтор гранд-финала","Grand final reset"),true);
        var serial=TC(TT("Финалы по очереди","Play finals in sequence"),true);
        var lottery=TC(TT("Жеребьёвка сторон P1 / P2","Draw sides P1 / P2"),true);
        var ranks=new[]{"D","C","B","A","S"};
        var min=TourCombo(ranks);var max=TourCombo(ranks,4);
        var ping=TourInput("0",4);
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
        var identity=TourSection(TT("Турнир","Event"),
            TM(TF(TT("Название","Name"),title),0,0,0,7),
            TM(TF(TT("Описание","Description"),description),0,0,0,7),
            TM(TF(TT("Доступ","Visibility"),locked),0,0,0,7),
            TM(TF(TT("Эмблема","Emblem"),icons),0,0,0,8),backdrop);
        identity.Padding=new Thickness(17,17,17,11);
        var setup=TourSection(TT("Сетка и серии","Bracket and sets"),TF(TT("Формат","Format"),format),TM(hint,0,0,0,13),
            TSplit(TF(TT("Участников","Players"),count),TF(TT("Посев","Seeding"),seed)),
            TSplit(TF(TT("До побед","Set length"),ft),TF(TT("Финалы","Finals"),ftFinal)),
            TF(TT("Порядок боёв","Concurrent matches"),tables),serial,lottery,reset,
            TM(TL(TT("Если игрок из нижней сетки побеждает, оба играют ещё одну серию с нуля.","If the lower bracket finalist wins, play one more set from zero."),13,Dim54,false,true),0,4));
        var network=TourSection(TT("Время и участие","Schedule and entry"),
            TG("1.18* 10 *",TF(TT("Дата · ДД.ММ.ГГГГ","Date · DD.MM.YYYY"),dateField),null,TF(TT("Местное время","Local time"),timeField)),calendar,
            TF(TT("Подтверждение участия","Check-in"),check),
            TSplit(TF(TT("Ранг от","Minimum rank"),min),TF(TT("До","Maximum"),max)),
            TM(TF(TT("Страны","Countries"),regionField),0,0,0,6),TourCountrySummary(region),countries,
            TM(TL(TT("Выберите из списка или введите коды через запятую, например RU, KZ. Пустое поле допускает все страны.",
                     "Choose from the list or enter codes, e.g. US, CA. Leave blank for all countries."),13,Dim54,false,true),0,0,0,14),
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
            string[] codes=TourCountryCodes(region.Text);
            if((codes.Length==0&&!string.IsNullOrWhiteSpace(region.Text))||codes.Any(c=>!Countries.Valid(c))){
                TourNotice(TT("Проверьте коды стран или выберите страны из списка.","Check the country codes or choose countries from the list."));
                region.Focus();return;
            }
            if(tourBusy){TourNotice(TT("Дождитесь ответа сервера.","Waiting for server."));return;}
            if(artwork!=null&&!TourConfirm(TT("Создать турнир и поделиться уменьшенной копией фона с участниками и зрителями?",
                                               "Create this event and share a resized copy of the artwork with players and viewers?")))return;
            if(!title.IsVisible||tourView!="form"||page!="Tournaments")return;
            TourSend("create",new{name=title.Text.Trim(),description=description.Text.Trim(),start=new DateTimeOffset(startTime).ToUnixTimeSeconds(),
                format=formats[format.SelectedIndex],capacity=n,locked=locked.SelectedIndex==1,emblem=mark,ft=ftChoices[ft.SelectedIndex],
                finalFt=ftChoices[ftFinal.SelectedIndex],tables=tables.SelectedIndex+1,serialFinals=serial.IsChecked==true&&serial.IsEnabled,
                sideLottery=lottery.IsChecked==true,seed=seed.SelectedIndex==0?"random":"elo",minRank=ranks[min.SelectedIndex],maxRank=ranks[max.SelectedIndex],
                region=string.Join(",",codes),maxPing=rtt,wifi=wifi.IsChecked==true,reset=reset.IsChecked==true&&reset.IsEnabled,checkMinutes=mins[check.SelectedIndex]},artwork:artwork);
        },true);
        TourField(create,"TourCreate",TT("Создать турнир","Create event"));
        return TD(TM(TG("Auto * Auto",TA("‹  "+Lang.Get("Турниры"),TourHome),TM(ArcadeTitle(TT("Новый турнир","New tournament"),22),15),create),0,0,0,14),
            TScroll(TG("* 12 * 12 *",identity,null,setup,null,network)));
    }

}
}
