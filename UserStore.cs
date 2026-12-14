using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CursorStudio
{
    // Each custom theme is independent. The original unscaled BGRA pixels,
    // per-frame millisecond delays and normalized click positions are lossless.
    internal static class UserStore
    {
        const string Extension = ".cstheme";
        const int MaxPixels = 16*1024*1024, MaxFrames = 1024, MaxFile = 66*1024*1024;
        const int Magic = 0x01545343, End = 0x21444e45;
        const int Header = 4 + 32 + 32; // magic/version, ASCII ID, SHA256 of compressed body
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false,true);
        static void Check(bool ok)
        {
            if (!ok) throw new InvalidDataException("自定义主题格式无效或文件已损坏。");
        }
        static bool ValidId(string id)
        {
            Guid guid;
            return id!=null && Guid.TryParseExact(id,"N",out guid) && guid.ToString("N")==id;
        }
        static string UserFile(string folder, Theme theme)
        {
            if (theme==null || theme.BuiltIn || !ValidId(theme.Id))
                throw new InvalidOperationException("只能修改本程序创建的自定义主题。");
            return Path.Combine(Path.GetFullPath(folder),theme.Id+Extension);
        }
        static void Local(string path)
        {
            if ((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("主题存储目录和文件不能使用链接。");
        }
        static void Validate(string name,int size)
        {
            Check(!String.IsNullOrWhiteSpace(name) && name.Length<=256 && !name.Any(char.IsControl));
            Check(size>=32 && size<=128);
        }
        static void ClipHeader(int n,double x,double y)
        {
            Check(n>0 && n<=128 && x>=0 && x<1 && y>=0 && y<1);
        }
        static int Area(int w,int h,int ms)
        {
            Check(w>=1 && h>=1 && w<=8192 && h<=8192 && ms>=0 && ms<=3600000);
            return w*h;
        }
        static void Measure(Theme theme,out int pixels,out int frames)
        {
            Validate(theme.Name,theme.Size);
            Check(theme.Items!=null && theme.Items.Length==17);
            pixels=0;frames=0;
            foreach (var c in theme.Items)
            {
                if (c==null) continue;
                Check(c.Frames!=null && c.Ms!=null && c.Ms.Length==c.Frames.Length);
                ClipHeader(c.Frames.Length,c.X,c.Y);
                frames+=c.Frames.Length;
                for (int i=0;i<c.Frames.Length;i++)
                {
                    var f=c.Frames[i]; Check(f!=null);
                    pixels+=Area(f.PixelWidth,f.PixelHeight,c.Ms[i]);
                    if (pixels>MaxPixels || frames>MaxFrames)
                        throw new InvalidDataException("主题过大，请减少部分图片的分辨率或动画帧数。");
                }
            }
            if (frames==0) throw new InvalidDataException("请先添加至少一个光标。");
        }
        static void WriteBody(BinaryWriter w, Theme theme, int pixels,int frames)
        {
            w.Write(pixels); w.Write(frames); w.Write(theme.Size);
            byte[] name=Utf8.GetBytes(theme.Name);
            w.Write(name.Length); w.Write(name);
            foreach (var c in theme.Items)
            {
                if (c==null) { w.Write(0);continue; }
                w.Write(c.Frames.Length); w.Write(c.X); w.Write(c.Y);
                for (int i=0;i<c.Frames.Length;i++)
                {
                    var src=c.Frames[i];
                    if (src.Format!=PixelFormats.Bgra32)
                        src=new FormatConvertedBitmap(src,PixelFormats.Bgra32,null,0);
                    int x=src.PixelWidth,y=src.PixelHeight;
                    byte[] buf=new byte[4*x*y]; src.CopyPixels(buf,4*x,0);
                    w.Write(c.Ms[i]);w.Write(x);w.Write(y);w.Write(buf);
                }
            }
            w.Write(End);
        }
        static byte[] Exact(BinaryReader r,int length)
        {
            var bytes=r.ReadBytes(length);
            Check(bytes.Length==length);
            return bytes;
        }
        static void Verify(FileStream file,string id)
        {
            Check(file.Length>Header && file.Length<=MaxFile);
            using (var r=new BinaryReader(file,Utf8,true))
            using (var sha=SHA256.Create())
            {
                Check(r.ReadInt32()==Magic && Encoding.ASCII.GetString(Exact(r,32))==id);
                byte[] digest=Exact(r,32);
                Check(sha.ComputeHash(file).SequenceEqual(digest));
            }
            file.Position=Header;
        }
        static void VerifyOwned(string path,string id)
        {
            Local(path);
            using(var file=File.OpenRead(path)) Verify(file,id);
        }
        public static void Save(string folder, Theme theme)
        {
            string target=UserFile(folder,theme);
            int pixels, frames;
            Measure(theme,out pixels,out frames);
            string root=Path.GetDirectoryName(target);
            Directory.CreateDirectory(root); Local(root);
            bool existing=File.Exists(target);
            if(existing) VerifyOwned(target,theme.Id);
            string tmp=Path.Combine(root,"."+Guid.NewGuid().ToString("N")+".tmp");
            bool ownsTmp=false;
            try
            {
                using (var file=new FileStream(tmp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))
                using (var head=new BinaryWriter(file,Utf8,true))
                {
                    ownsTmp=true;
                    head.Write(Magic); head.Write(Encoding.ASCII.GetBytes(theme.Id)); head.Write(new byte[32]); head.Flush();
                    using (var body=new DeflateStream(file,CompressionMode.Compress,true))
                    using (var writer=new BinaryWriter(body,Utf8,true))
                        WriteBody(writer,theme,pixels,frames);
                    Check(file.Length<=MaxFile);
                    using (var sha=SHA256.Create())
                    {
                        file.Position=Header;
                        byte[] digest=sha.ComputeHash(file);
                        file.Position=Header-32; head.Write(digest); head.Flush();
                    }
                    file.Flush(true);
                }
                if(existing) File.Replace(tmp,target,null);
                else File.Move(tmp,target);
                ownsTmp=false;
            }
            finally
            {
                if(ownsTmp) try { File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        static Theme ReadOne(FileInfo entry,ref int pixelsLeft,ref int framesLeft)
        {
            string id=Path.GetFileNameWithoutExtension(entry.Name);
            Check(ValidId(id) && entry.Name==id+Extension);
            Local(entry.FullName);
            using (var stream=File.OpenRead(entry.FullName))
            {
                Verify(stream,id);
                using (var body=new DeflateStream(stream,CompressionMode.Decompress))
                using (var r=new BinaryReader(body,Utf8))
                {
                    int px=r.ReadInt32(),count=r.ReadInt32(),size=r.ReadInt32(),len=r.ReadInt32();
                    Check(px>0 && px<=MaxPixels && px<=pixelsLeft);
                    Check(count>0 && count<=MaxFrames && count<=framesLeft && len>0 && len<=1024);
                    string name=Utf8.GetString(Exact(r,len));
                    Validate(name,size);
                    var theme=new Theme{ Id=id, Name=name, Size=size, Origin="自定义", BuiltIn=false };
                    int used=0,seen=0;
                    for(int slot=0;slot<17;slot++)
                    {
                        int n=r.ReadInt32();
                        if(n==0) continue;
                        double x=r.ReadDouble(), y=r.ReadDouble();
                        ClipHeader(n,x,y);
                        seen+=n;Check(seen<=count);
                        var c=new Clip{ X=x, Y=y, Frames=new BitmapSource[n], Ms=new int[n] };
                        for(int j=0;j<n;j++)
                        {
                            int ms=r.ReadInt32(),w=r.ReadInt32(),h=r.ReadInt32();
                            int area=Area(w,h,ms);
                            used+=area;Check(used<=px);
                            var frame=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,Exact(r,area*4),w*4);
                            frame.Freeze();
                            c.Frames[j]=frame;c.Ms[j]=ms;
                        }
                        theme.Items[slot]=c;
                    }
                    Check(used==px && seen==count && r.ReadInt32()==End && body.ReadByte()==-1);
                    pixelsLeft-=px; framesLeft-=count;
                    return theme;
                }
            }
        }
        public static List<Theme> Load(string folder,out int skipped)
        {
            var result=new List<Theme>();skipped=0;
            if(!Directory.Exists(folder))return result;
            // Bound the entire library as well as each individual record. Reject
            // oversized files before creating any WPF images.
            int px=64*1024*1024,frames=8192;
            long io=512L*1024*1024;
            FileInfo[] files;
            try
            {
                Local(folder);
                files=new DirectoryInfo(folder).GetFiles("*"+Extension,SearchOption.TopDirectoryOnly);
            }
            catch(IOException){skipped=1;return result;}
            catch(UnauthorizedAccessException){skipped=1;return result;}
            foreach(var f in files.OrderByDescending(v=>v.LastWriteTimeUtc).ThenBy(v=>v.Name,StringComparer.Ordinal))
            {
                try
                {
                    Check(f.Length<=MaxFile && f.Length<=io && result.Count<256);
                    io-=f.Length;
                    result.Add(ReadOne(f,ref px,ref frames));
                }
                catch(Exception e)
                {
                    if(e is OutOfMemoryException || e is StackOverflowException)throw;
                    skipped++;
                }
            }
            return result;
        }
        public static void Remove(string folder,Theme theme)
        {
            string target=UserFile(folder,theme);
            if(!File.Exists(target))return;
            Local(Path.GetDirectoryName(target));
            VerifyOwned(target,theme.Id);
            File.Delete(target);
        }
    }
}
