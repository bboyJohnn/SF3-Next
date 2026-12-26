using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Next {
internal sealed class GamepadNav : IDisposable {
    readonly Window owner;
    readonly Func<bool> enabled;
    readonly Action<string> send;
    readonly IntPtr handle;
    readonly DispatcherTimer gate=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(70)};
    readonly Stopwatch clock=Stopwatch.StartNew();
    CancellationTokenSource worker;
    Controller[] devices;
    long retryAt;
    int epoch;
    bool disposed;

    internal GamepadNav(Window owner,Func<bool> enabled,Action<string> send){
        this.owner=owner;this.enabled=enabled;this.send=send;
        handle=new WindowInteropHelper(owner).Handle;
        Controllers.NavigationActive=true;
        owner.Deactivated+=Deactivate;
        gate.Tick+=Refresh;
        gate.Start();
        Refresh(null,EventArgs.Empty);
    }
    void Deactivate(object sender,EventArgs e)=>Stop();
    bool Ready()=>!disposed&&owner.IsActive&&enabled();
    static bool Same(Controller[] a,Controller[] b){
        if(ReferenceEquals(a,b))return true;
        if(a==null||a.Length!=b.Length)return false;
        for(int i=0;i<a.Length;i++)if(!a[i].Same(b[i]))return false;
        return true;
    }
    void Refresh(object sender,EventArgs e){
        // WPF only checks eligibility and an immutable device snapshot.
        // Leave the worker dormant while no controller is attached.
        var next=Controllers.NavigationPads;
        if(next.Length==0||!Ready()){Stop();return;}
        if(worker!=null&&epoch==Controllers.BindingEpoch&&Same(devices,next))return;
        Stop();
        if(clock.ElapsedMilliseconds<retryAt)return;
        devices=next;epoch=Controllers.BindingEpoch;
        worker=new CancellationTokenSource();
        Read(next,worker);
    }
    async void Read(Controller[] pads,CancellationTokenSource source){
        var token=source.Token;
        int posted=0;
        var state=new Commands(pads);
        try{
            await Task.Run(()=>Controllers.Poll(pads,handle,token,keys=>{
                long now=clock.ElapsedMilliseconds;
                string command=state.Sample(keys,now);
                if(command==null||token.IsCancellationRequested||Interlocked.Exchange(ref posted,1)!=0)return;
                owner.Dispatcher.BeginInvoke(new Action(()=>{
                    try{
                        if(worker!=source||disposed)return;
                        if(epoch!=Controllers.BindingEpoch||!Ready()){Stop();return;}
                        if(clock.ElapsedMilliseconds-now<300)send(command);
                        if(worker==source&&(epoch!=Controllers.BindingEpoch||!Ready()))Stop();
                    }finally{Interlocked.Exchange(ref posted,0);}
                }));
            },true));
        }catch(Exception e)when(e is ExternalException||e is DllNotFoundException||e is EntryPointNotFoundException||
            e is InvalidOperationException||e is ArgumentException||e is UnauthorizedAccessException||e is OperationCanceledException){
            // A focus change, removal or a temporarily busy DirectInput
            // device may invalidate acquisition. Retry after the next scan.
        }finally{
            if(worker==source){worker=null;retryAt=clock.ElapsedMilliseconds+650;}
            source.Dispose();
        }
    }
    void Stop(){
        var old=worker;worker=null;
        old?.Cancel();
    }
    public void Dispose(){
        if(disposed)return;
        disposed=true;
        gate.Stop();gate.Tick-=Refresh;
        owner.Deactivated-=Deactivate;
        Controllers.NavigationActive=false;
        Stop();
    }

    // Only the left stick and first hat move focus. Digital buttons are
    // edge-triggered and a held direction repeats after an initial delay.
    // Reacquiring a pad always requires release of already held controls.
    internal sealed class Commands {
        const int Up=1,Down=2,Left=4,Right=8,Directions=15;
        const int Confirm=16,Back=32,Prev=64,Next=128,Start=256;
        readonly bool[] xbox=new bool[Controllers.Limit];
        int held,suppressed,repeating;
        long repeatAt;
        bool first=true;
        internal Commands(Controller[] pads){
            foreach(var p in pads)xbox[p.Slot]=p.Xbox;
        }
        int Decode(int key){
            switch(key&255){
                case 0:case 16:return Left;
                case 1:case 17:return Right;
                case 2:case 18:return Up;
                case 3:case 19:return Down;
                case 128:return Confirm;
                case 129:return Back;
                case 132:return Prev;
                case 133:return Next;
                case 135:return Start;
                case 137:return xbox[(key>>8)&15]?0:Start; // B10 on DirectInput, RS on Xbox
                default:return 0;
            }
        }
        internal string Sample(List<int> keys,long now){
            int mask=0;
            foreach(int key in keys)mask|=Decode(key);
            if(first){first=false;suppressed=mask;return null;}
            suppressed&=mask;mask&=~suppressed;
            int pressed=mask&~held;held=mask;
            if((mask&~Directions)!=0){
                repeating=0;suppressed|=mask&Directions;
                if((pressed&Back)!=0)return "Back";
                if((pressed&Confirm)!=0)return "Confirm";
                if((pressed&Start)!=0)return "Start";
                if((pressed&Prev)!=0)return "Prev";
                if((pressed&Next)!=0)return "Next";
                return null;
            }
            if((mask&(Up|Down))==(Up|Down))mask&=~(Up|Down);
            if((mask&(Left|Right))==(Left|Right))mask&=~(Left|Right);
            if(mask==0){repeating=0;return null;}
            if((mask&repeating)!=0){
                if(now<repeatAt)return null;
                repeatAt=now+105;
            }else{
                // A diagonal produces one motion, not two menu actions.
                repeating=mask&-mask;
                repeatAt=now+350;
            }
            switch(repeating){
                case Up:return "Up";case Down:return "Down";
                case Left:return "Left";default:return "Right";
            }
        }
    }
}
}

