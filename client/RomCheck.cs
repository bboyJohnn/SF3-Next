using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Next {
internal static class RomCheck {
    const string Parent="sfiii3.zip", Child="sfiii3nr1.zip";
    const int SimmSize=0x200000, BiosSize=0x80000;
    sealed class Chip {
        internal readonly string Name,Hash;
        internal readonly int Size;
        internal readonly uint Crc;
        internal Chip(string name,int size,uint crc,string hash){
            Name=name;Size=size;Crc=crc;Hash=hash;
        }
    }

    // FBNeo d_cps3.cpp: sfiii3 (990608) and sfiii3nr1 (Japan 990512 No CD).
    // Only the BIOS and SIMM bank 1 differ. Hash the bytes FBNeo will load,
    // independent of ZIP order, timestamps, comments and compression level.
    static readonly Chip[] Common={
        new Chip("sfiii3-simm2.0",SimmSize,0x06eb969e,"5a455dce710c18598fadedaa9e36afeb9d3e5652e3c728002e7ac92bb0444666"),
        new Chip("sfiii3-simm2.1",SimmSize,0xe7039f82,"dc72edaaead3890a3ff151cf4c410fdfd762a390aaa74534997f7229e42b5fe6"),
        new Chip("sfiii3-simm2.2",SimmSize,0x645c96f7,"6245479198ad86b81ac4527dc41ddab4e1d9babc8f27a8c51ed8aa9d7b83cf69"),
        new Chip("sfiii3-simm2.3",SimmSize,0x610efab1,"11870a05704ba753bcca8a16cbe1c0a093d7df6958f97b3bd2b76fc3151bb21f"),
        new Chip("sfiii3-simm3.0",SimmSize,0x7baa1f79,"14ab2e1936243f863fd5aab349b121fbfaac19f594201ab296df5bc7aa8efc0d"),
        new Chip("sfiii3-simm3.1",SimmSize,0x234bf8fe,"aed31467e0511d740b99e91a5c6ce0bb8dfd6531435f7cda994ed424648725df"),
        new Chip("sfiii3-simm3.2",SimmSize,0xd9ebc308,"a5af4b2366aafb265ad9dedd3bf827c29775b8b130cb64ce5f15ae1d0f2266fc"),
        new Chip("sfiii3-simm3.3",SimmSize,0x293cba77,"2c7accec2107e03818227c964f0b41e166ffa5875cb11d03b21cfa8b865540ba"),
        new Chip("sfiii3-simm3.4",SimmSize,0x6055e747,"c23266771ef0582fa3b020d474d1dd9d15ebf30e41c7d6401f79ac6f0af92426"),
        new Chip("sfiii3-simm3.5",SimmSize,0x499aa6fc,"6b2c13100d3fbc3fed540dc432bc90b83a104b8ee9e99b39f9159b654b8df753"),
        new Chip("sfiii3-simm3.6",SimmSize,0x6c13879e,"f2312e2e5380d1ea277d1c8adf3613038445f1ad5869edb25b13b407a0d14326"),
        new Chip("sfiii3-simm3.7",SimmSize,0xcf4f8ede,"d8f53a3bd5f0747f21d8939c8e4dd13bcfe17a6a98f34c4c566b596e5bf4bcde"),
        new Chip("sfiii3-simm4.0",SimmSize,0x091fd5ba,"267e7d28b6f627fdb7f6d373f48734c0b2eb7ae6564f13cba6ee69c451a637bc"),
        new Chip("sfiii3-simm4.1",SimmSize,0x0bca8917,"69095028b4ac773f6e4bb802bf1a75269612fedae692809dd63a9eb739c39a0f"),
        new Chip("sfiii3-simm4.2",SimmSize,0xa0fd578b,"7b9444c66ab6313a2383c2b76f335606c0427db3b3b33cd9dd2cf94c51a07c1e"),
        new Chip("sfiii3-simm4.3",SimmSize,0x4bf8c699,"a4eaef9aa75427f81113f4e5245bd75a7e0300f009e8ae5482afaeeface697e7"),
        new Chip("sfiii3-simm4.4",SimmSize,0x137b8785,"c32ef99e8d61611936c654a21978fb7796f83af6b6df9374fb0fa10bb6b67ce8"),
        new Chip("sfiii3-simm4.5",SimmSize,0x4fb70671,"5bd079cd815b884e2cfaa7e3ee84b10af49fef528bf7cc211d04035b779814da"),
        new Chip("sfiii3-simm4.6",SimmSize,0x832374a4,"1ac9151ea461927f873d80fb16fc93fc533fee2fc1956929efefb583dd239e6b"),
        new Chip("sfiii3-simm4.7",SimmSize,0x1c88576d,"d32f3dca369b1a6324ec5e2690d35e5236d38b79b74159e97cd7b4a07475cafd"),
        new Chip("sfiii3-simm5.0",SimmSize,0xc67d9190,"fe1a18b18904c54d016306f2b7dada0f7e6f3903447c3f72ce688cf0b02b7e57"),
        new Chip("sfiii3-simm5.1",SimmSize,0x6cb79868,"23364fb2d36a1dd706c916ae504ffdb619a97333867d6924e8aa48a51d1b12f7"),
        new Chip("sfiii3-simm5.2",SimmSize,0xdf69930e,"c39a2ec900ba629eeeee7fd9de84fc1d22b0200bcd3b12260a46459155f5e496"),
        new Chip("sfiii3-simm5.3",SimmSize,0x333754e0,"f45326de248ef336cf47124735aaf038b3d3e249b8126c4b21d42b96dfb6f58d"),
        new Chip("sfiii3-simm5.4",SimmSize,0x78f6d417,"dc9f96201592acf0be89d068b517a8b1b517a4205dc8d7d5b08259fd9b8e31c9"),
        new Chip("sfiii3-simm5.5",SimmSize,0x8ccad9b1,"3e314ba60d0f012dfb786d4e933c90d1ed11d5e007f4e48ed3b0f35bb4db2e58"),
        new Chip("sfiii3-simm5.6",SimmSize,0x85de59e5,"347252f51c7b2a87e138a790ee3f50006cda67cf447de8da0731e9ae05d8d6a4"),
        new Chip("sfiii3-simm5.7",SimmSize,0xee7e29b3,"ddd145b6065640f7d2ca1849eae619b067025e796e50106930199a78c4fd8034"),
        new Chip("sfiii3-simm6.0",SimmSize,0x8da69042,"15d700f0c5d4f97fd420817d521dd9406fb6bf09429584c1933d6194a41d6c05"),
        new Chip("sfiii3-simm6.1",SimmSize,0x1c8c7ac4,"b27c6c640e3eb2c800020a5a7ad2955c66498508edbc1ad4670d7106741cad55"),
        new Chip("sfiii3-simm6.2",SimmSize,0xa671341d,"e14c90b139393a33eb8f8da4f2ce7986ff41116da42b2e53c4717f095585de45"),
        new Chip("sfiii3-simm6.3",SimmSize,0x1a990249,"00d086b34b3de81756762864b449a3725b4ccaaaa4624757e5b21e800eaff067"),
        new Chip("sfiii3-simm6.4",SimmSize,0x20cb39ac,"842c1761516b3df112b0a94591f5e022d6b9270f8f5f5a826f45789907f7536c"),
        new Chip("sfiii3-simm6.5",SimmSize,0x5f844b2f,"4299100ecca9c54b4e295057c1bb938d2dedf7403e1b2a2faab06395c64df94b"),
        new Chip("sfiii3-simm6.6",SimmSize,0x450e8d28,"5281a3cbb34bc8bc67698cd769c6933346a1e72cb92a2312d1c701d3baed5908"),
        new Chip("sfiii3-simm6.7",SimmSize,0xcc5f4187,"c25c58b126078f0ab94eec296b599024807004767feeae4610deca34b7082f79"),
    };
    static readonly Chip[] ParentOnly={
        new Chip("sfiii3_euro.29f400.u2",BiosSize,0x30bbf293,"17a2364368d57f816f1c04b984df88b44e02225201dc5c8478964319585a3d3f"),
        new Chip("sfiii3-simm1.0",SimmSize,0x11dfd3cd,"2cc58dcfd13d60b38a2f45b86afd2aff6ed83ac8138f54742f2a382669b01016"),
        new Chip("sfiii3-simm1.1",SimmSize,0xc50585e6,"01c72b4475a884d300b716d79f882e2a47c7eaf89c45d0c4e0e31fce9055b33f"),
        new Chip("sfiii3-simm1.2",SimmSize,0x8e011d9b,"0f912cccf42803a19d86e64b51ff8329cf1eb200620833f76e155c0a81a2d25c"),
        new Chip("sfiii3-simm1.3",SimmSize,0xdca8d92f,"fe01877ecd013b710b4d9f14e788039fbb0be246eaaea059b59b37601cff4309"),
    };
    static readonly Chip[] ChildOnly={
        new Chip("sfiii3_japan_nocd.29f400.u2",BiosSize,0x1edc6366,"e67ef9e2ca216fd6a3f1956c367a418f931aedce918f8f393f9cb3fc8f2a11de"),
        new Chip("sfiii3-simm1.0",SimmSize,0x66e66235,"0ddcfaa946a4c22c141980a137aa495d3accfe93e9e2893448a602a139b3715e"),
        new Chip("sfiii3-simm1.1",SimmSize,0x186e8c5f,"7c0395585e77411d1dca6b60184df75631a34cf13d8bff25ba99d1354d5eb053"),
        new Chip("sfiii3-simm1.2",SimmSize,0xbce18cab,"30b5e727c071f3fff2a93fb61c518f447257cb9dea8e5ec1cf96f612c6ecedb0"),
        new Chip("sfiii3-simm1.3",SimmSize,0x129dc2c9,"d9597fdc7baea1571cd3332d2b29e73da000e2995cbd753a113b62399bfdc900"),
    };

    internal static string Validate(string folder){
        if(string.IsNullOrWhiteSpace(folder)||!Directory.Exists(folder)||!Path.IsPathRooted(folder))return "folder";
        // Keep both files open read-only together until all entries have passed.
        string archive=Parent;
        try{
            using(var parent=Open(folder,Parent)){
                archive=Child;
                using(var child=Open(folder,Child))
                using(var hash=new SHA256CryptoServiceProvider()){
                    byte[] data=new byte[SimmSize];
                    var error=ValidateFiles(child,ChildOnly,false,data,hash);
                    if(error!=null)return Child+":"+error;
                    archive=Parent;
                    error=ValidateFiles(parent,ParentOnly,true,data,hash);
                    return error==null?null:Parent+":"+error;
                }
            }
        }catch(FileNotFoundException){return archive+":missing";}
         catch(DirectoryNotFoundException){return "folder";}
         catch(InvalidDataException){return archive+":corrupt";}
         catch(EndOfStreamException){return archive+":corrupt";}
         catch(UnauthorizedAccessException){return archive+":access";}
         catch(System.Security.SecurityException){return archive+":access";}
         catch(CryptographicException){return archive+":access";}
         catch(NotSupportedException){return archive+":corrupt";}
         catch(ArgumentException){return archive+":corrupt";}
         catch(IOException){return archive+":access";}
    }
    static FileStream Open(string folder,string name){
        return new FileStream(Path.Combine(folder,name),FileMode.Open,FileAccess.Read,FileShare.Read,65536);
    }

    // ZipArchive in .NET Framework does not expose the CRCs used by FBNeo
    // when it selects ROMs. Check the directory before allocating ZIP objects.
    // These small sets use one standard (non-ZIP64) directory on one disk.
    static string ReadDirectory(FileStream file,Dictionary<string,Chip> allowed,HashSet<string> seen){
        if(file.Length<22)return "corrupt";
        if(file.Length>96L*1024*1024)return "unexpected";
        using(var reader=new BinaryReader(file,Encoding.ASCII,true)){
            int length=(int)Math.Min(file.Length,65535+22);
            file.Position=file.Length-length;
            byte[] tail=reader.ReadBytes(length);
            int i=tail.Length-22;
            while(i>=0&&BitConverter.ToUInt32(tail,i)!=0x06054b50)i--;
            if(i<0||i+22+BitConverter.ToUInt16(tail,i+20)!=tail.Length)return "corrupt";
            int count=BitConverter.ToUInt16(tail,i+10);
            long start=BitConverter.ToUInt32(tail,i+16),end=file.Length-length+i;
            if(BitConverter.ToUInt32(tail,i+4)!=0||count!=BitConverter.ToUInt16(tail,i+8)||
               start+BitConverter.ToUInt32(tail,i+12)!=end)return "corrupt";
            if(count>64||end-start>1024*1024)return "unexpected";
            file.Position=start;
            long first=start;
            for(int n=0;n<count;n++){
                if(file.Position+46>end||reader.ReadUInt32()!=0x02014b50)return "corrupt";
                file.Position+=4;
                int flags=reader.ReadUInt16(),method=reader.ReadUInt16();
                file.Position+=4;
                uint crc=reader.ReadUInt32(),packed=reader.ReadUInt32(),size=reader.ReadUInt32();
                int nameLength=reader.ReadUInt16(),extra=reader.ReadUInt16(),comment=reader.ReadUInt16();
                if(reader.ReadUInt16()!=0||(flags&~0x080e)!=0||(method!=0&&method!=8))return "corrupt";
                file.Position+=6;
                long offset=reader.ReadUInt32();
                first=Math.Min(first,offset);
                if(nameLength<1||nameLength>64)return "unexpected";
                string name=Encoding.ASCII.GetString(reader.ReadBytes(nameLength));
                if(!seen.Add(name))return "duplicate";
                Chip chip;
                if(!allowed.TryGetValue(name,out chip))return "unexpected";
                if(size!=chip.Size||crc!=chip.Crc)return "version";
                if(packed==0||packed>chip.Size+65536||(method==0&&packed!=size))return "corrupt";
                long next=file.Position+extra+comment;
                if(next>end||offset+30+nameLength+packed>start)return "corrupt";
                file.Position=offset;
                if(reader.ReadUInt32()!=0x04034b50)return "corrupt";
                file.Position+=2;
                if(reader.ReadUInt16()!=flags||reader.ReadUInt16()!=method)return "corrupt";
                file.Position+=4;
                uint localCrc=reader.ReadUInt32(),localPacked=reader.ReadUInt32(),localSize=reader.ReadUInt32();
                bool streaming=(flags&8)!=0;
                if((localCrc!=crc&&!(streaming&&localCrc==0))||
                   (localPacked!=packed&&!(streaming&&localPacked==0))||
                   (localSize!=size&&!(streaming&&localSize==0)))return "corrupt";
                if(reader.ReadUInt16()!=nameLength)return "corrupt";
                int localExtra=reader.ReadUInt16();
                if(file.Position+nameLength+localExtra+packed>start||
                   Encoding.ASCII.GetString(reader.ReadBytes(nameLength))!=name)return "corrupt";
                file.Position=next;
            }
            if(file.Position!=end||first!=0)return "corrupt";
        }
        return null;
    }

    static string ValidateFiles(FileStream file,Chip[] specific,bool parent,byte[] buffer,HashAlgorithm hash){
        var allowed=new Dictionary<string,Chip>(StringComparer.OrdinalIgnoreCase);
        foreach(var c in Common)allowed.Add(c.Name,c);
        foreach(var c in specific)allowed.Add(c.Name,c);
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var error=ReadDirectory(file,allowed,seen);
        if(error!=null)return error;
        foreach(var c in specific)if(!seen.Contains(c.Name))return "version";
        if(parent&&seen.Count!=allowed.Count)return "version";
        file.Position=0;
        using(var zip=new ZipArchive(file,ZipArchiveMode.Read,true)){
            if(zip.Entries.Count!=seen.Count)return "corrupt";
            foreach(var entry in zip.Entries){
                if(!seen.Remove(entry.FullName))return "corrupt";
                Chip c=allowed[entry.FullName];
                if(entry.Length!=c.Size)return "version";
                using(var stream=entry.Open()){
                    int pos=0;
                    while(pos<c.Size){
                        int got=stream.Read(buffer,pos,c.Size-pos);
                        if(got==0)return "corrupt";
                        pos+=got;
                    }
                    if(stream.ReadByte()!=-1)return "corrupt";
                }
                string actual=BitConverter.ToString(hash.ComputeHash(buffer,0,c.Size)).Replace("-","");
                if(!string.Equals(actual,c.Hash,StringComparison.OrdinalIgnoreCase))return "corrupt";
            }
        }
        return null;
    }
}
}
