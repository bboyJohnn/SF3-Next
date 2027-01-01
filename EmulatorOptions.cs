using System;
using System.IO;
using System.Text;
using System.Globalization;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows.Input;

namespace Next {
internal sealed class EmulatorOption {
    internal readonly string Group,Id,Label,Hint;
    internal readonly string[] Choices;
    internal readonly int[] Values;
    internal readonly int Default;
    internal readonly bool Offline;
    internal EmulatorOption(string group,string id,string label,string hint,int index=0,string names=null,int[] codes=null,bool offline=false) {
        Group=group;Id=id;Label=label;Hint=hint;Default=index;
        Choices=Lang.Choices(names??Lang.Get("Выкл.|Вкл."));Values=codes??Enumerable.Range(0,Choices.Length).ToArray();Offline=offline;
        if(Choices.Length!=Values.Length||index<0||index>=Choices.Length)throw new InvalidOperationException(id);
    }
}

// Win32 FBNeo cona.cpp, cong.cpp, gami.cpp, gamc.cpp and vid_softfx.cpp,
// revision 3eccf48232e96309d0cb69d868f6b5369d0e04d5.
// Only the allow-listed keys below can pass from UI settings to an emulator file.
internal sealed class EmulatorOptions {
    static readonly string Video=Lang.Get("Видео"), Sound=Lang.Get("Звук"), Core=Lang.Get("Эмуляция"), Ui=Lang.Get("Интерфейс");
    internal static readonly EmulatorOption[] Fields={
        new EmulatorOption(Video,"nVidSelect",Lang.Get("Видеодрайвер"),Lang.Get("Для встроенных пресетов используется Direct3D 11."),0,"Direct3D 11|Direct3D 9 Alt",new[]{5,4}),
        new EmulatorOption(Video,"nWindowSize",Lang.Get("Масштаб окна"),Lang.Get("Множитель размера изображения в окне FBNeo."),1,Lang.Get("Авто|1×|2×|3×|4×")),
        new EmulatorOption(Video,"aspect",Lang.Get("Пропорции"),Lang.Get("4:3 для экрана автомата или исходные пропорции пикселей."),0,Lang.Get("Экран 4:3|Пиксели 384×224|Растянуть")),
        new EmulatorOption(Video,"bVidIntegerScale",Lang.Get("Целый масштаб"),Lang.Get("Вписать изображение без дробного увеличения.")),
        new EmulatorOption(Video,"softfx",Lang.Get("Фильтр SoftFX"),Lang.Get("Встроенная обработка пикселей до вывода на экран."),0,
            Lang.Get("Без фильтра|CRT 2×2|CRT 3×3|CRT 4×4"),
            new[]{0,35,36,37}),
        new EmulatorOption(Video,"bVidDX9Bilinear",Lang.Get("Сглаживание"),Lang.Get("Линейная фильтрация при масштабировании."),1,Lang.Get("Точечное|Линейное")),
        new EmulatorOption(Video,"bVidMotionBlur",Lang.Get("Шлейф движения")+" (D3D11)",Lang.Get("Смешивать последовательные кадры.")),
        new EmulatorOption(Video,"bVidVSync",Lang.Get("Вертикальная синхронизация"),Lang.Get("Уменьшает разрывы изображения, может увеличить задержку.")),
        new EmulatorOption(Video,"bVidVRR",Lang.Get("Переменная частота"),Lang.Get("Требуются поддержка VRR монитором и Direct3D 11.")),
        new EmulatorOption(Video,"bVidDX9WinFullscreen",Lang.Get("Полный экран"),Lang.Get("Режим вывода после перехода на полный экран."),0,Lang.Get("Эксклюзивный|Окно без рамки")),
        new EmulatorOption(Video,"bVidTripleBuffer",Lang.Get("Тройная буферизация"),Lang.Get("Работает в полноэкранном режиме.")),
        new EmulatorOption(Sound,"nAudSelect",Lang.Get("Звуковой драйвер"),Lang.Get("Смените драйвер при щелчках или пропадании звука."),0,"DirectSound|XAudio2|WASAPI"),
        new EmulatorOption(Sound,"nAudVolume",Lang.Get("Громкость игры"),Lang.Get("Громкость эмулятора, независимо от музыки клиента."),20,
            string.Join("|",Enumerable.Range(0,21).Select(i=>(i*5)+" %")),Enumerable.Range(0,21).Select(i=>i*500).ToArray()),
        new EmulatorOption(Sound,"rate",Lang.Get("Частота звука"),Lang.Get("Частота вывода для каждого из трёх драйверов."),0,Lang.Get("44 100 Гц|48 000 Гц"),new[]{44100,48000}),
        new EmulatorOption(Sound,"nAudSegCount",Lang.Get("Звуковой буфер"),Lang.Get("Число сегментов. При треске увеличьте буфер."),3,"3|4|5|6|7|8|9|10",new[]{3,4,5,6,7,8,9,10}),
        new EmulatorOption(Sound,"bass",Lang.Get("Усиление баса"),Lang.Get("Фильтр низких частот для всех аудиодрайверов.")),
        new EmulatorOption(Sound,"reverb",Lang.Get("Реверберация"),Lang.Get("Эффект отражений для XAudio2.")),
        new EmulatorOption(Sound,"nInterpolation",Lang.Get("Интерполяция PCM"),Lang.Get("Используется звуковыми чипами с поддержкой интерполяции."),1,Lang.Get("Выкл.|Линейная|Кубическая"),new[]{0,1,3}),
        new EmulatorOption(Core,"fullscreen",Lang.Get("Запуск во весь экран"),Lang.Get("Только обычная офлайн-игра. Тренировка и сеть стартуют в окне."),offline:true),
        new EmulatorOption(Core,"bAutoPause",Lang.Get("Пауза вне фокуса"),Lang.Get("При переключении окна в обычной офлайн-игре."),offline:true),
        new EmulatorOption(Core,"bRunAhead",Lang.Get("Опережение ввода"),Lang.Get("Только обычная офлайн-игра. Повышает нагрузку."),offline:true),
        new EmulatorOption(Core,"bRewindEnabled",Lang.Get("Перемотка назад"),Lang.Get("Записывать состояния только в обычной офлайн-игре."),offline:true),
        new EmulatorOption(Core,"nRewindMemory",Lang.Get("Память перемотки"),Lang.Get("Лимит памяти для сохранённых состояний офлайн."),4,Lang.Get("128 МБ|256 МБ|512 МБ|768 МБ|1 ГБ"),new[]{128,256,512,768,1024},true),
        new EmulatorOption(Core,"bAlwaysDrawFrames",Lang.Get("Рисовать каждый кадр"),Lang.Get("Отключить пропуск отрисовки в обычной офлайн-игре."),offline:true),
        new EmulatorOption(Core,"bEnableHighResTimer",Lang.Get("Точный таймер"),Lang.Get("Таймер высокого разрешения в обычной офлайн-игре."),1,offline:true),
        new EmulatorOption(Core,"bForce60Hz",Lang.Get("Частота 60 Гц"),Lang.Get("Принудительные 60 Гц только в обычной офлайн-игре."),offline:true),
        new EmulatorOption(Ui,"nInputSelect",Lang.Get("Драйвер управления"),Lang.Get("Выберите способ чтения геймпадов."),0,"DirectInput|XInput"),
        new EmulatorOption(Ui,"bInputRumble",Lang.Get("Вибрация"),Lang.Get("Для совместимых геймпадов и игр."),1),
        new EmulatorOption(Ui,"nVidSDisplayStatus",Lang.Get("Индикаторы FBNeo"),Lang.Get("Показывать состояние эмулятора поверх игры."),1),
        new EmulatorOption(Ui,"bShowFrameTime",Lang.Get("Время кадра"),Lang.Get("Добавить миллисекунды к показаниям счётчика FPS.")),
        new EmulatorOption(Ui,"bModelessMenu",Lang.Get("Неблокирующее меню"),Lang.Get("Не останавливать обычную игру при открытии меню."),offline:true),
        new EmulatorOption(Ui,"bNoChangeNumLock",Lang.Get("Сохранять Num Lock"),Lang.Get("Оставлять состояние Num Lock при запуске FBNeo."),1),
        new EmulatorOption(Ui,"bMonitorAutoCheck",Lang.Get("Автовыбор монитора"),Lang.Get("Автоматическое определение экрана для вывода."),1)
    };

    internal static readonly string[] Actions={Lang.Get("Вверх"),Lang.Get("Вниз"),Lang.Get("Влево"),Lang.Get("Вправо"),"LP","MP","HP","LK","MK","HK","Start","Coin"};
    static readonly string[] Names={"Up","Down","Left","Right","Weak Punch","Medium Punch","Strong Punch","Weak Kick","Medium Kick","Strong Kick","Start","Coin"};
    static readonly Dictionary<int,Key> Codes=MakeCodes();
    static Dictionary<int,Key> MakeCodes(){
        var d=new Dictionary<int,Key>{
            {0xc8,System.Windows.Input.Key.Up},{0xd0,System.Windows.Input.Key.Down},{0xcb,System.Windows.Input.Key.Left},{0xcd,System.Windows.Input.Key.Right},{0x39,System.Windows.Input.Key.Space},
            {0x1c,System.Windows.Input.Key.Return},{0x1d,System.Windows.Input.Key.LeftCtrl},{0x9d,System.Windows.Input.Key.RightCtrl},{0x2a,System.Windows.Input.Key.LeftShift},{0x36,System.Windows.Input.Key.RightShift},
            {0x0c,System.Windows.Input.Key.OemMinus},{0x0d,System.Windows.Input.Key.OemPlus},{0x1a,System.Windows.Input.Key.OemOpenBrackets},{0x1b,System.Windows.Input.Key.OemCloseBrackets},
            {0x27,System.Windows.Input.Key.OemSemicolon},{0x28,System.Windows.Input.Key.OemQuotes},{0x29,System.Windows.Input.Key.OemTilde},{0x2b,System.Windows.Input.Key.OemPipe},
            {0x33,System.Windows.Input.Key.OemComma},{0x34,System.Windows.Input.Key.OemPeriod},{0x35,System.Windows.Input.Key.OemQuestion},{0x37,System.Windows.Input.Key.Multiply},
            {0x4a,System.Windows.Input.Key.Subtract},{0x4e,System.Windows.Input.Key.Add},{0x53,System.Windows.Input.Key.Decimal},{0xb5,System.Windows.Input.Key.Divide},
            {0xc7,System.Windows.Input.Key.Home},{0xcf,System.Windows.Input.Key.End},{0xc9,System.Windows.Input.Key.PageUp},{0xd1,System.Windows.Input.Key.PageDown},{0xd2,System.Windows.Input.Key.Insert}
        };
        var rows=new[]{"QWERTYUIOP","ASDFGHJKL","ZXCVBNM"};var starts=new[]{0x10,0x1e,0x2c};
        for(int i=0;i<rows.Length;i++) for(int j=0;j<rows[i].Length;j++)
            d[starts[i]+j]=(Key)((int)System.Windows.Input.Key.A+rows[i][j]-'A');
        int[] num={0x52,0x4f,0x50,0x51,0x4b,0x4c,0x4d,0x47,0x48,0x49};
        for(int i=0;i<10;i++){d[i==0?11:i+1]=(Key)((int)System.Windows.Input.Key.D0+i);d[num[i]]=(Key)((int)System.Windows.Input.Key.NumPad0+i);}
        return d;
    }

    internal static int FromKey(Key key){
        foreach(var pair in Codes) if(pair.Value==key)return pair.Key;
        return 0;
    }
    // FBNeo can bind keys that the WPF editor reserves for navigation.
    // Display and preserve those without taking over Tab, Alt or Delete.
    static readonly Dictionary<int,string> ExtraBindings=new Dictionary<int,string>{
        {0x0e,"Backspace"},{0x0f,"Tab"},{0x38,"Left Alt"},{0x3a,"Caps Lock"},
        {0x45,"Num Lock"},{0x46,"Scroll Lock"},{0x56,"OEM 102"},{0x9c,"Num Enter"},
        {0xb8,"Right Alt"},{0xd3,"Delete"}
    };
    static bool ValidKey(int code){
        return code==0||Codes.ContainsKey(code)||ExtraBindings.ContainsKey(code)||code>=0x4000&&code<=0x4fff;
    }
    internal static string KeyName(int code){
        if(code==0)return "—";
        if(code>=0x4000&&code<=0x4fff){
            int n=code&255;string name="Pad "+(((code>>8)&15)+1)+" ";
            string[] dir={"←","→","↑","↓"};
            if(n<4)return name+dir[n];
            if(n>=16&&n<32)return name+"D-pad "+(n>=20?((n-16)/4+1)+" ":"")+dir[n&3];
            if(n>=128)return name+"B"+(n-127);
            return name+Lang.Get("ось ")+n;
        }
        if(ExtraBindings.TryGetValue(code,out string nameExtra))return nameExtra;
        Key k;if(!Codes.TryGetValue(code,out k))return "FBNeo";
        if(k>=System.Windows.Input.Key.D0&&k<=System.Windows.Input.Key.D9)return ((int)k-(int)System.Windows.Input.Key.D0).ToString();
        switch(code){
            case 0xc8:return "↑";case 0xd0:return "↓";case 0xcb:return "←";case 0xcd:return "→";
            case 0x1c:return "Enter";case 0x39:return Lang.Get("Пробел");case 0x1a:return "[";case 0x1b:return "]";
            case 0x0c:return "-";case 0x0d:return "=";case 0x2b:return "\\";case 0x33:return ",";
            case 0x34:return ".";case 0x35:return "/";case 0x27:return ";";case 0x28:return "'";
        }
        return k.ToString();
    }
    // Retain the original first four preset indices (two sticks, two hats).
    internal static int LayoutSlot(int preset)=>((preset-1)/4)*2+((preset-1)%2);
    internal static bool LayoutHat(int preset)=>(preset-1)%4>=2;
    internal static int PadLayout(int slot,bool hat){
        if(slot<0||slot>=Controllers.Limit)throw new ArgumentOutOfRangeException(nameof(slot));
        return 1+4*(slot/2)+slot%2+(hat?2:0);
    }
    internal bool UsesDirections(int side,int slot,bool hat){
        var map=LayoutKeys(side,PadLayout(slot,hat));
        for(int i=0;i<4;i++)if(map[i]!=Key(side,i))return false;
        return true;
    }
    internal void Directions(int side,int slot,bool hat){
        var map=LayoutKeys(side,PadLayout(slot,hat));
        for(int i=0;i<4;i++)SetKey(side,i,map[i]);
    }
    static int[] LayoutKeys(int side,int preset){
        if(side<1||side>2||preset<0||preset>Controllers.Limit*2)throw new ArgumentOutOfRangeException();
        if(preset==0)return side==1?
            new[]{0xc8,0xd0,0xcb,0xcd,0x1e,0x1f,0x20,0x2c,0x2d,0x2e,0x02,0x06}:
            new[]{0x17,0x25,0x24,0x26,0x4b,0x4c,0x4d,0x4f,0x50,0x51,0x03,0x07};
        int pad=0x4000+LayoutSlot(preset)*256;
        int dir=pad+(LayoutHat(preset)?16:0);
        return new[]{dir+2,dir+3,dir,dir+1,pad+128,pad+129,pad+130,pad+131,pad+132,pad+133,side+1,side+5};
    }
    static string Id(int side,int i){
        if(side<1||side>2||i<0||i>=Actions.Length)throw new ArgumentOutOfRangeException();
        return "P"+side+"."+i;
    }
    readonly Dictionary<string,int> values=new Dictionary<string,int>();
    readonly Dictionary<string,string> revisions=new Dictionary<string,string>();
    readonly HashSet<string> edited=new HashSet<string>();
    string file;
    internal EmulatorOptions(){
        foreach(var f in Fields)values[f.Id]=f.Default;
        for(int p=1;p<=2;p++){
            int[] map=LayoutKeys(p,p-1);
            for(int i=0;i<map.Length;i++)values[Id(p,i)]=map[i];
        }
    }
    internal int this[string id] {
        get{return values[id];}
        set{
            var f=Fields.FirstOrDefault(x=>x.Id==id);
            if(f==null||value<0||value>=f.Choices.Length)throw new ArgumentOutOfRangeException(nameof(value));
            values[id]=value;edited.Add(id);
        }
    }
    internal int Key(int side,int index){return values[Id(side,index)];}
    internal void SetKey(int side,int index,int code){
        if(!ValidKey(code))throw new ArgumentOutOfRangeException(nameof(code));
        var id=Id(side,index);values[id]=code;edited.Add(id);
    }
    internal void Layout(int side,int preset){
        var map=LayoutKeys(side,preset);
        for(int i=0;i<map.Length;i++)SetKey(side,i,map[i]);
    }
    internal int Layout(int side){
        for(int n=0;n<=Controllers.Limit*2;n++){
            var map=LayoutKeys(side,n);
            if(Enumerable.Range(0,map.Length).All(i=>map[i]==Key(side,i)))return n;
        }
        return -1;
    }
    internal bool CanUseKeyboard(int side){
        return !LayoutKeys(side,0).Intersect(Controls(3-side)).Any();
    }
    internal bool Conflict(){
        var used=new HashSet<int>();
        for(int p=1;p<=2;p++)for(int i=0;i<Actions.Length;i++){
            int k=Key(p,i);if(k!=0&&!used.Add(k))return true;
        }
        return false;
    }
    internal void Reset(){
        foreach(var f in Fields)this[f.Id]=f.Default;
        Layout(1,0);Layout(2,1);
    }
    // Video settings are shared by all sessions under one Windows account.
    // Seed only a new local account, never an old FBNeo setup or a restored key.
    internal static void InitializeNewProfile(string root){
        WithSettingsLock(()=>{
            Folder(root);
            string settings=SettingsFile(root);
            if(File.Exists(settings)||Directory.EnumerateDirectories(root).Any(p=>File.Exists(AppFile(p))))return;
            var options=Stored(settings);
            options.Preset(3); // The same CRT 3x3 preset as Settings > Emulator > Video.
            options.SaveChanges();
        });
    }
    internal void Preset(int n){
        if(n<0||n>3)throw new ArgumentOutOfRangeException(nameof(n));
        this["nVidSelect"]=0;this["aspect"]=0;
        this["softfx"]=n==3?2:0;
        this["bVidDX9Bilinear"]=n==2?1:0;
        this["bVidMotionBlur"]=0;this["bVidVSync"]=0;
        this["bVidVRR"]=n==1?1:0;this["bVidTripleBuffer"]=0;
        this["bVidIntegerScale"]=n==1?0:1;
    }

    // Presets are separate from emulator.options. Row order is save order,
    // allowing old five-column records to be loaded without a migration.
    internal sealed class ControlPreset {
        internal readonly string Name,DeviceKey,DeviceName;
        internal readonly int Driver,Side;
        internal readonly int[] Keys;
        internal ControlPreset(string name,string device,string label,int driver,int[] keys,int side){
            Name=name;DeviceKey=device;DeviceName=label;Driver=driver;Keys=keys;Side=side;
        }
        internal bool Same(ControlPreset other)=>other!=null&&Side==other.Side&&Driver==other.Driver&&DeviceKey==other.DeviceKey&&
            string.Equals(Name,other.Name,StringComparison.OrdinalIgnoreCase);
        internal bool Keyboard=>Driver==-1;
        internal string Display=>Keyboard?Lang.Get("Клавиатура"):DeviceName+" · "+(Driver==1?"XInput":"DirectInput");
        internal Controller Find(Controller[] devices)=>devices.FirstOrDefault(d=>d.DeviceKey==DeviceKey);
        static string Encode(string text)=>Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
        static string Decode(string text)=>Encoding.UTF8.GetString(Convert.FromBase64String(text));
        internal string Serialize()=>string.Join("\t",Encode(Name),Encode(DeviceKey),Encode(DeviceName),
            Driver.ToString(CultureInfo.InvariantCulture),string.Join(",",Keys.Select(n=>n.ToString(CultureInfo.InvariantCulture))),Side==2?"2":"1");
        internal static ControlPreset Parse(string line){
            string[] parts=line.Split('\t');
            // Legacy 0.9.24 rows lacked a side. Default those maps to P1.
            if((parts.Length!=5&&parts.Length!=6)||(parts.Length==6&&parts[5]!="1"&&parts[5]!="2")||!int.TryParse(parts[3],NumberStyles.Integer,CultureInfo.InvariantCulture,out var driver)||
                driver< -1||driver>1)return null;
            var numbers=parts[4].Split(',');
            if(numbers.Length!=Actions.Length)return null;
            var keys=new int[numbers.Length];
            for(int i=0;i<keys.Length;i++)
                if(!int.TryParse(numbers[i],NumberStyles.None,CultureInfo.InvariantCulture,out keys[i])||!ValidKey(keys[i]))return null;
            int[] slots=PadSlots(keys);
            if(slots.Length!=(driver==-1?0:1))return null;
            try{
                string name=Decode(parts[0]),id=Decode(parts[1]),device=Decode(parts[2]);
                if(!GoodName(name)||string.IsNullOrEmpty(id)||id.Length>512||device.Length>300||
                    (id=="keyboard")!=(driver==-1))return null;
                return new ControlPreset(name,id,device,driver,keys,parts.Length==6&&parts[5]=="2"?2:1);
            }catch(FormatException){return null;}
        }
        internal static bool GoodName(string name)=>!string.IsNullOrWhiteSpace(name)&&name.Length<=32&&!name.Any(char.IsControl);
    }
    static int[] PadSlots(int[] keys)=>keys.Where(k=>k>=0x4000).Select(k=>(k>>8)&15).Distinct().ToArray();
    internal int[] Controls(int side)=>Enumerable.Range(0,Actions.Length).Select(i=>Key(side,i)).ToArray();
    internal ControlPreset MakeControlPreset(int side,string name,Controller[] devices){
        name=(name??"").Trim();
        if(!ControlPreset.GoodName(name))throw new InvalidDataException(Lang.Get("Укажите название от 1 до 32 символов."));
        int[] keys=Controls(side),slots=PadSlots(keys);
        if(slots.Length==0)return new ControlPreset(name,"keyboard","",-1,keys,side);
        if(slots.Length!=1)throw new InvalidDataException(Lang.Get("Используйте один геймпад на пресет."));
        var pad=devices.FirstOrDefault(d=>d.Slot==slots[0]);
        if(pad==null)throw new InvalidDataException(Lang.Get("Устройство не найдено"));
        string label=pad.Name??"Pad";
        if(pad.DeviceKey.StartsWith("slot:",StringComparison.Ordinal))label+=" · Pad "+(pad.Slot+1);
        return new ControlPreset(name,pad.DeviceKey,label,this["nInputSelect"],keys,side);
    }
    internal bool TryControlPreset(int side,ControlPreset preset,Controller[] devices){
        var pad=preset.Find(devices);
        if(!preset.Keyboard&&(preset.Driver!=this["nInputSelect"]||pad==null))return false;
        // Keep keyboard actions, Start/Coin and unassigned keys untouched. The
        // low byte is FBNeo's button/axis code, the high byte is a volatile slot.
        for(int i=0;i<Actions.Length;i++){
            int key=preset.Keys[i];
            SetKey(side,i,key<0x4000?key:pad.Code(key&255));
        }
        return true;
    }
    string PresetFile=>Path.Combine(Path.GetDirectoryName(file),"controls-v1.tsv");
    internal List<ControlPreset> ReadControlPresets(){
        if(file==null)return new List<ControlPreset>();
        var result=new List<ControlPreset>();
        foreach(string row in Read(PresetFile).Split('\n')){
            if(string.IsNullOrWhiteSpace(row))continue;
            var preset=ControlPreset.Parse(row.TrimEnd('\r'));
            if(preset==null)throw new InvalidDataException();
            result.Add(preset);
        }
        return result;
    }
    internal List<ControlPreset> WriteControlPreset(ControlPreset item,ControlPreset previous,bool remove=false){
        if(file==null)throw new InvalidOperationException();
        using(var mutex=new System.Threading.Mutex(false,@"Local\SF3NextControlPresets")){
            try{if(!mutex.WaitOne(600))throw new IOException();}
            catch(System.Threading.AbandonedMutexException){}
            try{
                Folder(Path.GetDirectoryName(file));
                var list=ReadControlPresets();
                int index=list.FindIndex(p=>p.Same(item));
                if(previous==null){
                    if(remove||index>=0||list.Count>=512)throw new IOException();
                    list.Add(item);
                }else{
                    // A second client may have edited a preset since it was selected.
                    if(index<0||list[index].Serialize()!=previous.Serialize())throw new IOException();
                    list.RemoveAt(index);
                    if(!remove)list.Add(item); // newest save wins, including overwrites
                }
                Store(PresetFile,string.Concat(list.Select(p=>p.Serialize()+"\r\n")));
                return list;
            }finally{mutex.ReleaseMutex();}
        }
    }

    // The automatic layout is a transient overlay. It never writes to the
    // user's settings file. Only a deliberate change in the editor does that.
    internal static Func<AutomaticControls> RuntimeControls {get;set;}
    internal void AcceptPreset(int side){for(int i=0;i<Actions.Length;i++)edited.Remove(Id(side,i));}
    internal bool DriverEdited=>edited.Contains("nInputSelect");
    internal void DisplayDriver(EmulatorOptions source){
        if(!DriverEdited)values["nInputSelect"]=source["nInputSelect"];
    }
    internal bool EditedControls(int side)=>Enumerable.Range(0,Actions.Length).Any(i=>edited.Contains(Id(side,i)));
    internal void DisplayControls(int side,int[] keys){
        for(int i=0;i<keys.Length;i++)values[Id(side,i)]=keys[i];
    }
    internal sealed class AutomaticControls {
        internal readonly ControlPreset[] Picks=new ControlPreset[2];
        internal readonly bool[] Managed=new bool[2];
        readonly List<string> arrival=new List<string>();
        readonly bool[] manual=new bool[2],preferKeyboard=new bool[2];
        Controller[] known=new Controller[0];
        internal EmulatorOptions Current{get;private set;}
        internal bool ManualP1=>manual[0];
        internal void PreferManual(int side)=>manual[side-1]=true;
        internal void PreferSaved(ControlPreset map,bool removed){
            manual[map.Side-1]=false;
            preferKeyboard[map.Side-1]=!removed&&map.Keyboard;
            if(!removed&&!map.Keyboard){arrival.Remove(map.DeviceKey);arrival.Add(map.DeviceKey);}
        }
        static bool Overlap(int[] a,int[] b)=>a.Any(k=>k!=0&&b.Contains(k));
        internal bool Resolve(EmulatorOptions source,List<ControlPreset> maps,Controller[] devices){
            int driver=source["nInputSelect"];
            var padMaps=maps.Where(p=>p.Driver==driver).GroupBy(p=>p.DeviceKey).Select(g=>g.Last()).ToList();
            var connected=devices.Select(p=>p.DeviceKey).ToArray();
            var added=connected.Except(known.Select(p=>p.DeviceKey)).ToArray();
            var removed=known.Where(p=>!connected.Contains(p.DeviceKey)).ToArray();
            // The first scan treats the already plugged-in controllers as a
            // single batch. File order then resolves ties by most recent save.
            arrival.RemoveAll(id=>!connected.Contains(id));
            if(known.Length>0)foreach(var p in maps.Where(m=>added.Contains(m.DeviceKey))) {
                arrival.Remove(p.DeviceKey);arrival.Add(p.DeviceKey);
            }
            known=devices;
            var next=new EmulatorOptions();
            next.values["nInputSelect"]=driver;
            int[][] original={source.Controls(1),source.Controls(2)};
            int[][] result={original[0],original[1]};
            var previous=(bool[])Managed.Clone();
            Array.Clear(Picks,0,2);Array.Clear(Managed,0,2);
            var fallback=new ControlPreset[2];
            int[] Keyboard(int i){
                if(fallback[i]!=null)return fallback[i].Keys;
                if(PadSlots(original[i]).Length==0)return original[i];
                return LayoutKeys(i+1,0);
            }
            for(int i=0;i<2;i++){
                var eligible=padMaps.Where(p=>p.Side==i+1).ToList();
                if(eligible.Any(p=>added.Contains(p.DeviceKey)))manual[i]=preferKeyboard[i]=false;
                if(removed.Any(d=>PadSlots(original[i]).Contains(d.Slot)))manual[i]=false;
                fallback[i]=maps.LastOrDefault(m=>m.Keyboard&&m.Side==i+1);
                if(manual[i]||(eligible.Count==0&&fallback[i]==null))continue;
                var saved=eligible.Where(p=>!preferKeyboard[i]&&p.Find(devices)!=null)
                    .OrderBy(p=>arrival.IndexOf(p.DeviceKey)).ThenBy(p=>maps.IndexOf(p)).LastOrDefault();
                Picks[i]=saved??fallback[i];
                Managed[i]=true;
                if(saved==null)result[i]=Keyboard(i);
                else {
                    next.TryControlPreset(i+1,saved,devices);
                    result[i]=next.Controls(i+1);
                }
            }
            // Default P2 occupies Pad 1. Lend that pad to P1 without rewriting
            // P2's original layout. Never auto-reassign an explicit custom map.
            if(Overlap(result[0],result[1])&&Managed[0]&&!Managed[1]&&!manual[1]&&source.Layout(2)==1){
                result[1]=LayoutKeys(2,0);Managed[1]=true;
            }
            // A custom keyboard layout may use the other player's Start/Coin.
            // Try that side's stock keyboard first, then leave both untouched.
            foreach(int i in new[]{1,0}){
                if(!Managed[i]||!Overlap(result[0],result[1]))continue;
                var keys=LayoutKeys(i+1,0);
                if(!Overlap(keys,result[1-i])){result[i]=keys;Picks[i]=null;}
            }
            if(Overlap(result[0],result[1])){
                result=original;
                Array.Clear(Managed,0,2);Array.Clear(Picks,0,2);
            }
            for(int i=0;i<2;i++)next.DisplayControls(i+1,result[i]);
            bool changed=Current==null?Managed.Any(x=>x):!previous.SequenceEqual(Managed)||
                Current["nInputSelect"]!=driver||!result[0].SequenceEqual(Current.Controls(1))||!result[1].SequenceEqual(Current.Controls(2));
            Current=next;
            return changed;
        }
    }

    static void CheckFile(string path){
        if(Directory.Exists(path))throw new IOException(Lang.Get("Ожидался файл настроек."));
        if(!File.Exists(path))return;
        var f=new FileInfo(path);
        if((f.Attributes&FileAttributes.ReparsePoint)!=0||f.Length>2*1024*1024)
            throw new IOException(Lang.Get("Недопустимый файл настроек FBNeo."));
    }
    static void Folder(string path) {
        if((Directory.CreateDirectory(path).Attributes&FileAttributes.ReparsePoint)!=0)
            throw new IOException(Lang.Get("Для настроек эмулятора нужна обычная папка."));
    }
    static readonly Encoding Bytes=Encoding.GetEncoding(28591);
    static string Read(string path){
        CheckFile(path);
        return File.Exists(path)?Bytes.GetString(File.ReadAllBytes(path)):"";
    }
    static void Store(string path,string content,bool keep=false){
        CheckFile(path);
        var temp=path+"."+Guid.NewGuid().ToString("N").Substring(0,8)+".tmp";
        using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            byte[] data=Bytes.GetBytes(content);
            stream.Write(data,0,data.Length);stream.Flush(true);
        }
        try {
            if(File.Exists(path)){
                string backup=path+".pre-next.bak";
                File.Replace(temp,path,keep&&!File.Exists(backup)&&!Directory.Exists(backup)?backup:null);
            } else File.Move(temp,path);
        } finally { if(File.Exists(temp))File.Delete(temp); }
    }

    static string SettingsFile(string labDir){
        return Path.Combine(labDir??Path.Combine(Session.Local,"standalone"),"emulator.options");
    }
    static EmulatorOptions Stored(string path){
        var options=new EmulatorOptions{file=path};
        foreach(string row in Read(path).Split('\n')){
            string[] parts=row.Trim().Split('=');
            int n;Guid g;
            // Older clients saved a list position. Never reinterpret Scale2x etc. as CRT.
            bool currentFx=parts[0]=="softfxCps3";
            if(currentFx)parts[0]="softfx";
            if(parts.Length!=3||!options.values.ContainsKey(parts[0])||!int.TryParse(parts[1],out n)||
                !Guid.TryParseExact(parts[2],"N",out g))continue;
            string id=parts[0];var f=Fields.FirstOrDefault(x=>x.Id==id);
            if(id=="softfx"&&!currentFx)n=n>=16&&n<=18?n-15:0;
            if(f==null?!ValidKey(n):n<0||n>=f.Choices.Length)continue;
            options.values[id]=n;options.revisions[id]=g.ToString("N");
        }
        return options;
    }
    internal static EmulatorOptions Load(string labDir=null){
        var options=Stored(SettingsFile(labDir));
        string path=labDir??Path.Combine(Session.Local,"standalone","Offline");
        options.ReadOverrides(path);
        return options;
    }
    internal void Save(){
        if(file==null)throw new InvalidOperationException(Lang.Get("Параметры предпросмотра доступны только в памяти."));
        if(edited.Count==0)return;
        WithSettingsLock(SaveChanges);
    }
    static void WithSettingsLock(Action commit){
        using(var mutex=new System.Threading.Mutex(false,@"Local\SF3NextEmulatorOptions")){
            try{if(!mutex.WaitOne(600))throw new IOException();}
            catch(System.Threading.AbandonedMutexException){}
            try{commit();}finally{mutex.ReleaseMutex();}
        }
    }
    void SaveChanges(){
        Folder(Path.GetDirectoryName(file));
        var copy=Stored(file);
        foreach(var id in edited){
            copy.values[id]=values[id];
            copy.revisions[id]=Guid.NewGuid().ToString("N");
        }
        string data=string.Concat(copy.revisions.OrderBy(pair=>pair.Key,StringComparer.Ordinal).Select(pair=>
            (pair.Key=="softfx"?"softfxCps3":pair.Key)+"="+copy.values[pair.Key].ToString(CultureInfo.InvariantCulture)+"="+pair.Value+"\r\n"));
        Store(file,data);
        foreach(var id in edited)revisions[id]=copy.revisions[id];
        edited.Clear();
    }

    static string AppFile(string profile)=>Path.Combine(profile,"config","sf3-fbneo.ini");
    static string GameFile(string profile)=>Path.Combine(profile,"config","games","sfiii3nr1.ini");
    static string StampFile(string profile)=>Path.Combine(profile,"config","sf3-next.applied");
    static string GameLabel(int p,int i)=> "P"+p+" "+Names[i];
    static string InputPattern(string label)=>"(?m)^[ \\t]*input[ \\t]+\""+Regex.Escape(label)+"\"[ \\t]+";
    static string Pattern(string field)=>"(?m)^[ \\t]*"+Regex.Escape(field)+"[ \\t]+";
    static int Number(string content,string field,int fallback=0){
        Match m=Regex.Match(content,Pattern(field)+@"(-?[0-9]+)[ \t]*\r?$");
        int value;return m.Success&&int.TryParse(m.Groups[1].Value,out value)?value:fallback;
    }
    static string Put(string content,string pattern,string line){
        string match=pattern+@"[^\r\n]*";
        if(Regex.IsMatch(content,match))return Regex.Replace(content,match,m=>line);
        string nl=content.Contains("\n")&&!content.Contains("\r\n")?"\n":"\r\n";
        return content+(content.Length!=0&&!content.EndsWith("\n",StringComparison.Ordinal)?nl:"")+line+nl;
    }
    internal static void SyncGamePath(string path,string folder){
        // Read/Store preserve the original bytes outside this single FBNeo setting.
        string old=Read(path);
        string line=Bytes.GetString(Encoding.Default.GetBytes(GameSetup.IniLine(folder)));
        var key=new Regex(@"(?m)^[ \t]*szAppRomPaths\[0\](?:[ \t][^\r\n]*)?(?=\r?$)");
        string revised=key.IsMatch(old)?key.Replace(old,m=>line):old.TrimEnd('\r','\n')+"\r\n"+line+"\r\n";
        if(revised!=old)Store(path,revised,true);
    }
    static string Set(string app,string field,int value){
        return Put(app,Pattern(field),field+" "+value.ToString(CultureInfo.InvariantCulture));
    }
    bool Pending(string id,string applied){
        string rev;return revisions.TryGetValue(id,out rev)&&!applied.Contains("\n"+id+"="+rev+"\n");
    }
    // FBNeo writes its INI back on exit. Save only the replaced input rows in
    // the per-session receipt so automatic mappings never become F5 overrides.
    static string InputLine(string name,int code)=>"input  \""+name+"\"  "+
        (code==0?"constant 0x00":"switch 0x"+code.ToString("X2",CultureInfo.InvariantCulture));
    static void RestoreAutomatic(ref string game,ref string stamp){
        if(!stamp.Contains("auto."))return;
        var pattern=new Regex(@"(?m)^auto\.([12])\.([0-9]{1,2})=([0-9]{1,5}):([a-zA-Z0-9+/=]*)\n?");
        foreach(Match marker in pattern.Matches(stamp)){
            int side=int.Parse(marker.Groups[1].Value),i=int.Parse(marker.Groups[2].Value);
            if(i>=Actions.Length)continue;
            string row=InputPattern(GameLabel(side,i));
            var current=Regex.Match(game,row+@"(?:switch|constant)[ \t]+0x([0-9a-fA-F]{1,4})[ \t]*(?=\r?$)");
            if(!current.Success||Convert.ToInt32(current.Groups[1].Value,16)!=int.Parse(marker.Groups[3].Value))continue;
            string prior;
            try{prior=Bytes.GetString(Convert.FromBase64String(marker.Groups[4].Value));}
            catch(FormatException){continue;}
            if(prior.Length==0)game=Regex.Replace(game,row+@"[^\r\n]*(?:\r?\n|$)","");
            else if(Regex.IsMatch(prior,row)&&prior.IndexOfAny(new[]{'\r','\n','\0'})<0)game=Put(game,row,prior);
        }
        stamp=pattern.Replace(stamp,"");
    }
    static void ApplyAutomatic(AutomaticControls runtime,ref string game,ref string stamp){
        if(runtime?.Current==null)return;
        for(int p=1;p<=2;p++){
            if(!runtime.Managed[p-1])continue;
            if(game.Length==0)game="version 0x100003\r\n\r\n";
            if(stamp.Length>0&&!stamp.EndsWith("\n",StringComparison.Ordinal))stamp+="\n";
            for(int i=0;i<Actions.Length;i++){
                string name=GameLabel(p,i),pattern=InputPattern(name);
                int code=runtime.Current.Key(p,i);
                string prior=Regex.Match(game,pattern+@"[^\r\n]*").Value;
                string row=InputLine(name,code);
                if(prior==row)continue;
                stamp+="auto."+p+"."+i+"="+code+":"+Convert.ToBase64String(Bytes.GetBytes(prior))+"\n";
                game=Put(game,pattern,row);
            }
        }
    }

    void ReadOverrides(string profile){
        string app=Read(AppFile(profile)),game=Read(GameFile(profile)),applied="\n"+Read(StampFile(profile)).Replace("\r","")+"\n";
        RestoreAutomatic(ref game,ref applied);
        // Show manual F5 edits from the local offline profile. A newly chosen
        // setting not yet applied to that profile still takes precedence.
        foreach(var f in Fields){
            if(Pending(f.Id,applied)||app.Length==0||f.Id=="fullscreen")continue;
            int value;
            switch(f.Id){
                case "aspect":value=Number(app,"bVidFullStretch")==1?2:Number(app,"bVidCorrectAspect",1)==1?0:1;break;
                case "softfx":value=Number(app,"nVidBlitterOpt["+Number(app,"nVidSelect",5)+"]")&255;break;
                case "rate":value=Number(app,"nAudSampleRate["+Number(app,"nAudSelect")+"]");break;
                case "bass":value=Number(app,"nAudDSPModule["+Number(app,"nAudSelect")+"]")&1;break;
                case "reverb":value=(Number(app,"nAudDSPModule[1]")>>1)&1;break;
                default:value=Number(app,f.Id,-1);break;
            }
            int position=Array.IndexOf(f.Values,value);
            if(position>=0)values[f.Id]=position;
            else if(f.Id=="softfx")values[f.Id]=0;
        }
        if(Number(app,"bSaveInputs",1)==0)return;
        for(int p=1;p<=2;p++)for(int i=0;i<Actions.Length;i++){
            string id=Id(p,i);if(Pending(id,applied))continue;
            int code=Binding(game,p,i);
            if(code>=0)values[id]=code;
        }
    }

    static int Binding(string game,int p,int i){
        var m=Regex.Match(game,InputPattern(GameLabel(p,i))+@"(?:(switch|constant)[ \t]+0x([0-9a-fA-F]{1,4})|(undefined))[ \t]*\r?$");
        if(!m.Success)return -1;
        if(m.Groups[3].Success)return 0; // F5 Delete. Re-apply as constant 0 to prevent rebinding.
        int code=Convert.ToInt32(m.Groups[2].Value,16);
        return ValidKey(code)&&(m.Groups[1].Value=="switch"||code==0)?code:-1;
    }

    // Every local session has its own INI. FBNeo writes this file on clean
    // exit. Compare with the actual launch image (including transient USB
    // mappings), not with Offline or with the currently visible editor.
    internal sealed class ControlSync {
        internal const int DriverChanged=4; // bits 0 and 1 mark the P1 / P2 bindings
        readonly string profile,file,before,receipt;
        readonly int driver;
        internal ControlSync(string profile,string labDir=null){
            this.profile=profile;file=SettingsFile(labDir);
            before=Read(GameFile(profile));
            receipt="\n"+Read(StampFile(profile)).Replace("\r","")+"\n";
            driver=Number(Read(AppFile(profile)),"nInputSelect");
        }
        internal int Commit(){
            string app=Read(AppFile(profile)),after=Read(GameFile(profile));
            int next=Number(app,"nInputSelect",-1);
            if((before==after&&driver==next)||after.Length==0||Number(app,"bSaveInputs",1)==0)return 0;

            var standard=new EmulatorOptions();
            var changed=new bool[2,Actions.Length];
            int[,] mapped=new int[2,Actions.Length];
            for(int p=1;p<=2;p++)for(int i=0;i<Actions.Length;i++){
                int old=Binding(before,p,i),code=Binding(after,p,i);
                mapped[p-1,i]=code;
                changed[p-1,i]=code>=0&&code!=(old<0?standard.Key(p,i):old);
            }
            int result=0;
            WithSettingsLock(()=>{
                var settings=Stored(file);
                // A different client can save while this match is running.
                // Only import keys whose revision still matches the receipt.
                for(int p=1;p<=2;p++){
                    if(!Enumerable.Range(0,Actions.Length).Any(i=>changed[p-1,i]))continue;
                    bool automatic=receipt.Contains("\nauto."+p+".");
                    for(int i=0;i<Actions.Length;i++){
                        int code=mapped[p-1,i];
                        if(code<0||settings.Pending(Id(p,i),receipt))continue;
                        // With a preset, keep the full edited side together. Otherwise
                        // a single changed button would land on the underlying device.
                        if(!automatic&&!changed[p-1,i])continue;
                        settings.SetKey(p,i,code);
                        result|=1<<(p-1);
                    }
                }
                // P1 can have borrowed the stock P2 pad for this session. Keep
                // P2 on the same safe keyboard layout if F5 adopted that pad.
                int[] keyboard=LayoutKeys(2,0);
                if(result==1&&receipt.Contains("\nauto.2.")&&settings.Layout(2)==1&&settings.Conflict()&&
                    settings.CanUseKeyboard(2)&&Enumerable.Range(0,Actions.Length).All(i=>
                        mapped[1,i]==keyboard[i]&&!settings.Pending(Id(2,i),receipt))){
                    settings.Layout(2,0);result|=2;
                }
                if(next>=0&&next<=1&&driver!=next&&!settings.Pending("nInputSelect",receipt)){
                    settings["nInputSelect"]=next;
                    result|=DriverChanged;
                }
                if(result!=0)settings.SaveChanges();
            });
            return result;
        }
    }

    // One revision per changed control, one receipt per profile. No blanket
    // rewrite on launch, so edits in FBNeo stay until that control changes.
    internal static bool Apply(string profile,bool normalOffline,string labDir=null,AutomaticControls runtime=null){
        if(runtime==null&&labDir==null)runtime=RuntimeControls?.Invoke();
        var opt=Stored(SettingsFile(labDir));
        string ap=AppFile(profile),gp=GameFile(profile),sp=StampFile(profile);
        string app=Read(ap),game=Read(gp),stamp=Read(sp).Replace("\r","");
        string beforeApp=app,beforeGame=game,beforeStamp=stamp;
        RestoreAutomatic(ref game,ref stamp);
        bool full=normalOffline&&opt["fullscreen"]==1;
        string applied="\n"+stamp+"\n";
        var changes=new HashSet<string>();
        foreach(var f in Fields){
            if((f.Offline&&!normalOffline)||!opt.Pending(f.Id,applied))continue;
            changes.Add(f.Id);
            int v=f.Values[opt[f.Id]];
            switch(f.Id){
                case "fullscreen":break;
                case "aspect":
                    app=Set(app,"bVidFullStretch",v==2?1:0);
                    app=Set(app,"bVidCorrectAspect",v==0?1:0);
                    break;
                case "softfx":
                    for(int i=4;i<=5;i++){
                        string key="nVidBlitterOpt["+i+"]";
                        app=Set(app,key,(Number(app,key)&~255)|v);
                    }
                    break;
                case "rate":
                    for(int i=0;i<3;i++)app=Set(app,"nAudSampleRate["+i+"]",v);
                    break;
                case "bass":
                    for(int i=0;i<3;i++){
                        string key="nAudDSPModule["+i+"]";
                        app=Set(app,key,(Number(app,key)&~1)|v);
                    }
                    break;
                case "reverb":
                    app=Set(app,"nAudDSPModule[1]",(Number(app,"nAudDSPModule[1]")&~2)|(v<<1));break;
                default:app=Set(app,f.Id,v);break;
            }
        }
        for(int p=1;p<=2;p++)for(int i=0;i<Actions.Length;i++){
            string id=Id(p,i);if(!opt.Pending(id,applied))continue;
            changes.Add(id);
            if(game.Length==0)game="version 0x100003\r\n\r\n";
            string name=GameLabel(p,i);int code=opt.Key(p,i);
            game=Put(game,InputPattern(name),InputLine(name,code));
        }
        foreach(string id in changes){
            string row=id+"="+opt.revisions[id];
            string pattern="(?m)^"+Regex.Escape(id)+"=.*$";
            stamp=Regex.IsMatch(stamp,pattern)?Regex.Replace(stamp,pattern,row):stamp+row+"\n";
        }
        ApplyAutomatic(runtime,ref game,ref stamp);
        if(app!=beforeApp)Store(ap,app,true);
        if(game!=beforeGame)Store(gp,game,true);
        if(stamp!=beforeStamp)Store(sp,stamp);
        return full;
    }
}

internal sealed partial class Shell {
    void LaunchStandalone(){
        if(current!=null||closing||FromHall||AtSpace||spacePending||SearchBusy||offer!=null||placing||
            tablePending||myTable!=null||IsViewing||PlayingReplay){
            emulatorPane.Status(Lang.Get("Для запуска завершите матч, поиск или просмотр и выйдите из комнаты."),"#F78166");
            return;
        }
        Begin(0,standalone:true);
    }
}
}
