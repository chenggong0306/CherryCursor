using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;
using Map = System.Collections.Generic.Dictionary<string,object>;

namespace CursorStudio
{
    // Mousecape saves either an Apple XML property list or a binary plist.
    // The cursor bitmap itself is a vertical sheet, not a sequence of PNG files.
    internal static class Cape
    {
        const int MaxFile = 64 * 1024 * 1024;
        const int MaxObjects = 65536, MaxDepth = 32, MaxEntries = 4096;
        const int PixelBudget = 16 * 1024 * 1024;
        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        static InvalidDataException Bad() { return new InvalidDataException("Mousecape 主题格式无效，文件可能不完整。"); }
        static void Require(bool condition) { if (!condition) throw Bad(); }
        static object Get(Map map, string key)
        {
            object value;
            return map.TryGetValue(key, out value) ? value : null;
        }

        public static Theme Read(byte[] data)
        {
            Require(data != null && data.Length >= 8);
            if (data.Length > MaxFile) throw new InvalidDataException("单个 .cape 文件不能大于 64 MB。");
            try {
                object value = Encoding.ASCII.GetString(data, 0, 8) == "bplist00"
                    ? new Binary(data).Root() : ReadXml(data);
                var root = value as Map;
                Require(root != null);
                var cursors = Get(root, "Cursors") as Map;
                Require(cursors != null);
                string id = Get(root, "Identifier") as string ?? "";
                string name = (Get(root, "CapeName") as string ?? "").Trim();
                if (name.Length > 128) name = name.Substring(0, 128);
                var theme = new Theme { Name = name.Length == 0 ? "Mousecape" : name };
                string[] bindings = Slots(id);
                int limit = PixelBudget, frames = 1024, loaded = 0;
                for (int i = 0; i < bindings.Length; i++) {
                    if (String.IsNullOrEmpty(bindings[i])) continue;
                    foreach (string key in bindings[i].Split(' ')) {
                        string ns = Char.IsDigit(key[0]) ? "com.apple.cursor." : "com.apple.coregraphics.";
                        var cursor = (Get(cursors, ns + key) ?? Get(cursors, key)) as Map;
                        if (cursor == null) continue;
                        Clip clip = Decode(cursor, ref limit, ref frames);
                        if (clip == null) continue;
                        theme.Items[i] = clip;
                        loaded++;
                        break;
                    }
                }
                if (loaded == 0) throw new InvalidDataException("没有找到可匹配的 PNG 光标。此版本暂不支持仅含 HEIC 的 .cape。");
                return theme;
            } catch (InvalidDataException) { throw; }
            catch (Exception ex) {
                if (!(ex is XmlException || ex is FormatException || ex is ArgumentException ||
                      ex is OverflowException || ex is IOException || ex is NotSupportedException ||
                      ex is System.Runtime.InteropServices.COMException || ex is InvalidOperationException)) throw;
                throw new InvalidDataException("无法读取 Mousecape 的主题数据或 PNG 图像。", ex);
            }
        }

        // Use Windows' fixed 17-role order. The old theme builders used different
        // aliases for Windows-only roles, so reverse those aliases only for them.
        static string[] Slots(string id)
        {
            string[] roles = {
                "Arrow ArrowS ArrowCtx 24", "40", "4", "Wait 14 15 16", "7 8 41 20",
                "IBeam IBeamS IBeamXOR 26", "12 11", "3", "23 32 21 22 31 36",
                "19 28 17 18 27 38", "34 33 35", "30 29 37", "39 Move",
                "Alias", "13 2", null, null
            };
            if (id.StartsWith("local.naiwa.wuceywe.", StringComparison.Ordinal) ||
                id.StartsWith("local.milkteahamster.", StringComparison.Ordinal)) {
                roles[6] = "41 20"; roles[13] = "14";
                if (id.StartsWith("local.naiwa.wuceywe.all17.", StringComparison.Ordinal)) {
                    roles[15] = "Alias"; roles[16] = "24";
                }
            } else if (id.StartsWith("local.powerpuff.", StringComparison.Ordinal) ||
                       id.StartsWith("local.miffy.", StringComparison.Ordinal) ||
                       id.StartsWith("local.rilakkuma.", StringComparison.Ordinal)) {
                // These packs follow Mousecape SwiftUI's WindowsINFParser.
                roles[2] = "Wait"; roles[3] = "4 14 15 16";
            }
            return roles;
        }

        static double Number(Map entry, string key, double fallback)
        {
            object raw = Get(entry, key);
            if (raw == null) return fallback;
            double n;
            if (raw is double) n = (double)raw;
            else if (!Double.TryParse(raw as string, NumberStyles.Float, Invariant, out n)) throw Bad();
            Require(!Double.IsNaN(n) && !Double.IsInfinity(n));
            return n;
        }

        static double Hot(double value, double extent)
        {
            Require(extent > 0 && extent <= 65536);
            return Math.Max(0, Math.Min(0.999999, value / extent));
        }

        static uint U32(byte[] data, int pos)
        {
            return ((uint)data[pos] << 24) | ((uint)data[pos+1] << 16) |
                   ((uint)data[pos+2] << 8) | data[pos+3];
        }

        static Clip Decode(Map entry, ref int pixelsLeft, ref int framesLeft)
        {
            var reps = Get(entry, "Representations") as object[];
            if (reps == null || reps.Length == 0) return null;
            double count = Number(entry,"FrameCount",1);
            if (count > 128) throw new InvalidDataException("单个光标最多支持 128 帧，当前主题未导入。");
            Require(count >= 1 && count == Math.Truncate(count) && count <= framesLeft);
            int frames = (int)count;
            int width=0, height=0;
            byte[] selected = null;
            // Inspect only PNG headers before allowing the WIC decoder to allocate.
            // Prefer the largest native image, independent of the order on disk.
            foreach (object item in reps) {
                var b = item as byte[];
                if (b == null || b.Length < 33 || U32(b,0) != 0x89504E47 ||
                    U32(b,4) != 0x0D0A1A0A || U32(b,8) != 13 || U32(b,12) != 0x49484452) continue;
                uint w=U32(b,16), h=U32(b,20);
                if (w == 0 || w > 1024 || h == 0 || h > 65535 || h%frames != 0 ||
                    h/frames > 1024 || (long)w*h > pixelsLeft || w*h <= width*height) continue;
                selected=b; width=(int)w; height=(int)h;
            }
            if (selected == null) return null;
            pixelsLeft -= width*height;
            framesLeft -= frames;
            int frameHeight=height/frames;
            double duration = Number(entry,"FrameDuration",0);
            if (duration <= 0) duration = Number(entry,"BaseFrameDuration",0);
            int ms=(int)Math.Round(Math.Min(60000,Math.Max(1, duration > 0 ? duration*1000 : 100)));
            var result = new Clip {
                X = Hot(Number(entry,"HotSpotX",0), Number(entry,"PointsWide",width)),
                Y = Hot(Number(entry,"HotSpotY",0), Number(entry,"PointsHigh",frameHeight)),
                Ms = new int[frames], Frames = new BitmapSource[frames]
            };
            using (var stream = new MemoryStream(selected,false)) {
                var decoder = new PngBitmapDecoder(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
                BitmapSource src = decoder.Frames[0];
                Require(src.PixelWidth == width && src.PixelHeight == height);
                if (src.Format != PixelFormats.Bgra32) src = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
                int stride = width*4;
                var data = new byte[stride*frameHeight];
                for (int i=0; i<frames; i++) {
                    src.CopyPixels(new Int32Rect(0,i*frameHeight,width,frameHeight), data, stride, 0);
                    var frame = BitmapSource.Create(width,frameHeight,96,96,PixelFormats.Bgra32,null,data,stride);
                    frame.Freeze();
                    result.Frames[i]=frame;
                    result.Ms[i]=ms;
                }
            }
            return result;
        }

        // Ignore the ordinary Apple plist DOCTYPE, never resolve a DTD, URL or
        // external entity. A streaming reader keeps unknown data out of the DOM.
        static object ReadXml(byte[] bytes)
        {
            var settings = new XmlReaderSettings {
                DtdProcessing=DtdProcessing.Ignore, XmlResolver=null, IgnoreComments=true,
                IgnoreProcessingInstructions=true, IgnoreWhitespace=true,
                MaxCharactersInDocument=MaxFile, MaxCharactersFromEntities=1024
            };
            using (var stream = new MemoryStream(bytes,false))
            using (var r = XmlReader.Create(stream,settings)) {
                r.MoveToContent();
                r.ReadStartElement("plist");
                int budget = MaxObjects;
                object result = XmlValue(r,0,ref budget);
                r.ReadEndElement();
                Require(r.MoveToContent() == XmlNodeType.None);
                return result;
            }
        }

        static object XmlValue(XmlReader r, int depth, ref int remaining)
        {
            Require(depth <= MaxDepth && --remaining >= 0 && r.MoveToContent() == XmlNodeType.Element);
            string tag = r.Name;
            if (tag == "dict" || tag == "array") {
                bool empty=r.IsEmptyElement;
                r.ReadStartElement();
                var map = tag=="dict" ? new Map(StringComparer.Ordinal) : null;
                var list = tag=="array" ? new List<object>() : null;
                if (!empty) {
                    while (r.MoveToContent()==XmlNodeType.Element) {
                        if (map != null) {
                            string key = r.ReadElementContentAsString("key","");
                            Require(key.Length <= 1024 && map.Count < MaxEntries && !map.ContainsKey(key));
                            map.Add(key,XmlValue(r,depth+1,ref remaining));
                        } else {
                            Require(list.Count < MaxEntries);
                            list.Add(XmlValue(r,depth+1,ref remaining));
                        }
                    }
                    r.ReadEndElement();
                }
                if (map != null) return map;
                return list.ToArray();
            }
            string text = r.ReadElementContentAsString();
            if (tag=="data") return Convert.FromBase64String(text);
            Require(text.Length <= 65536);
            if (tag=="string" || tag=="integer" || tag=="real" || tag=="date") return text;
            if (tag=="true" || tag=="false") return tag=="true";
            throw Bad();
        }

        // Only the simple value types of a property list are accepted. No object
        // deserializer, class names, or executable content are involved.
        sealed class Binary
        {
            readonly byte[] bytes;
            readonly int[] offsets;
            readonly object[] cache;
            readonly byte[] state;
            readonly int end, refSize, root;
            long scalarBudget;
            int edges=MaxObjects*2;

            internal Binary(byte[] b)
            {
                bytes=b;
                int tail=b.Length-32;
                Require(tail >= 9);
                int offsetSize=b[tail+6]; refSize=b[tail+7];
                int count=Int(tail+8,8,b.Length);
                root=Int(tail+16,8,b.Length); end=Int(tail+24,8,b.Length);
                Require(offsetSize>=1 && offsetSize<=8 && refSize>=1 && refSize<=8);
                Require(count>0 && count<=MaxObjects && root<count && end>=9 && end<=tail-count*offsetSize);
                offsets=new int[count]; cache=new object[count]; state=new byte[count];
                for (int i=0;i<count;i++) {
                    int p=Int(end+i*offsetSize,offsetSize,tail);
                    Require(p>=8 && p<end);
                    offsets[i]=p;
                }
                scalarBudget=b.Length;
            }
            internal object Root() { return Value(root,0); }
            ulong UInt(int p, int size, int limit)
            {
                Require(p>=0 && size>0 && size<=8 && p<=limit-size);
                ulong v=0;
                for (int i=0;i<size;i++) v=(v<<8)|bytes[p+i];
                return v;
            }
            int Int(int p,int size,int limit)
            {
                ulong n=UInt(p,size,limit);
                Require(n<=Int32.MaxValue);
                return (int)n;
            }
            int Length(int small,ref int p)
            {
                if (small<15) return small;
                Require(p<end);
                int marker=bytes[p++];
                Require(marker>=0x10 && marker<=0x13);
                int width=1<<(marker&15);
                int length=Int(p,width,end); p+=width;
                return length;
            }
            object Ref(int refPos,int depth) {return Value(Int(refPos,refSize,end),depth+1);}
            object Value(int index,int depth)
            {
                Require(index<state.Length && depth<=MaxDepth && state[index]!=1);
                if (state[index]==2) return cache[index];
                state[index]=1;
                int pos=offsets[index];
                int marker=bytes[pos++], kind=marker>>4, size=marker&15;
                object v;
                if (marker==0) v=null;
                else if (marker==8 || marker==9) v=marker==9;
                else if (kind==1 || kind==8) {
                    int width = kind==8 ? size+1 : 1<<size;
                    ulong u=UInt(pos,width,end);
                    v=width==8 ? (double)unchecked((long)u) : (double)u;
                } else if (marker==0x22) {
                    v=(double)BitConverter.ToSingle(BitConverter.GetBytes((uint)UInt(pos,4,end)),0);
                } else if (marker==0x23 || marker==0x33) {
                    v=BitConverter.Int64BitsToDouble(unchecked((long)UInt(pos,8,end)));
                } else if (kind>=4 && kind<=7) {
                    int n=Length(size,ref pos);
                    if (kind!=4) Require(n<=65536);
                    if (kind==6) n*=2;
                    Require(pos<=end-n && (scalarBudget-=n)>=0);
                    if (kind==4) {
                        var binary=new byte[n];
                        Buffer.BlockCopy(bytes,pos,binary,0,n); v=binary;
                    } else {
                        Encoding enc = kind==6 ? Encoding.BigEndianUnicode : kind==7 ? Encoding.UTF8 : Encoding.ASCII;
                        v=enc.GetString(bytes,pos,n);
                    }
                } else if (kind==10 || kind==13) {
                    int n=Length(size,ref pos);
                    Require(n<=MaxEntries);
                    int refs=kind==10?n:n*2;
                    Require(pos<=end-refs*refSize && (edges-=refs)>=0);
                    if (kind==10) {
                        object[] array=new object[n];
                        for (int i=0;i<n;i++) array[i]=Ref(pos+i*refSize,depth);
                        v=array;
                    } else {
                        var map=new Map(StringComparer.Ordinal);
                        for (int i=0;i<n;i++) {
                            string key=Ref(pos+i*refSize,depth) as string;
                            Require(key!=null && key.Length<=1024 && !map.ContainsKey(key));
                            map.Add(key,Ref(pos+(n+i)*refSize,depth));
                        }
                        v=map;
                    }
                } else throw Bad();
                cache[index]=v; state[index]=2;
                return v;
            }
        }
    }
}
