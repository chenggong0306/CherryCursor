using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace CursorStudio
{
    internal static class Packs
    {
        const int MiB = 1024 * 1024, MaxZip = 160 * MiB, MaxFiles = 4096;
        const string Format = "CursorStudio/1";
        static readonly StringComparer IC = StringComparer.OrdinalIgnoreCase;
        static readonly Encoding Utf8 = new UTF8Encoding(false, true);

        // A zip entry and a local file share the same bounded reader. An imported
        // path is never appended to a real directory or extracted to disk.
        sealed class Part
        {
            internal string Name, Dir, Leaf, Ext;
            internal long Size;
            internal Func<Stream> Open;
            internal Part(string name, long size, Func<Stream> open)
            {
                Name=name.Replace('\\','/');
                int slash=Name.LastIndexOf('/')+1;
                Dir=Name.Substring(0,slash); Leaf=Name.Substring(slash);
                Ext=Path.GetExtension(Leaf).ToLowerInvariant();
                Size=size; Open=open;
            }
            internal bool IsCursor { get { return Ext==".cur" || Ext==".ani"; } }
            internal bool IsImage { get { return Ext==".png" || Ext==".gif" || Ext==".ico"; } }
            internal bool IsData { get { return IsCursor || IsImage || Ext==".cape" || Ext==".inf" || IC.Equals(Leaf,"scheme.json"); } }
            internal byte[] Read()
            {
                int max=Ext==".cape"?64*MiB:Ext==".inf"?MiB:Ext==".json"?65536:32*MiB;
                if(Size<1 || Size>max) throw new InvalidDataException("文件为空或过大，无法导入「"+Leaf+"」。");
                using(var input=Open()) {
                    var b=new byte[(int)Size];
                    for(int p=0;p<b.Length;) {
                        int n=input.Read(b,p,b.Length-p);
                        if(n<=0) throw new InvalidDataException("文件内容不完整。");
                        p+=n;
                    }
                    if(input.ReadByte()!=-1) throw new InvalidDataException("文件长度与目录记录不一致。");
                    return b;
                }
            }
        }

        static string Label(string name)
        {
            name=new string((name??"").Where(c=>!Char.IsControl(c)).Take(100).ToArray()).Trim();
            return name.Length==0 ? "导入的光标" : name;
        }
        static Part Local(FileInfo f,string name)
        {
            return new Part(name,f.Length,delegate { return f.OpenRead(); });
        }
        static void Walk(DirectoryInfo dir,string prefix,List<Part> parts,ref int left,int depth)
        {
            if(depth>6) return;
            foreach(var node in dir.EnumerateFileSystemInfos()) {
                if(--left<0) throw new InvalidDataException("文件夹内项目太多，请选择单独的光标主题目录。");
                if((node.Attributes&FileAttributes.ReparsePoint)!=0 || node.Name.StartsWith(".") || node.Name=="__MACOSX") continue;
                if(node is DirectoryInfo) Walk((DirectoryInfo)node,prefix+node.Name+"/",parts,ref left,depth+1);
                else {
                    var part=Local((FileInfo)node,prefix+node.Name);
                    if(part.IsData) parts.Add(part);
                }
            }
        }

        public static Theme Import(string path)
        {
            if(String.IsNullOrWhiteSpace(path)) throw new InvalidDataException("请先选择一个光标文件。");
            path=Path.GetFullPath(path);
            if(Directory.Exists(path)) return DirectoryPack(new DirectoryInfo(path),null);
            var file=new FileInfo(path);
            if(!file.Exists) throw new FileNotFoundException("未找到选择的文件。",path);
            var item=Local(file,file.Name);
            if(item.Ext==".zip") return Archive(file);
            if(item.Ext==".inf" || IC.Equals(item.Leaf,"scheme.json")) return DirectoryPack(file.Directory,item.Leaf);
            if(item.Ext==".cape") return ReadCape(item);
            if(!item.IsCursor && !item.IsImage) throw new InvalidDataException("支持 .cape、.zip、.inf、.cur、.ani、.png、.gif 和 .ico。");
            var theme=new Theme { Name=Label(Path.GetFileNameWithoutExtension(file.Name)), Origin="本地文件" };
            theme.Items[0]=Codec.Read(item.Read(),item.Ext);
            return theme;
        }
        static Theme ReadCape(Part item)
        {
            var theme=Cape.Read(item.Read());
            theme.Name=Label(theme.Name=="Mousecape"?Path.GetFileNameWithoutExtension(item.Leaf):theme.Name);
            theme.Origin="Mousecape";
            return theme;
        }
        static Theme DirectoryPack(DirectoryInfo dir,string requested)
        {
            int remaining=MaxFiles;
            var parts=new List<Part>();
            Walk(dir,"",parts,ref remaining,0);
            return ReadPack(parts,dir.Name,requested);
        }

        // The framework materialises the entire central directory on first use.
        // Bound the count and size first, including for highly compressible zips.
        static void CheckDirectory(Stream s)
        {
            if(s.Length<22 || s.Length>MaxZip) throw new InvalidDataException("ZIP 文件无效或超过 160 MB。");
            int n=(int)Math.Min(65557,s.Length);
            s.Position=s.Length-n;
            var b=new BinaryReader(s,Encoding.UTF8,true).ReadBytes(n);
            s.Position=0;
            for(int i=b.Length-22;i>=0;i--) {
                if(BitConverter.ToUInt32(b,i)!=0x06054b50U || i+22+BitConverter.ToUInt16(b,i+20)!=b.Length) continue;
                if(BitConverter.ToUInt16(b,i+10)>MaxFiles || BitConverter.ToUInt32(b,i+12)>2*MiB)
                    throw new InvalidDataException("ZIP 包含过多文件，请选择一个主题单独导入。");
                return;
            }
            throw new InvalidDataException("没有找到有效的 ZIP 目录。");
        }
        static Theme Archive(FileInfo file)
        {
            using(var stream=file.OpenRead()) {
                CheckDirectory(stream);
                // UTF-8 entries override this fallback, used by legacy Chinese zips.
                using(var zip=new ZipArchive(stream,ZipArchiveMode.Read,true,Encoding.GetEncoding(936))) {
                    if(zip.Entries.Count>MaxFiles) throw new InvalidDataException("ZIP 包含过多文件。");
                    var parts=new List<Part>();
                    long remaining=MaxZip;
                    foreach(var e in zip.Entries) {
                        if(e.Length<0 || e.Length>remaining) throw new InvalidDataException("ZIP 解压后超过 160 MB。");
                        remaining-=e.Length;
                        string name=e.FullName.Replace('\\','/');
                        if(name.Length==0 || name.EndsWith("/") || name.Length>1024 ||
                           name.IndexOf(':')>=0 || name.Any(Char.IsControl) ||
                           name.Split('/').Any(p=>p=="" || p==".." || p.StartsWith(".") || p=="__MACOSX")) continue;
                        var part=new Part(name,e.Length,e.Open);
                        if(part.IsData) parts.Add(part);
                    }
                    return ReadPack(parts,Path.GetFileNameWithoutExtension(file.Name),null);
                }
            }
        }

        static Theme ReadPack(List<Part> parts,string hint,string requested)
        {
            parts=parts.OrderBy(p=>p.Dir.Length).ThenBy(p=>p.Name,IC).ToList();
            Part selected=requested==null?null:parts.FirstOrDefault(p=>IC.Equals(p.Name,requested));
            if(requested!=null && selected==null) throw new InvalidDataException("未找到所选光标配置。");
            Part json=selected??parts.FirstOrDefault(p=>IC.Equals(p.Leaf,"scheme.json"));
            if(json!=null && json.Ext==".json") {
                var encoded=FromManifest(json,parts);
                if(encoded!=null) return encoded;
            }
            var inf=selected!=null && selected.Ext==".inf" ? selected :
                    parts.Where(p=>p.Ext==".inf").OrderByDescending(p=>IC.Equals(p.Leaf,"Install.inf")).FirstOrDefault();
            var cape=parts.Where(p=>p.Ext==".cape").OrderByDescending(p=>p.Leaf.Contains("主款")).FirstOrDefault();
            if(inf==null && cape!=null && !parts.Any(p=>p.IsCursor)) return ReadCape(cape);
            // Keep mapping references inside the selected pack. No INF section is
            // run and no external paths, executables, commands or URLs are opened.
            string scope=inf!=null ? inf.Dir : "";
            var choices=parts.Where(p=>p.Name.StartsWith(scope,StringComparison.OrdinalIgnoreCase) && p.IsCursor).ToList();
            if(choices.Count==0 && inf==null) choices=parts.Where(p=>p.IsImage).ToList();
            if(choices.Count==0) throw new InvalidDataException("没有在主题目录中找到可用的光标。");
            Part[] files=new Part[17];
            if(inf!=null) MapInf(inf,choices,files,ref hint);
            foreach(var p in choices) {
                int slot=Recognise(p.Leaf);
                if(slot>=0 && files[slot]==null && !files.Contains(p)) files[slot]=p;
            }
            if(choices.Count==1 && files.All(p=>p==null)) files[0]=choices[0];
            return Decode(files,hint,48,inf!=null?"Windows 方案":"本地导入");
        }

        static Theme Decode(Part[] files,string name,int size,string origin)
        {
            var theme=new Theme {Name=Label(name),Size=size,Origin=origin};
            long remaining=MaxZip, pixels=48L*MiB;
            var cache=new Dictionary<Part,Clip>();
            for(int i=0;i<files.Length;i++) {
                Part p=files[i];
                if(p==null) continue;
                Clip clip;
                if(!cache.TryGetValue(p,out clip)) {
                    if((remaining-=p.Size)<0) throw new InvalidDataException("整套光标超过 160 MB。");
                    clip=Codec.Read(p.Read(),p.Ext);
                    cache.Add(p,clip);
                }
                foreach(var frame in clip.Frames) {
                    pixels-=(long)frame.PixelWidth*frame.PixelHeight;
                    if(pixels<0) throw new InvalidDataException("整套光标的像素数过多。");
                }
                theme.Items[i]=clip.Copy();
            }
            if(theme.Count==0) throw new InvalidDataException("无法识别指针状态。请打开单个 .cur 或 .ani 文件，或选择带 Install.inf 的光标包。");
            return theme;
        }

        // Common Windows registry keys, filenames and Simplified Chinese labels.
        static readonly string[] Synonyms={
            "arrow pointer normal default normalpointer normalcursor normalarrow normalpoint larrow 正常选择 普通指针 默认指针 正常指针 箭头 默认 正常",
            "help helpsel question 帮助选择 帮助",
            "appstarting workinginbackground working background loading appstart appstrt 后台运行 后台工作 后台",
            "wait busy busywait 忙碌 等待 忙",
            "crosshair cross precision precisionselect 精确选择 精准选择 十字",
            "ibeam beam text textcursor textinput 文本选择 文字选择 文本",
            "nwpen pen handwriting pencil 手写 手写输入",
            "no notallowed unavailable forbidden disabled nodrop 禁止 不可用",
            "sizens ns vertical vertres vert verticalresize resizevertical 垂直调整 垂直调整大小 纵向调整",
            "sizewe we ew horizontal horzres hor horizontalresize resizehorizontal 水平调整 水平调整大小 横向调整",
            "sizenwse nwse diagonalresize1 diagonal1 diag1 dgn1 diagonalresizenwse nwseresize 对角调整1 对角调整一 沿对角线调整大小1 斜向调整1",
            "sizenesw nesw diagonalresize2 diagonal2 diag2 dgn2 diagonalresizenesw neswresize 对角调整2 对角调整二 沿对角线调整大小2 斜向调整2",
            "sizeall move all allscroll 移动 四向移动",
            "uparrow alternate alt up selectalternate 候选选择 备用选择 候选",
            "hand hand2 link pointerhand hyperlink pointinghand 链接选择 超链接选择 链接",
            "pin location map marker 位置选择 定位选择 位置",
            "person people user personselect 个人选择 人员选择 人物选择 人员"
        };
        static int Recognise(string leaf)
        {
            string key=Path.GetFileNameWithoutExtension(leaf).ToLowerInvariant();
            int num;
            if(Int32.TryParse(key,out num) && num>=1 && num<=17) return num-1;
            key=Regex.Replace(key,@"^\s*\d+[\s._\-]*|[\s._\-@]+(?:\d{2,3}(?:x\d{1,3}|x|px)?|[1-9]x|large|regular|small)$","");
            key=new string(key.Where(Char.IsLetterOrDigit).ToArray());
            foreach(string prefix in new[]{"aero","windows","cursor"}) if(key.StartsWith(prefix)) key=key.Substring(prefix.Length);
            if(key.EndsWith("select")) key=key.Substring(0,key.Length-6);
            if(key.EndsWith("cursor")) key=key.Substring(0,key.Length-6);
            for(int i=0;i<17;i++) if(Synonyms[i].Split(' ').Contains(key)) return i;
            return -1;
        }

        static string InfText(byte[] b)
        {
            if(b.Length>=2 && b[0]==255 && b[1]==254) return Encoding.Unicode.GetString(b,2,b.Length-2);
            if(b.Length>=2 && b[0]==254 && b[1]==255) return Encoding.BigEndianUnicode.GetString(b,2,b.Length-2);
            try { return Utf8.GetString(b).TrimStart('\uFEFF'); }
            catch (DecoderFallbackException) { return Encoding.GetEncoding(936).GetString(b); }
        }
        static string Unquote(string s) {return s.Trim().Trim('"').Trim();}
        static string Expand(string text, Dictionary<string,string> vars)
        {
            // Deliberately expand only the INF's own [Strings], never the process
            // environment. Limit both recursion and substitutions.
            for(int step=0;step<3;step++) {
                var sb=new StringBuilder(); int p=0,n=0;
                while(p<text.Length && n++<256) {
                    int i=text.IndexOf('%',p), j=i<0?-1:text.IndexOf('%',i+1);
                    if(j<0) break;
                    sb.Append(text,p,i-p);
                    string varValue;
                    if(vars.TryGetValue(text.Substring(i+1,j-i-1),out varValue)) sb.Append(varValue);
                    else sb.Append(text,i,j-i+1);
                    if(sb.Length>16384) return "";
                    p=j+1;
                }
                sb.Append(text,p,text.Length-p);
                if(sb.Length>16384) return "";
                string next=sb.ToString(); if(next==text) break; text=next;
            }
            return text;
        }

        static void MapInf(Part inf,List<Part> choices,Part[] slots,ref string hint)
        {
            string text=InfText(inf.Read()).Replace("\\\r\n","").Replace("\\\n","");
            var vars=new Dictionary<string,string>(IC);
            var schemes=new List<string>();
            bool strings=false;
            using(var reader=new StringReader(text)) {
                string raw;
                while((raw=reader.ReadLine())!=null) {
                    if(raw.Length>16384) continue;
                    string line=raw.Trim();
                    if(line.Length==0 || line[0]==';') continue;
                    if(line[0]=='[') { strings=line.StartsWith("[strings",StringComparison.OrdinalIgnoreCase); continue; }
                    int eq=line.IndexOf('=');
                    if(strings && eq>0 && vars.Count<2048) {
                        string val=line.Substring(eq+1).Trim();
                        int cut=val.IndexOf(';');
                        if(cut>=0 && (!val.StartsWith("\"") || val.IndexOf('"',1)<cut)) val=val.Substring(0,cut);
                        vars[Unquote(line.Substring(0,eq))]=Unquote(val);
                    } else if(schemes.Count<32 && line.StartsWith("HK",StringComparison.OrdinalIgnoreCase) &&
                       line.IndexOf(@"Cursors\Schemes",StringComparison.OrdinalIgnoreCase)>=0) schemes.Add(line);
                }
            }
            var byName=new Dictionary<string,Part>(IC);
            foreach(var p in choices) if(!byName.ContainsKey(p.Leaf)) byName.Add(p.Leaf,p);
            int best=0;
            foreach(string source in schemes) {
                var fields=source.Split(new[]{','},5);
                if(fields.Length!=5) continue;
                string[] names=Unquote(Expand(fields[4],vars)).Split(',');
                var mapped=new Part[17];
                for(int i=0;i<names.Length && i<17;i++) {
                    string full=Unquote(names[i]).Replace('\\','/');
                    string leaf=Unquote(full.Substring(full.LastIndexOf('/')+1));
                    byName.TryGetValue(leaf,out mapped[i]);
                }
                int score=mapped.Count(v=>v!=null);
                if(score<=best) continue;
                best=score; Array.Copy(mapped,slots,17);
                string caption=Unquote(Expand(fields[2],vars));
                if(caption.Length!=0 && !caption.Contains("%")) hint=caption;
            }
        }

        static JavaScriptSerializer Json() { return new JavaScriptSerializer {MaxJsonLength=65536,RecursionLimit=8}; }
        // Automatic startup reads just the adjacent export, never a recursive import
        // of the user's working directory or a fallback to loosely matched images.
        internal static Theme Bundled(string directory)
        {
            var manifest=new FileInfo(Path.Combine(directory,"scheme.json"));
            if(!manifest.Exists) return null;
            var cursors=new DirectoryInfo(Path.Combine(directory,"Cursors"));
            if(!cursors.Exists || (manifest.Attributes&FileAttributes.ReparsePoint)!=0 ||
               (cursors.Attributes&FileAttributes.ReparsePoint)!=0)
                throw new InvalidDataException("请保留同一目录下的 scheme.json 和 Cursors 文件夹。");
            var parts=new List<Part>();
            int left=MaxFiles;
            foreach(var file in cursors.EnumerateFiles()) {
                if(--left<0) throw new InvalidDataException("Cursors 目录内的文件过多。");
                if((file.Attributes&FileAttributes.ReparsePoint)!=0) continue;
                if(IC.Equals(file.Extension,".cur") || IC.Equals(file.Extension,".ani"))
                    parts.Add(Local(file,"Cursors/"+file.Name));
            }
            var theme=FromManifest(Local(manifest,manifest.Name),parts,true);
            if(theme==null) throw new InvalidDataException("无法识别随包主题的 scheme.json。");
            return theme;
        }
        static Theme FromManifest(Part manifest,List<Part> parts,bool bundled=false)
        {
            var bytes=manifest.Read();
            var obj=Json().DeserializeObject(Utf8.GetString(bytes).TrimStart('\uFEFF')) as Dictionary<string,object>;
            object val;
            if(obj==null || !obj.TryGetValue("format",out val) || (val as string)!=Format) return null;
            string title=obj.TryGetValue("name",out val)?val as string:null;
            var names=obj.TryGetValue("files",out val)?val as object[]:null;
            int size=obj.TryGetValue("size",out val) && val is int?(int)val:48;
            if(names==null || names.Length!=17 || size<24 || size>128)
                throw new InvalidDataException("光标包内的 scheme.json 不完整。");
            var files=new Part[17];
            for(int i=0;i<17;i++) {
                if(names[i]==null) continue;
                string rel=(names[i] as string??"").Replace('\\','/');
                var matches=parts.Where(p=>p.IsCursor && IC.Equals(p.Name,manifest.Dir+rel)).ToList();
                if(matches.Count!=1) throw new InvalidDataException("光标包缺少唯一的「"+Slots.Names[i]+"」文件。");
                files[i]=matches[0];
            }
            var theme=Decode(files,title,size,bundled?"随包主题":"光标包");
            if(bundled) {
                // Keep a stable identity when the folder is moved. Studio verifies
                // the applied cursor bytes too, in case the artwork was updated.
                using(var hash=SHA256.Create())
                    theme.Id="pack-"+BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","");
                theme.BuiltIn=true; // edit a copy, never change the shipped files
            }
            return theme;
        }

        static void Write(ZipArchive z,string entry,byte[] data)
        {
            using(var writer=z.CreateEntry(entry,CompressionLevel.Optimal).Open()) writer.Write(data,0,data.Length);
        }
        public static void Export(Theme theme,string path)
        {
            if(theme==null || theme.Count==0) throw new InvalidDataException("请先为主题添加至少一个光标。");
            string target=Path.GetFullPath(path);
            string temporary=Path.Combine(Path.GetDirectoryName(target),"cursor-"+Guid.NewGuid().ToString("N")+".tmp");
            try {
                using(var output=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var zip=new ZipArchive(output,ZipArchiveMode.Create)) {
                    var files=new string[17];
                    for(int i=0;i<17;i++) {
                        Clip clip=theme.Items[i]; if(clip==null) continue;
                        files[i]="Cursors/"+Slots.Keys[i]+(clip.IsMovie?".ani":".cur");
                        Write(zip,files[i],theme.EncodeSlot(clip));
                    }
                    var manifest=new {format=Format,name=Label(theme.Name),size=theme.Size,files=files};
                    Write(zip,"scheme.json",Utf8.GetBytes(Json().Serialize(manifest)));
                }
                if(File.Exists(target)) File.Replace(temporary,target,null);
                else File.Move(temporary,target);
            } finally { if(File.Exists(temporary)) File.Delete(temporary); }
        }
    }
}
