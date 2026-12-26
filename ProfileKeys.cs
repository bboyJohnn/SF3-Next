using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Next {
internal static class ProfileKeys {
    const string Legacy="relay-test";
    internal static string Folder(string root)=>Path.Combine(root,"profiles");
    internal static string Key(string root,int seat)=>Path.Combine(Folder(root),FileName(seat));
    static string FileName(int seat){
        if(seat<1||seat>9)throw new ArgumentOutOfRangeException(nameof(seat));
        return "p"+seat+".key";
    }
    static string LockName(string prefix,string path){
        using(var hash=SHA256.Create())
            return @"Local\"+prefix+BitConverter.ToString(hash.ComputeHash(
                Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToUpperInvariant()))).Replace("-","");
    }
    // Preserve the mutex identity used through 0.9.59, even after moving the files.
    internal static string Slot(string root,int seat)=>
        LockName("SF3NextLobbyAccount_",Path.Combine(root,Legacy,FileName(seat)));

    internal sealed class Conflict:IOException{
        internal readonly int Seat;
        internal Conflict(int seat):base("Different keys for profile "+seat){Seat=seat;}
    }
    internal sealed class Busy:IOException{}
    internal sealed class InvalidKey:IOException{
        internal readonly int Seat;
        internal InvalidKey(int seat):base("Invalid key for profile "+seat){Seat=seat;}
    }
    // File.Exists hides access errors. Only absence is safe to treat as a new profile.
    static bool Present(string path,bool directory){
        FileAttributes attrs;
        try{attrs=File.GetAttributes(path);}
        catch(FileNotFoundException){return false;}
        catch(DirectoryNotFoundException){return false;}
        if((attrs&FileAttributes.ReparsePoint)!=0 || ((attrs&FileAttributes.Directory)!=0)!=directory)
            throw new IOException("Unexpected profile path type.");
        return true;
    }
    static Mutex Acquire(string name,int milliseconds){
        var m=new Mutex(false,name);
        try{
            try{if(!m.WaitOne(milliseconds))throw new Busy();}
            catch(AbandonedMutexException){} // Recover an interrupted migration on the next launch.
            return m;
        }catch{m.Dispose();throw;}
    }
    static void Release(Mutex mutex){
        try{mutex.ReleaseMutex();}finally{mutex.Dispose();}
    }
    static bool SameKey(FileStream from,FileStream to,int seat){
        if(from.Length!=32||to.Length!=32)throw new InvalidKey(seat);
        int diff=0;
        for(int i=0;i<32;i++)diff|=from.ReadByte()^to.ReadByte();
        return diff==0;
    }
    // Only the nine issued filenames are ours. The old directory may hold unrelated data.
    static void Transfer(string root,int seat,bool commit){
        string from=Path.Combine(root,Legacy,FileName(seat)),to=Key(root,seat);
        if(!Present(from,false))throw new IOException("Profile changed during migration.");
        using(var source=new FileStream(from,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
            if(source.Length!=32)throw new InvalidKey(seat);
            if(Present(to,false)){
                using(var existing=File.OpenRead(to)){
                    if(!SameKey(source,existing,seat))throw new Conflict(seat);
                    // The destination is locked against modification until the duplicate is gone.
                    if(commit)File.Delete(from);
                }
            }else if(commit){
                // Same-volume rename, no overwrite. No plaintext temporary copy is needed.
                File.Move(from,to);
            }
        }
    }
    internal static void Migrate(string root){
        string old=Path.Combine(root,Legacy),dest=Folder(root);
        var gate=Acquire(LockName("SF3NextProfileMigration_",root),5000);
        var seats=new List<Mutex>();
        try{
            if(!Present(root,true))return;
            Present(dest,true);
            if(!Present(old,true))return;
            var pending=new List<int>();
            for(int n=1;n<=9;n++){
                if(!Present(Path.Combine(old,FileName(n)),false))continue;
                seats.Add(Acquire(Slot(root,n),0));
                pending.Add(n);
            }
            // Check every collision before moving even the first key. If interrupted
            // during commit, the next run sees and finishes only the remaining files.
            foreach(int n in pending)Transfer(root,n,false);
            if(pending.Count>0){
                Directory.CreateDirectory(dest);
                if(!Present(dest,true)||!Present(old,true))throw new IOException("Profile directory changed.");
                foreach(int n in pending)Transfer(root,n,true);
            }
            // Never recurse through the old folder. Nonempty or read-only is harmless.
            try{Directory.Delete(old,false);}
            catch(IOException){}catch(UnauthorizedAccessException){}
        }finally{
            foreach(var seat in seats)Release(seat);
            Release(gate);
        }
    }
}
}
