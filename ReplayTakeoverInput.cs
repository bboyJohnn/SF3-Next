using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace Next {
// Replay takeover uses the local online layout (P1), whichever fighter is
// controlled. Only directions and the six attacks can enter the replay.
internal sealed class ReplayTakeoverInput : IDisposable {
    readonly Window player;
    readonly EmulatorOptions saved;
    readonly EmulatorOptions.AutomaticControls runtime;
    EmulatorOptions current;
    int[] bindings;
    int keyboard,slots;
    bool useDefaultPad,manualP1;
    string deviceKey;
    internal bool ExtraPadActive=>pad!=null&&pad.DefaultConnected;
    bool disposed;
    PadReader pad;
    int stoppedAt;
    bool retry;

    internal ReplayTakeoverInput(Window player){
        this.player=player;
        try{
            saved=EmulatorOptions.Load();
            runtime=EmulatorOptions.RuntimeControls?.Invoke();
        }catch(Exception e)when(e is IOException||e is InvalidDataException||e is UnauthorizedAccessException||
            e is InvalidOperationException||e is System.Security.SecurityException){
            // A missing or unreadable local configuration must not stop playback.
        }
        if(saved==null)saved=new EmulatorOptions();
        Refresh();
        player.Deactivated+=Deactivate;
    }

    // RuntimeControls keeps the same resolver for the lifetime of the shell
    // and publishes a new immutable layout when an active preset changes.
    void Refresh(){
        var next=runtime?.Current!=null&&runtime.Managed[0]?runtime.Current:saved;
        bool unmanaged=next==saved;
        string key=unmanaged?null:runtime.Picks[0]?.DeviceKey;
        bool manual=runtime?.ManualP1==true;
        if(ReferenceEquals(next,current)&&deviceKey==key&&manualP1==manual)return;
        manualP1=manual;
        var updated=next.Controls(1);
        // Only the stock keyboard layout may also use a single unambiguous
        // controller. A selected preset or an explicit mapping always wins.
        bool extra=unmanaged&&!manual&&next.Layout(1)==0;
        if(current!=null&&extra==useDefaultPad&&key==deviceKey&&
            next["nInputSelect"]==current["nInputSelect"]&&updated.SequenceEqual(bindings)){
            current=next;
            return;
        }
        Clear();
        current=next;
        bindings=updated;
        deviceKey=key;
        useDefaultPad=extra;
        slots=0;
        for(int i=0;i<10;i++)
            if(bindings[i]>=0x4000)slots|=1<<((bindings[i]>>8)&15);
    }
    static int Code(Key key){
        // Extra switches that can be configured from the FBNeo F5 dialog.
        switch(key){
            case Key.Back:return 0x0e;
            case Key.Tab:return 0x0f;
            case Key.LeftAlt:return 0x38;
            case Key.Capital:return 0x3a;
            case Key.NumLock:return 0x45;
            case Key.Scroll:return 0x46;
            case Key.Oem102:return 0x56;
            case Key.RightAlt:return 0xb8;
            case Key.Delete:return 0xd3;
            default:return EmulatorOptions.FromKey(key);
        }
    }
    internal bool Handle(KeyEventArgs e,bool down){
        if(disposed)return false;
        Refresh();
        var key=e.Key==Key.System?e.SystemKey:e.Key;
        int code=Code(key);
        if(code==0)return false;
        int index=Array.IndexOf(bindings,code,0,10);
        // WPF reports both Enter keys as Return. Prefer the regular binding.
        if(index<0&&key==Key.Return)index=Array.IndexOf(bindings,0x9c,0,10);
        if(index<0)return false;
        int bit=4<<index;
        if(!down)keyboard&=~bit;
        else if(player.IsActive&&!e.IsRepeat)keyboard|=bit;
        return true;
    }

    internal int Mask {
        get{
            if(disposed||!player.IsActive)return 0;
            Refresh();
            if(slots==0&&!useDefaultPad)return keyboard;
            if(pad==null&&(!retry||unchecked((uint)(Environment.TickCount-stoppedAt))>=650)){
                var window=new WindowInteropHelper(player).Handle;
                if(window!=IntPtr.Zero){
                    pad=new PadReader();
                    Poll(pad,window,bindings,slots,current["nInputSelect"]==1,
                        deviceKey);
                }
            }
            return pad?.Read(keyboard)??keyboard;
        }
    }

    // Each acquisition has a separate mailbox. A late sample from a cancelled
    // worker cannot reassert buttons after pause, unplug, focus loss or close.
    sealed class PadReader {
        internal readonly CancellationTokenSource Cancel=new CancellationTokenSource();
        internal volatile bool DefaultConnected;
        const int MaxAge=125;
        readonly int[] pressedAt=new int[10];
        int held,pending,tick;
        // The pad worker may deliver both edges while the Dispatcher is busy.
        // Keep only unseen presses. The lock never spans a driver call.
        internal void Publish(int keys){
            lock(this){
                tick=Environment.TickCount;
                int rising=keys&~held;
                if((keys&0x0c)!=0)pending&=keys|~0x0c;
                if((keys&0x30)!=0)pending&=keys|~0x30;
                if(rising!=0){
                    for(int i=0;i<10;i++)if((rising&(4<<i))!=0)pressedAt[i]=tick;
                    pending|=rising;
                }
                held=keys;
            }
        }
        internal int Read(int keyboard){
            lock(this){
                int now=Environment.TickCount;
                int taps=pending;
                pending=0;
                if(unchecked((uint)(now-tick))>=MaxAge)return keyboard;
                int active=keyboard|held;
                if(taps==0)return active;
                // Fresh directions take priority over a missed opposite tap.
                if((active&0x0c)!=0||(taps&0x0c)==0x0c)taps&=~0x0c;
                if((active&0x30)!=0||(taps&0x30)==0x30)taps&=~0x30;
                for(int i=0;i<10;i++)
                    if(unchecked((uint)(now-pressedAt[i]))>=MaxAge)taps&=~(4<<i);
                return active|taps;
            }
        }
    }
    async void Poll(PadReader reader,IntPtr window,int[] map,int destinations,bool hybrid,string device){
        var token=reader.Cancel.Token;
        try{
            await Task.Run(()=>{
                if(token.IsCancellationRequested)return;
                // NavigationPads may have XInput slot numbers even in DirectInput mode.
                var pads=Controllers.Scan(hybrid);
                int automatic=-1;
                if(destinations==0){
                    if(pads.Length!=1)return;
                    automatic=pads[0].Code(0);
                }else{
                    pads=pads.Where(p=>(destinations&(1<<p.Slot))!=0&&
                        (device==null||p.DeviceKey==device)).ToArray();
                }
                int suppressed=0xffc;
                Controllers.Poll(pads,window,token,keys=>{
                    int mask=0;
                    if(automatic>=0){
                        reader.DefaultConnected=true;
                        foreach(var key in keys){
                            int code=key-automatic;
                            if(code>=16&&code<=19)code-=16; // d-pad and left stick
                            if(code>=0&&code<=3)mask|=4<<(code^2);
                            else if(code>=128&&code<=133)mask|=64<<(code-128);
                        }
                    }else{
                        for(int i=0;i<10;i++)if(map[i]>=0x4000&&keys.Contains(map[i]))mask|=4<<i;
                    }
                    // Require release of any control held during acquisition.
                    suppressed&=mask;
                    reader.Publish(mask&~suppressed);
                },true,5);
            });
        }catch(Exception e)when(e is ExternalException||e is DllNotFoundException||e is EntryPointNotFoundException||
            e is InvalidOperationException||e is ArgumentException||e is UnauthorizedAccessException||
            e is System.Security.SecurityException||e is OperationCanceledException){
            // Transient driver errors are handled like a disconnect.
        }finally{
            if(pad==reader){
                pad=null;
                retry=true;
                stoppedAt=Environment.TickCount;
            }
            reader.Cancel.Dispose();
        }
    }
    void Deactivate(object sender,EventArgs e)=>Clear();
    internal void Clear(){
        keyboard=0;
        var old=pad;
        pad=null;
        retry=false;
        old?.Cancel.Cancel();
    }
    public void Dispose(){
        if(disposed)return;
        disposed=true;
        player.Deactivated-=Deactivate;
        Clear();
    }
}
}
