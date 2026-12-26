using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Next {
// Button numbers, dead zone, hat order and hybrid-driver slot numbering
// follow this build's FBNeo inp_dinput.cpp and inp_xinput.cpp.
internal sealed class Controller {
    internal readonly int Slot;
    internal readonly string Name;
    internal readonly Guid Instance;
    internal bool Xbox=>Instance==Guid.Empty;
    internal int Code(int sub)=>0x4000|(Slot<<8)|sub;
    // DirectInput gives us a per-device GUID, independent of FBNeo's pad order.
    // XInput does not pair its slots with HID instances when several pads are
    // present. Do not guess which GUID belongs to which user in that case.
    internal readonly string DeviceKey;
    internal Controller(int index,string name,Guid instance,Guid xboxIdentity=default(Guid)){
        Slot=index;Name=name;Instance=instance;
        DeviceKey=!Xbox?"d:"+instance.ToString("N"):
            xboxIdentity!=Guid.Empty?"x:"+xboxIdentity.ToString("N"):"slot:"+index+":"+name;
    }
    internal bool Same(Controller other)=>other!=null&&Slot==other.Slot&&DeviceKey==other.DeviceKey&&Name==other.Name;
}

internal static class Controllers {
    internal const int Limit=16;
    static readonly int[] masks={0x1000,0x2000,0x4000,0x8000,0x100,0x200,32,16,64,128,4,8,1,2};
    [StructLayout(LayoutKind.Sequential)]
    internal struct XboxState {
        internal uint Packet;
        internal ushort Buttons;
        internal byte LT,RT;
        internal short LX,LY,RX,RY;
    }
    static void Axis(List<int> keys,int offset,int value) {
        if(value < -16384)keys.Add(offset);
        if(value > 16384)keys.Add(offset+1);
    }
    internal static void Decode(Controller pad,XboxState state,List<int> keys){
        int n=pad.Code(0);
        for(int i=0;i<masks.Length;i++)if((state.Buttons&masks[i])!=0)
            keys.Add(n+(i<10?128+i:16+i-10));
        if(state.LT>30)keys.Add(n+9);
        if(state.RT>30)keys.Add(n+11);
        Axis(keys,n,state.LX);Axis(keys,n+2,-state.LY);Axis(keys,n+4,state.RX);Axis(keys,n+6,-state.RY);
    }
    internal static void Decode(Controller pad,byte[] state,int axisMask,List<int> keys){
        int n=pad.Code(0);
        for(int i=0;i<128;i++)if((state[48+i]&128)!=0)keys.Add(n+128+i);
        for(int i=0;i<4;i++){
            int hat=BitConverter.ToInt32(state,32+i*4),code=n+16+i*4;
            if(hat<0||hat>=36000)continue;
            if(hat>=22500&&hat<=31500)keys.Add(code);
            if(hat>=4500&&hat<=13500)keys.Add(code+1);
            if(hat>=31500||hat<=4500)keys.Add(code+2);
            if(hat>=13500&&hat<=22500)keys.Add(code+3);
        }
        for(int i=0;i<8;i++)if((axisMask&(1<<i))!=0)Axis(keys,n+2*i,BitConverter.ToInt32(state,i*4));
    }
    internal sealed class Edges {
        readonly HashSet<int> held=new HashSet<int>();
        bool ready;
        internal int Next(List<int> keys){
            int code=ready?keys.FirstOrDefault(k=>!held.Contains(k)):0;
            held.Clear();held.UnionWith(keys);ready=true;
            return code;
        }
    }

    [DllImport("xinput1_4.dll",EntryPoint="XInputGetState")]
    static extern uint GetXboxState(uint slot,out XboxState state);
    [DllImport("xinput9_1_0.dll",EntryPoint="XInputGetState")]
    static extern uint GetLegacyState(uint slot,out XboxState state);
    static bool ReadXbox(int slot,out XboxState state){
        try{return GetXboxState((uint)slot,out state)==0;}
        catch(DllNotFoundException){return GetLegacyState((uint)slot,out state)==0;}
    }

    // FBNeo's XInput driver reserves slots 1–4 and removes IG_ HID products
    // from DirectInput enumeration to avoid listing one pad twice.
    [StructLayout(LayoutKind.Sequential)]
    struct RawDevice { internal IntPtr Handle; internal uint Type; }
    [DllImport("user32.dll")]
    static extern int GetRawInputDeviceList([Out] RawDevice[] devices,ref uint count,int size);
    [DllImport("user32.dll",EntryPoint="GetRawInputDeviceInfoW",CharSet=CharSet.Unicode)]
    static extern int RawName(IntPtr id,uint kind,StringBuilder name,ref uint len);
    [DllImport("user32.dll",EntryPoint="GetRawInputDeviceInfoW")]
    static extern int RawProduct(IntPtr id,uint kind,[In,Out] uint[] info,ref uint len);
    static HashSet<uint> XboxProducts(){
        var products=new HashSet<uint>();
        uint count=0;int size=Marshal.SizeOf(typeof(RawDevice));
        if(GetRawInputDeviceList(null,ref count,size)!=0||count==0||count>4096)return products;
        var devices=new RawDevice[count];
        int total=GetRawInputDeviceList(devices,ref count,size);
        for(int i=0;i<total;i++){
            if(devices[i].Type!=2)continue;
            var name=new StringBuilder(256);uint length=256;
            if(RawName(devices[i].Handle,0x20000007,name,ref length)<0||
                name.ToString().IndexOf("IG_",StringComparison.OrdinalIgnoreCase)<0)continue;
            var info=new uint[8];info[0]=length=32;
            if(RawProduct(devices[i].Handle,0x2000000b,info,ref length)>=0)
                products.Add((info[2]&0xffff)|(info[3]<<16));
        }
        return products;
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    internal struct Device {
        internal uint Size;
        internal Guid Instance,Product;
        internal uint Type;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] internal string Display;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] internal string Model;
        internal Guid ForceFeedback;
        internal ushort Page,Usage;
        internal uint ProductId=>BitConverter.ToUInt32(Product.ToByteArray(),0);
        internal string Name=>string.IsNullOrWhiteSpace(Display)?Model:Display;
    }
    internal static Controller[] Combine(List<Device> devices,List<int> xbox,HashSet<uint> products){
        var pads=new List<Controller>();
        int slot=0;
        if(xbox!=null){
            var matches=devices.Where(d=>products.Contains(d.ProductId)).ToArray();
            var names=matches.Select(d=>d.Name).Distinct().ToArray();
            var identity=matches.Length==1&&xbox.Count==1?matches[0].Instance:Guid.Empty;
            foreach(int i in xbox)pads.Add(new Controller(i,names.Length==1?names[0]:"XInput",Guid.Empty,identity));
            slot=4;
        }
        foreach(var device in devices){
            if(slot>=Limit)break;
            if(xbox==null||!products.Contains(device.ProductId))pads.Add(new Controller(slot++,device.Name,device.Instance));
        }
        return pads.ToArray();
    }
    // The existing hot-plug monitor does the only hardware enumeration.
    // Publish a second view for navigation, never changing FBNeo slot IDs.
    internal static volatile bool NavigationActive=false;
    static volatile Controller[] navPads=new Controller[0];
    internal static Controller[] NavigationPads=>navPads;
    internal static int BindingEpoch{get;private set;}
    internal static void StartBinding(){unchecked{BindingEpoch++;}}
    internal static Controller[] Scan(bool hybrid){
        bool navigation=NavigationActive;
        var devices=new List<Device>();
        // EnumDevices is a COM method, but LPDIENUMDEVICESCALLBACKW is a
        // native function pointer. Passing a delegate as a COM interface
        // crashes on the first controller. The device record is read-only
        // and belongs to DirectInput only for the duration of this call.
        int size=Marshal.SizeOf(typeof(Device));
        Enumerate callback=(record,context)=>{
            if(record!=IntPtr.Zero&&Marshal.ReadInt32(record)>=size)
                devices.Add(Marshal.PtrToStructure<Device>(record));
            return devices.Count<32?1:0;
        };
        var input=Open();
        try{
            int rc=input.EnumDevices(4,Marshal.GetFunctionPointerForDelegate(callback),IntPtr.Zero,1);
            Marshal.ThrowExceptionForHR(rc);
        }finally{
            GC.KeepAlive(callback);
            Marshal.ReleaseComObject(input);
        }
        var direct=hybrid?null:Combine(devices,null,null);
        if(!hybrid&&!navigation)return direct;
        Controller[] combined;
        try{
            var xbox=new List<int>();
            for(int i=0;i<4;i++)if(ReadXbox(i,out _))xbox.Add(i);
            // With DirectInput selected and no active XInput slots, use the
            // existing list, including older unpaired IG_ devices.
            combined=!hybrid&&xbox.Count==0?direct:Combine(devices,xbox,XboxProducts());
        }catch(Exception e)when(!hybrid&&(e is DllNotFoundException||e is EntryPointNotFoundException||e is ExternalException)){
            // Preserve a working DirectInput configuration on older systems.
            combined=direct;
        }
        if(navigation)navPads=combined;
        return hybrid?combined:direct;
    }

    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr GetModuleHandle(string name);
    [DllImport("dinput8.dll")]
    static extern int DirectInput8Create(IntPtr module,int version,ref Guid iid,out IDirectInput input,IntPtr outer);
    static IDirectInput Open(){
        Guid iid=typeof(IDirectInput).GUID;
        int hr=DirectInput8Create(GetModuleHandle(null),0x800,ref iid,out var input,IntPtr.Zero);
        Marshal.ThrowExceptionForHR(hr);
        return input;
    }
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int Enumerate(IntPtr device,IntPtr context);
    [ComImport,Guid("BF798031-483A-4DA2-AA99-5D64ED369700"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDirectInput {
        [PreserveSig] int CreateDevice(ref Guid instance,out IJoystick device,IntPtr outer);
        [PreserveSig] int EnumDevices(int type,IntPtr callback,IntPtr context,int flags);
    }
    // Keep the native IDirectInputDevice8W vtable order from dinput.h.
    [ComImport,Guid("54D41081-DC15-4833-A41B-748F73A38179"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IJoystick {
        void GetCapabilities();void EnumObjects();void GetProperty();
        [PreserveSig] int SetProperty(IntPtr id,ref AxisRange range);
        [PreserveSig] int Acquire();
        [PreserveSig] int Unacquire();
        // IDirectInputDevice8W takes LPVOID, not a COM SAFEARRAY. The device
        // writes exactly cbData bytes into storage owned by the caller.
        [PreserveSig] int GetDeviceState(int size,IntPtr data);
        void GetDeviceData();
        [PreserveSig] int SetDataFormat(ref DataFormat format);
        void SetEventNotification();
        [PreserveSig] int SetCooperativeLevel(IntPtr window,int flags);
        void GetObjectInfo();void GetDeviceInfo();void RunControlPanel();void Initialize();
        void CreateEffect();void EnumEffects();void GetEffectInfo();void GetForceFeedbackState();
        void SendForceFeedbackCommand();void EnumCreatedEffectObjects();void Escape();
        [PreserveSig] int Poll();
    }
    [StructLayout(LayoutKind.Sequential)]
    struct AxisRange { internal int Size,HeaderSize,Offset,How,Min,Max; }
    [StructLayout(LayoutKind.Sequential)]
    struct DataFormat { internal int Size,ElementSize,Flags,Length,Count;internal IntPtr Elements; }
    [StructLayout(LayoutKind.Sequential)]
    struct Element { internal IntPtr Id; internal int Offset; internal uint Type,Flags; }
    const int DataSize=176; // DIJOYSTATE2 prefix: eight axes, four hats, 128 buttons.
    static bool Configure(IJoystick stick){
        int[] guids={0xe0,0xe1,0xe2,0xf4,0xf5,0xe3,0xe4,0xe4,0xf2,0xf2,0xf2,0xf2};
        int width=Marshal.SizeOf(typeof(Element));
        var fmt=new DataFormat{Size=Marshal.SizeOf(typeof(DataFormat)),ElementSize=width,Flags=1,Length=DataSize,Count=140};
        fmt.Elements=Marshal.AllocHGlobal(width*fmt.Count+16*guids.Length);
        try{
            for(int i=0;i<fmt.Count;i++){
                var obj=new Element{Offset=i<12?4*i:48+i-12,Type=0x80ffff00u|(i<8?3u:i<12?16u:12u)};
                if(i<12){
                    obj.Id=fmt.Elements+width*fmt.Count+16*i;
                    Guid guid=new Guid("a36d02"+guids[i].ToString("x2")+"-c9f3-11cf-bfc7-444553540000");
                    Marshal.StructureToPtr(guid,obj.Id,false);
                }
                Marshal.StructureToPtr(obj,fmt.Elements+i*width,false);
            }
            return stick.SetDataFormat(ref fmt)>=0;
        }finally{Marshal.FreeHGlobal(fmt.Elements);}
    }
    sealed class Stick:IDisposable {
        internal IJoystick Device;
        internal Controller Pad;
        int axes;
        readonly byte[] state=new byte[DataSize];
        IntPtr buffer;
        internal bool Setup(IntPtr window){
            if(!Configure(Device)||Device.SetCooperativeLevel(window,6)<0)return false; // Foreground, non-exclusive.
            var range=new AxisRange{Size=24,HeaderSize=16,How=1,Min=-32768,Max=32767};
            for(int i=0;i<8;i++){
                range.Offset=i*4;
                if(Device.SetProperty(new IntPtr(4),ref range)>=0)axes|=1<<i;
            }
            if(Device.Acquire()<0)return false;
            buffer=Marshal.AllocHGlobal(DataSize);
            Marshal.Copy(state,0,buffer,DataSize);
            return true;
        }
        internal bool Read(List<int> keys){
            Device.Poll();
            if(Device.GetDeviceState(DataSize,buffer)<0)return false;
            Marshal.Copy(buffer,state,0,DataSize);
            Decode(Pad,state,axes,keys);return true;
        }
        public void Dispose(){
            if(Device==null)return;
            try{Device.Unacquire();}
            finally{
                if(buffer!=IntPtr.Zero){Marshal.FreeHGlobal(buffer);buffer=IntPtr.Zero;}
                Marshal.ReleaseComObject(Device);
                Device=null;
            }
        }
    }

    // Called on a worker only while the user is assigning a button. No
    // keyboard hooks or exclusive access. Ignore buttons held at startup.
    internal static void Listen(Controller[] pads,IntPtr window,CancellationToken cancel,Action<int> press){
        var edges=new Edges();
        Poll(pads,window,cancel,keys=>{
            int button=edges.Next(keys);if(button!=0)press(button);
        },false);
    }

    // One foreground, nonexclusive acquisition per device. All COM objects
    // are created, polled and released on the same worker, never on WPF.
    internal static void Poll(Controller[] pads,IntPtr window,CancellationToken cancel,Action<List<int>> frame,bool navigation){
        var direct=new List<Stick>();var xbox=pads.Where(p=>p.Xbox).ToArray();
        IDirectInput input=null;
        try{
            foreach(var pad in pads.Where(p=>!p.Xbox)){
                if(cancel.IsCancellationRequested)return;
                if(input==null)input=Open();
                Guid id=pad.Instance;
                if(input.CreateDevice(ref id,out var device,IntPtr.Zero)<0)continue;
                var stick=new Stick{Device=device,Pad=pad};
                direct.Add(stick);
                if(!stick.Setup(window)){direct.Remove(stick);stick.Dispose();}
            }
            var down=new List<int>();
            while(!cancel.IsCancellationRequested&&(xbox.Length>0||direct.Count>0)){
                down.Clear();
                bool lost=false;
                foreach(var pad in xbox){
                    if(ReadXbox(pad.Slot,out var state))Decode(pad,state,down);
                    else lost=true;
                }
                foreach(var stick in direct)if(!stick.Read(down))lost=true;
                if(lost&&navigation)break;
                frame(down);
                if(cancel.WaitHandle.WaitOne(navigation?16:22))break;
            }
        }finally{
            foreach(var stick in direct)stick.Dispose();
            if(input!=null)Marshal.ReleaseComObject(input);
        }
    }
}
}
