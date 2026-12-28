using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Collections.Generic;

namespace Next {
internal static class Lang {
    // The catalog contains only UI strings. Player names, chat, user data and wire values never enter it.
    internal static string FilePath=>Path.Combine(Session.Local,"client","language.txt");
    internal static readonly Dictionary<string,string> Names=new Dictionary<string,string>{
        {"ru","Русский"},{"en","English"},{"es","Español"},{"pt","Português (Brasil)"},
        {"fr","Français"},{"de","Deutsch"},{"it","Italiano"},{"uk","Українська"},{"pl","Polski"},
        {"tr","Türkçe"},{"id","Bahasa Indonesia"},{"ja","日本語"},{"ko","한국어"},{"zh","简体中文"},
        {"ar","العربية"},{"hi","हिन्दी"},{"th","ไทย"},{"vi","Tiếng Việt"}
    };
    // Only catalog-generated labels carry a source key. Matching by text would
    // also translate a nick, a message or the name of a custom controller preset.
    sealed class Key {
        internal readonly string Source;
        internal readonly int Part;
        internal Key(string source,int part=-1){Source=source;Part=part;}
    }
    static readonly ConditionalWeakTable<string,Key> Keys=new ConditionalWeakTable<string,Key>();
    sealed class Catalog {
        internal readonly string Code;
        internal readonly Dictionary<string,string> Text=new Dictionary<string,string>(StringComparer.Ordinal);
        internal Catalog(string code){
            Code=code;
            // Russian uses the source column. Reading both modes from the same
            // key set also gives Russian labels their own distinct references.
            using(var file=typeof(Lang).Assembly.GetManifestResourceStream("language."+(code=="ru"?"en":code))){
                if(file==null&&code=="ru")return;
                if(file==null)throw new InvalidDataException("Missing language "+code);
                using(var reader=new StreamReader(file,Encoding.UTF8)){
                    string line;
                    while((line=reader.ReadLine())!=null){
                        int tab=line.IndexOf('\t');
                        if(tab<=0||tab>=line.Length-1)continue;
                        var source=line.Substring(0,tab).Replace("\\n","\n");
                        var translated=code=="ru"?source:line.Substring(tab+1).Replace("\\n","\n");
                        Text.Add(source,translated);
                        Keys.Add(translated,new Key(source));
                    }
                }
            }
        }
    }
    static volatile Catalog current;
    internal static string Code=>current.Code;
    // Older builds never wrote language.txt when the player kept Russian.
    // Empty directories are also created by the component check on a new PC.
    static bool HasExistingProfile(){
        string root=Session.Local,config=Path.Combine(root,"client");
        if(File.Exists(Path.Combine(config,"rom-directory.txt")))return true;
        for(int i=1;i<=9;i++){
            if(File.Exists(Path.Combine(config,"profile-"+i+".txt"))||
               File.Exists(Path.Combine(config,"account-"+i+".id"))||
               File.Exists(Path.Combine(root,"profiles","p"+i+".key"))||
               File.Exists(Path.Combine(root,"relay-test","p"+i+".key")))return true;
        }
        return false;
    }
    static bool hasPreference;
    static Lang(){
        var args=Environment.GetCommandLineArgs();
        string value=null;
        if(Array.IndexOf(args,"--preview")>=0)value=Environment.GetEnvironmentVariable("SF3_PREVIEW_LANG");
        else if(typeof(Lang).Assembly.GetManifestResourceInfo("language.en")!=null&&!Array.Exists(args,a=>a.StartsWith("--test-",StringComparison.Ordinal))){
            try{if(File.Exists(FilePath)&&new FileInfo(FilePath).Length<80)value=File.ReadAllText(FilePath).Trim();}
            catch(IOException){}catch(UnauthorizedAccessException){}
            hasPreference=value!=null&&Names.ContainsKey(value);
            if(!hasPreference)value=HasExistingProfile()?"ru":"en";
        }
        current=new Catalog(value!=null&&Names.ContainsKey(value)?value:"ru");
    }
    // Persist the initial choice before a key or a nickname can count as a legacy profile.
    internal static void EnsurePreference(){
        if(!hasPreference)Change(Code,true);
    }
    internal static void Change(string code,bool save){
        if(!Names.ContainsKey(code)||(code==Code&&(!save||hasPreference)))return;
        var next=code==Code?current:new Catalog(code);
        if(save){
            string temp=FilePath+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(temp,code);
                if(File.Exists(FilePath))File.Replace(temp,FilePath,null);
                else File.Move(temp,FilePath);
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
        hasPreference=save;
        current=next;
    }
    internal static string Get(string original){
        if(string.IsNullOrEmpty(original))return original;
        string key=original.Trim(' ','\t');
        if(!current.Text.TryGetValue(key,out var text))return original;
        if(key.Length==original.Length)return text;
        int from=original.IndexOf(key,StringComparison.Ordinal);
        string padded=original.Substring(0,from)+text+original.Substring(from+key.Length);
        Keys.Add(padded,new Key(original));
        return padded;
    }
    internal static string[] Choices(string list){
        var items=list.Split('|');
        if(items.Length>1&&Keys.TryGetValue(list,out var key)){
            for(int i=0;i<items.Length;i++)
                if(items[i].Length!=0)Keys.Add(items[i],new Key(key.Source,i));
        }
        return items;
    }
    internal static bool IsLabel(string label)=>label!=null&&Keys.TryGetValue(label,out _);
    internal static string Refresh(string label){
        if(string.IsNullOrEmpty(label)||!Keys.TryGetValue(label,out var key))return label;
        var value=Get(key.Source);
        if(key.Part<0)return value;
        var options=Choices(value);
        return key.Part<options.Length?options[key.Part]:label;
    }
}
}