using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Next {
internal static class NetworkLink {
    // Same IPv4 destination as net/src/lobby.rs. Look up a local route only.
    // No sockets, DNS, interface names, Wi-Fi network names or traffic probes.
    static readonly uint LobbyAddress=BitConverter.ToUInt32(new byte[]{5,178,110,76},0);
    const ushort IPv4=2;
    const string Wifi="wifi",Cable="cable";

    // Blittable x64 Windows SDK netioapi.h layouts. Leave unrelated fields opaque.
    [StructLayout(LayoutKind.Explicit,Size=1352)]
    struct Adapter { // MIB_IF_ROW2
        [FieldOffset(8)] public uint Index;
        [FieldOffset(1128)] public uint Type;
        [FieldOffset(1140)] public uint Medium;
        [FieldOffset(1152)] public byte Flags;
        [FieldOffset(1156)] public uint State;
        [FieldOffset(1164)] public uint Media;
    }
    [StructLayout(LayoutKind.Explicit,Size=168)]
    struct IpAdapter { // MIB_IPINTERFACE_ROW
        [FieldOffset(0)] public ushort Family;
        [FieldOffset(16)] public uint Index;
        [FieldOffset(148)] public uint Metric;
        [FieldOffset(156)] public byte Connected;
        [FieldOffset(166)] public byte DisableDefaultRoutes;
    }
    [StructLayout(LayoutKind.Explicit,Size=104)]
    struct Route { // MIB_IPFORWARD_ROW2
        [FieldOffset(8)] public uint Index;
        [FieldOffset(40)] public byte Prefix;
        [FieldOffset(76)] public uint Lifetime;
        [FieldOffset(84)] public uint Metric;
        [FieldOffset(92)] public byte Loopback;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Layer { // MIB_IFSTACK_ROW
        public uint Upper,Lower;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport("iphlpapi.dll")]
    static extern uint GetBestInterface(uint address,out uint index);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport("iphlpapi.dll")]
    static extern uint GetIfEntry2(ref Adapter row);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport("iphlpapi.dll")]
    static extern uint GetIpInterfaceEntry(ref IpAdapter row);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport("iphlpapi.dll")]
    static extern uint GetIpForwardTable2(ushort family,out IntPtr table);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport("iphlpapi.dll")]
    static extern uint GetIfStackTable(out IntPtr table);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32),DllImport("iphlpapi.dll")]
    static extern void FreeMibTable(IntPtr table);

    static T[] Rows<T>(IntPtr table,int offset) where T:struct {
        if(table==IntPtr.Zero)return Array.Empty<T>();
        try {
            int length=Marshal.ReadInt32(table),stride=Marshal.SizeOf<T>();
            if(length<0||length>65536)return Array.Empty<T>();
            var result=new T[length];
            for(int i=0;i<length;++i)
                result[i]=Marshal.PtrToStructure<T>(IntPtr.Add(table,offset+i*stride));
            return result;
        }finally{FreeMibTable(table);}
    }
    static Adapter Read(uint index){
        var a=new Adapter{Index=index};
        return GetIfEntry2(ref a)==0?a:default(Adapter);
    }
    static IpAdapter ReadIp(uint index){
        var a=new IpAdapter{Family=IPv4,Index=index};
        return GetIpInterfaceEntry(ref a)==0?a:default(IpAdapter);
    }
    // null means a software layer. Empty means the link cannot be identified.
    static string Kind(Adapter a){
        const byte Hardware=1,Filter=2,Inactive=8|16|32|64,Endpoint=128;
        if(a.State!=1||a.Media==2||(a.Flags&Inactive)!=0||a.Type==24)return "";
        if((a.Flags&(Hardware|Filter|Endpoint))!=Hardware||a.Type==131)return null;
        // IANA ifType 71 is 802.11. Older drivers can expose Wi-Fi as
        // Ethernet, so check the NDIS physical medium before accepting cable.
        if(a.Type==71||a.Medium==1||a.Medium==9)return Wifi;
        if(a.Type==6&&(a.Medium==0||a.Medium==14))return Cable;
        return "";
    }
    static string LowerLink(uint root,Layer[] layers,Func<uint,Adapter> read){
        var seen=new HashSet<uint>{root};
        var pending=new Queue<uint>();
        pending.Enqueue(root);
        string found=null;
        while(pending.Count!=0){
            uint index=pending.Dequeue();
            foreach(var layer in layers){
                if(layer.Upper!=index||layer.Lower==0||!seen.Add(layer.Lower))continue;
                var a=read(layer.Lower);
                if(a.State!=1||a.Media==2)continue;
                string type=Kind(a);
                if(type==null)pending.Enqueue(layer.Lower);
                else if(found!=null&&type!=found)return "";
                else found=type;
            }
        }
        return found;
    }
    // A VPN may not expose its lower layer. Rank only usable physical
    // IPv4 default routes, with the combined route and interface metric.
    static string BestDefault(Route[] routes,Func<uint,Adapter> read,Func<uint,IpAdapter> ip){
        ulong best=ulong.MaxValue;
        string found="";
        foreach(var route in routes){
            if(route.Index==0||route.Prefix!=0||route.Loopback!=0||route.Lifetime==0)continue;
            var a=read(route.Index);
            if(a.State!=1||a.Media==2||a.Type==24)continue;
            string type=Kind(a);
            if(type==null)continue;
            var info=ip(route.Index);
            if(info.Connected==0||info.DisableDefaultRoutes!=0)continue;
            ulong cost=(ulong)route.Metric+info.Metric;
            if(cost<best){best=cost;found=type;}
            else if(cost==best&&type!=found)found="";
        }
        return found;
    }
    internal static string Current(){
        if(IntPtr.Size!=8||Environment.OSVersion.Platform!=PlatformID.Win32NT)return "";
        try {
            if(GetBestInterface(LobbyAddress,out uint index)!=0||index==0)return "";
            string direct=Kind(Read(index));
            if(direct!=null)return direct;
            if(GetIfStackTable(out IntPtr stack)==0){
                string physical=LowerLink(index,Rows<Layer>(stack,4),Read);
                if(physical!=null)return physical;
            }
            return GetIpForwardTable2(IPv4,out IntPtr routes)==0?
                BestDefault(Rows<Route>(routes,8),Read,ReadIp):"";
        }catch(Exception){
            // A restricted network API must never prevent a lobby sign-in.
            return "";
        }
    }

    internal static void SelfTest(){
        void Check(string actual,string expected){
            if(actual!=expected)throw new InvalidOperationException("Network link classification");
        }
        var wifi=new Adapter{Type=71,Medium=9,Flags=5,State=1,Media=1};
        var cable=new Adapter{Type=6,Medium=14,Flags=5,State=1,Media=1};
        var vpn=new Adapter{Type=6,Medium=14,State=1,Media=1};
        var down=cable;down.Media=2;
        Check(Kind(wifi),Wifi);Check(Kind(cable),Cable);Check(Kind(vpn),null);Check(Kind(down),"");
        var legacy=cable;legacy.Medium=1;Check(Kind(legacy),Wifi);
        var unsupported=cable;unsupported.Medium=10;Check(Kind(unsupported),"");
        var loop=cable;loop.Type=24;Check(Kind(loop),"");
        Adapter AdapterAt(uint i)=>i==1?wifi:i==2?cable:i==3?down:vpn;
        var chain=new[]{new Layer{Upper=4,Lower=5},new Layer{Upper=5,Lower=4},new Layer{Upper=5,Lower=1}};
        Check(LowerLink(4,chain,AdapterAt),Wifi);
        Check(LowerLink(4,new[]{new Layer{Upper=4,Lower=1},new Layer{Upper=4,Lower=2}},AdapterAt),"");
        Check(LowerLink(4,Array.Empty<Layer>(),AdapterAt),null);
        IpAdapter IpAt(uint i)=>new IpAdapter{Connected=1,Metric=i==1?20u:5u};
        Route Via(uint i,uint cost)=>new Route{Index=i,Metric=cost,Lifetime=1};
        Check(BestDefault(new[]{Via(4,0),Via(3,0)},AdapterAt,IpAt),"");
        Check(BestDefault(new[]{Via(4,0),Via(3,0),Via(1,1),Via(2,1)},AdapterAt,IpAt),Cable);
        Check(BestDefault(new[]{Via(2,25),Via(1,2)},AdapterAt,IpAt),Wifi);
        Check(BestDefault(new[]{Via(2,16),Via(1,1)},AdapterAt,IpAt),"");
        var other=Via(2,1);other.Prefix=32;
        Check(BestDefault(new[]{other,Via(1,1)},AdapterAt,IpAt),Wifi);
    }
}
}

