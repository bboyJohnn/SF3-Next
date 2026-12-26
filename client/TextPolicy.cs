using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Next {
// Apply only to player-authored text. Session IDs, invite codes and replay data never pass through here.
internal static class TextPolicy {
    const string Latin="acekopxybhtm03@1";
    const string Cyrillic="асекорхувнтмозяи"; // mixed-script lookalikes
    static readonly Regex Terms=ReadRules();
    static readonly Regex Letters=new Regex("[а-яёіa-z0-9@$]+",RegexOptions.CultureInvariant);
    static readonly Regex Marks=new Regex(@"[\p{Mn}\p{Me}\p{Cf}]");
    static readonly Regex Runs=new Regex(@"(.)\1+");
    static Regex ReadRules(){
        using(var reader=new StreamReader(typeof(TextPolicy).Assembly.GetManifestResourceStream("moderation.txt"),Encoding.UTF8)){
            var entries=reader.ReadToEnd().Split('\n').Select(x=>x.Trim()).Where(x=>x.Length>0&&!x.StartsWith("#"));
            return new Regex(string.Join("|",entries),RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
        }
    }
    static string Map(string word,string from,string to){
        var b=new StringBuilder(word.Length);
        foreach(var c in word){int i=from.IndexOf(c);b.Append(i<0?c:to[i]);}
        return b.ToString();
    }
    static readonly char[] Digits="0123456789".ToCharArray();
    static bool Match(string word){
        if(word.Length<3)return false;
        string stripped=word.Trim(Digits);
        if(stripped.Length>=3&&stripped!=word&&Terms.IsMatch(stripped))return true;
        if(Terms.IsMatch(word))return true;
        var reduced=Runs.Replace(word,"$1");
        return reduced!=word&&Terms.IsMatch(reduced);
    }
    static bool Check(string token){
        if(token.Length<3||token.Trim(Digits).Length==0)return false;
        return Match(token)||Match(Map(token,Latin,Cyrillic))||
            Match(Map(token,"асекорхуівнтм013457@$","acekopxyibhtmoieastas"));
    }
    internal static bool Blocked(string input){
        if(string.IsNullOrEmpty(input))return false;
        if(input.Length>512)return true;
        try{
            var value=Marks.Replace(input.Normalize(NormalizationForm.FormKC).ToLowerInvariant(),"");
            var tokens=Letters.Matches(value);
            for(int i=0;i<tokens.Count;i++){
                string part=tokens[i].Value;
                if(Check(part))return true;
                // Reassemble short chunks split by punctuation or spaces. Do not join normal words.
                for(int j=i+1;j<tokens.Count&&j<i+10&&part.Length<=12;j++){
                    var prev=tokens[j-1];var next=tokens[j];
                    if(prev.Length>3||next.Length>4||next.Index-prev.Index-prev.Length>4)break;
                    part+=next.Value;
                    if(Check(part))return true;
                }
            }
        }catch(ArgumentException){return true;}catch(RegexMatchTimeoutException){return true;}
        return false;
    }
}
}
