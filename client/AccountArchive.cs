using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;

namespace Next {
internal sealed class AccountArchive {
    // v1: magic | salt | IV | AES-256-CBC payload | HMAC-SHA256 of all preceding bytes.
    static readonly byte[] Magic=Encoding.ASCII.GetBytes("SF3ACCT1");
    static readonly Encoding Utf=new UTF8Encoding(false,true);
    const int Iterations=600000;
    readonly string folder,keyFile,nickFile,idFile,prefsFile;
    internal AccountArchive(string root,int seat){
        if(seat<1||seat>9)throw new ArgumentOutOfRangeException();
        folder=root;
        keyFile=ProfileKeys.Key(root,seat);
        string dir=Path.Combine(root,"client");
        nickFile=Path.Combine(dir,"profile-"+seat+".txt");
        prefsFile=Path.ChangeExtension(nickFile,".prefs");
        idFile=Path.Combine(dir,"account-"+seat+".id");
    }
    static void Check(bool ok){if(!ok)throw new InvalidDataException();}
    static byte[] Read(string path,int max){
        var info=new FileInfo(path);
        Check(info.Exists&&info.Length<=max&&(info.Attributes&FileAttributes.ReparsePoint)==0);
        using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var r=new BinaryReader(f)){
            Check(f.Length<=max);
            var data=r.ReadBytes(max+1);Check(data.Length<=max);return data;
        }
    }
    static void AtomicWrite(string path,byte[] bytes,bool overwrite){
        var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            try{f.Write(bytes,0,bytes.Length);f.Flush(true);}catch{f.Dispose();File.Delete(tmp);throw;}
        }
        try{
            if(overwrite&&File.Exists(path)){
                Check((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0);
                File.Replace(tmp,path,null);
            }else File.Move(tmp,path);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    static byte[] RandomBytes(int count){
        var data=new byte[count];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(data);return data;
    }
    static byte[] Crypt(byte[] bytes,string password,bool encrypt){
        Check(!string.IsNullOrWhiteSpace(password)&&password.Length>=12&&password.Length<=256);
        if(!encrypt)Check(bytes.Length>=104&&bytes.Length<=1024&&(bytes.Length-88)%16==0&&Magic.SequenceEqual(bytes.Take(8)));
        var salt=encrypt?RandomBytes(32):bytes.Skip(8).Take(32).ToArray();
        using(var kdf=new Rfc2898DeriveBytes(password,salt,Iterations,HashAlgorithmName.SHA256))
        using(var aes=Aes.Create()){
            aes.Mode=CipherMode.CBC;aes.Padding=PaddingMode.PKCS7;
            var master=kdf.GetBytes(32);
            try{
                using(var expand=new HMACSHA256(master)){
                    aes.Key=expand.ComputeHash(Encoding.ASCII.GetBytes("SF3ACCT1 encryption"));
                    aes.IV=encrypt?RandomBytes(16):bytes.Skip(40).Take(16).ToArray();
                    using(var mac=new HMACSHA256(expand.ComputeHash(Encoding.ASCII.GetBytes("SF3ACCT1 authentication")))){
                        if(encrypt){
                            using(var enc=aes.CreateEncryptor()){
                                var raw=Magic.Concat(salt).Concat(aes.IV).Concat(enc.TransformFinalBlock(bytes,0,bytes.Length)).ToArray();
                                return raw.Concat(mac.ComputeHash(raw)).ToArray();
                            }
                        }
                        var expected=mac.ComputeHash(bytes,0,bytes.Length-32);
                        int mismatch=0;
                        for(int i=0;i<32;i++)mismatch|=expected[i]^bytes[bytes.Length-32+i];
                        Check(mismatch==0);
                        using(var dec=aes.CreateDecryptor())return dec.TransformFinalBlock(bytes,56,bytes.Length-88);
                    }
                }
            }finally{Array.Clear(master,0,master.Length);}
        }
    }
    static bool ValidId(string id)=>Regex.IsMatch(id,@"\A[a-f0-9]{16}\z");
    void CheckFolders(){
        foreach(var path in new[]{folder,Path.GetDirectoryName(keyFile),Path.GetDirectoryName(idFile)})
            if(Directory.Exists(path))Check((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0);
    }
    internal void Export(string path,string password){
        Check(path.EndsWith(".sf3account",StringComparison.OrdinalIgnoreCase));
        CheckFolders();
        string nick=Utf.GetString(Read(nickFile,128)).TrimStart('\uFEFF').Trim(),id=Utf.GetString(Read(idFile,16));
        Check(GameSetup.ValidNick(nick)&&ValidId(id));
        var prefs=File.Exists(prefsFile)?Read(prefsFile,512):new byte[0];
        var key=Read(keyFile,32);
        try{
            Check(key.Length==32);
            using(var buf=new MemoryStream()){
                var writer=new BinaryWriter(buf,Utf,true);
                writer.Write(key);writer.Write(id);writer.Write(nick);writer.Write(prefs.Length);writer.Write(prefs);writer.Flush();
                var plain=buf.ToArray();
                Array.Clear(buf.GetBuffer(),0,(int)buf.Length);
                try{AtomicWrite(path,Crypt(plain,password,true),false);}
                finally{Array.Clear(plain,0,plain.Length);}
            }
        }finally{Array.Clear(key,0,key.Length);}
    }
    internal sealed class OtherProfile:Exception{}
    internal string Restore(string path,string password){
        CheckFolders();
        byte[] plain=Crypt(Read(path,1024),password,false),key=null;
        try{
            using(var reader=new BinaryReader(new MemoryStream(plain),Utf)){
                key=reader.ReadBytes(32);var id=reader.ReadString();var nick=reader.ReadString();
                int n=reader.ReadInt32();
                Check(key.Length==32&&ValidId(id)&&GameSetup.ValidNick(nick)&&n>=0&&n<=512&&reader.BaseStream.Length-reader.BaseStream.Position==n);
                var prefs=reader.ReadBytes(n);
                bool same=File.Exists(idFile)&&Utf.GetString(Read(idFile,16))==id;
                if(File.Exists(idFile)&&!same)throw new OtherProfile();
                if(File.Exists(keyFile)){
                    var local=Read(keyFile,32);
                    try{if(!local.SequenceEqual(key))throw new OtherProfile();}
                    finally{Array.Clear(local,0,local.Length);}
                }
                Directory.CreateDirectory(Path.GetDirectoryName(keyFile));
                Directory.CreateDirectory(Path.GetDirectoryName(idFile));
                CheckFolders();
                // Commit the key last. A partial restore with a receipt never provisions a different identity.
                if(!same)AtomicWrite(idFile,Encoding.ASCII.GetBytes(id),false);
                if(n>0)AtomicWrite(prefsFile,prefs,true);
                AtomicWrite(nickFile,Utf.GetBytes(nick),true);
                if(!File.Exists(keyFile))AtomicWrite(keyFile,key,false);
                return nick;
            }
        }finally{Array.Clear(plain,0,plain.Length);if(key!=null)Array.Clear(key,0,key.Length);}
    }
}
}
