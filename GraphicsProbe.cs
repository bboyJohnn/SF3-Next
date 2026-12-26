using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Next {
// Probe only the selected FBNeo renderer. No window, swap chain, mode change or downloads.
internal static class GraphicsProbe {
    const uint System32Only=0x800; // LOAD_LIBRARY_SEARCH_SYSTEM32
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern IntPtr LoadLibraryExW(string path,IntPtr file,uint flags);
    [DllImport("kernel32.dll",CharSet=CharSet.Ansi,ExactSpelling=true)]
    static extern IntPtr GetProcAddress(IntPtr library,string function);
    [DllImport("kernel32.dll",ExactSpelling=true)]
    static extern bool FreeLibrary(IntPtr library);

    static bool Exports(string file,params string[] names){
        var module=LoadLibraryExW(Path.Combine(Environment.SystemDirectory,file),IntPtr.Zero,System32Only);
        if(module==IntPtr.Zero)return false;
        try{
            foreach(string name in names)if(GetProcAddress(module,name)==IntPtr.Zero)return false;
            return true;
        }finally{FreeLibrary(module);}
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("d3d9.dll",ExactSpelling=true)]
    static extern IntPtr Direct3DCreate9(uint sdkVersion);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("d3d11.dll",ExactSpelling=true)]
    static extern int D3D11CreateDevice(IntPtr adapter,uint driver,IntPtr software,uint flags,
        IntPtr levels,uint levelCount,uint sdkVersion,IntPtr device,out uint featureLevel,IntPtr context);

    static bool Device11(uint driver,uint flags){
        // The API's default feature levels match vid_d3d11.cpp (11_0 down to 9_1).
        // Request only the supported level. No returned device/context COM references.
        return D3D11CreateDevice(IntPtr.Zero,driver,IntPtr.Zero,flags,IntPtr.Zero,0,7,
            IntPtr.Zero,out uint level,IntPtr.Zero)>=0 && level>=0x9100;
    }

    internal static string Check(bool dx9){
        try{
            if(dx9){
                if(!Exports("D3DX9_43.dll","D3DXCreateBuffer","D3DXCreateTextureShader","D3DXCreateFontW"))
                    return "d3dx9";
                IntPtr api=Direct3DCreate9(32); // D3D_SDK_VERSION
                if(api==IntPtr.Zero)return "driver";
                Marshal.Release(api);
                return null;
            }
            bool compiler=false;
            foreach(string file in new[]{"d3dcompiler_47.dll","d3dcompiler_46.dll","d3dcompiler_43.dll"}){
                if(Exports(file,"D3DCompile","D3DReflect")){compiler=true;break;}
            }
            if(!compiler)return "compiler";
            // Like FBNeo, try hardware then WARP, with and without BGRA support.
            const uint Hardware=1,Warp=5,Bgra=0x20;
            foreach(uint driver in new[]{Hardware,Warp})
                if(Device11(driver,Bgra)||Device11(driver,0))return null;
            return "driver";
        }catch(Exception e)when(e is DllNotFoundException||e is EntryPointNotFoundException||e is BadImageFormatException){
            return dx9?"dx9":"dx11";
        }catch(Exception){return "unknown";}
    }
}
}
