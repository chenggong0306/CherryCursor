using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CursorStudio
{
    // Import uses bounded, in-memory rasters. Nothing here applies a system cursor.
    internal static class Codec
    {
        const int MaxFrames = 128, MaxBytes = 32*1024*1024, MaxPixels = 16*1024*1024;
        static void Check(bool ok) { if (!ok) throw new InvalidDataException("光标文件数据不完整或格式不受支持。"); }
        static void Budget(int w, int h, int n)
        {
            if (w < 1 || h < 1 || w > 8192 || h > 8192 || n < 1 || n > MaxFrames || (long)w*h*n > MaxPixels)
                throw new InvalidDataException("图像尺寸或总像素数超限，每个光标最多支持 128 帧。");
        }
        static int U16(byte[] b, int p) { return b[p] | b[p+1]<<8; }
        static int I32(byte[] b, int p) { return U16(b,p) | U16(b,p+2)<<16; }
        static int BE(byte[] b, int p) { return b[p]<<24 | b[p+1]<<16 | b[p+2]<<8 | b[p+3]; }
        static string Tag(byte[] b, int p) { return Encoding.ASCII.GetString(b,p,4); }
        static int Milliseconds(int jiffies) { return (int)Math.Max(1,Math.Min(3600000,(jiffies*1000L+30)/60)); }
        static byte[] Pixels(BitmapSource src)
        {
            int w=src.PixelWidth, h=src.PixelHeight;
            if (src.Format!=PixelFormats.Bgra32)
                src=new FormatConvertedBitmap(src,PixelFormats.Bgra32,null,0);
            byte[] b=new byte[w*h*4];
            src.CopyPixels(b,4*w,0);
            return b;
        }
        static BitmapSource Raster(int w,int h,byte[] b)
        {
            var frame=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,b,w*4);
            frame.Freeze();
            return frame;
        }
        static Clip Still(BitmapSource src, double x, double y)
        {
            return new Clip{Frames=new[]{src},Ms=new[]{100},X=x,Y=y};
        }
        public static Clip Read(byte[] data,string extension)
        {
            if(data==null || data.Length<6 || data.Length>MaxBytes)
                throw new InvalidDataException("图像文件为空、已损坏或大于 32 MB。");
            switch((extension??"").ToLowerInvariant())
            {
                case ".cur": case ".ico": return Cursor(data,0,data.Length);
                case ".ani": return Ani(data);
                case ".png": return Still(Png(data,0,data.Length,0,0),0,0);
                case ".gif": return Gif(data);
                default: throw new InvalidDataException("支持 CUR、ANI、PNG、GIF 和 ICO 文件。");
            }
        }

        static BitmapSource Png(byte[] b,int start,int count,int expectedW,int expectedH)
        {
            Check(count>=45 && BE(b,start)==unchecked((int)0x89504e47) && BE(b,start+4)==0x0d0a1a0a);
            Check(BE(b,start+8)==13 && Tag(b,start+12)=="IHDR");
            int w=BE(b,start+16), h=BE(b,start+20);
            Budget(w,h,1);
            if(expectedW!=0) Check(w==expectedW && h==expectedH);
            // Keep only image and palette chunks. External text and compressed
            // profiles are irrelevant to a cursor and may be arbitrarily large.
            using(var ms=new MemoryStream())
            {
                ms.Write(b,start,8);
                int end=start+count, chunks=0;
                bool done=false, image=false;
                for(int p=start+8;p<=end-12;)
                {
                    int n=BE(b,p); Check(n>=0 && n<=end-p-12 && ++chunks<=65536);
                    string t=Tag(b,p+4);
                    Check(t!="IHDR" || p==start+8);
                    if(t=="IDAT") image=true;
                    if(t=="IHDR" || t=="IDAT" || t=="PLTE" || t=="tRNS" || t=="IEND")
                        ms.Write(b,p,12+n);
                    if(t=="IEND"){done=n==0;break;}
                    p+=12+n;
                }
                Check(done && image);
                ms.Position=0;
                var dec=new PngBitmapDecoder(ms,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad);
                BitmapSource src=dec.Frames[0]; Check(src.PixelWidth==w && src.PixelHeight==h);
                return Raster(w,h,Pixels(src));
            }
        }

        // WIC decodes the indexed pixels for each frame. The descriptor and
        // graphic-control extension define the position, delay and disposal.
        sealed class GifPart { internal int x,y,w,h,dispose,ms; internal bool transparent; }
        static Clip Gif(byte[] b)
        {
            Check(b.Length>=14 && (Encoding.ASCII.GetString(b,0,6)=="GIF89a" ||
                                   Encoding.ASCII.GetString(b,0,6)=="GIF87a"));
            int w=U16(b,6),h=U16(b,8),p=13;
            Budget(w,h,1);
            int nc=(b[10]&128)!=0 ? (2<<(b[10]&7)) : 0;
            p+=nc*3; Check(p<b.Length);
            int bg=b[11]<nc?13+3*b[11]:0;
            var parts=new List<GifPart>();
            var next=new GifPart{ms=100};
            bool trailer=false; int blocks=0;
            while(p<b.Length)
            {
                int marker=b[p++];
                if(marker==59){trailer=true;break;}
                if(marker==33)
                {
                    Check(p<b.Length); int label=b[p++];
                    if(label==249)
                    {
                        Check(p<=b.Length-6 && b[p]==4 && b[p+5]==0);
                        next.dispose=(b[p+1]>>2)&7;
                        next.transparent=(b[p+1]&1)!=0;
                        int delay=U16(b,p+2)*10;
                        next.ms=delay==0?100:delay;
                    }
                }
                else if(marker==44)
                {
                    Check(p<=b.Length-9);
                    next.x=U16(b,p);next.y=U16(b,p+2);next.w=U16(b,p+4);next.h=U16(b,p+6);
                    Check(next.w>0 && next.h>0 && next.x+next.w<=w && next.y+next.h<=h);
                    Budget(w,h,parts.Count+1);
                    parts.Add(next); next=new GifPart{ms=100};
                    int packed=b[p+8];p+=9;
                    if((packed&128)!=0) p+=3*(2<<(packed&7));
                    Check(p<b.Length && b[p]>=1 && b[p]<=8); p++;
                }
                else throw new InvalidDataException("GIF 帧结构错误。");
                while(true)
                {
                    Check(p<b.Length && ++blocks<=524288);
                    int len=b[p++];if(len==0)break;
                    Check(len<=b.Length-p); p+=len;
                }
            }
            Check(trailer && parts.Count!=0);
            var frames=new BitmapSource[parts.Count];var ms=new int[parts.Count];
            var canvas=new byte[w*h*4];
            if(!parts[0].transparent && bg!=0) Background(canvas,w,b,bg,0,0,w,h);
            using(var stream=new MemoryStream(b,false))
            {
                var dec=new GifBitmapDecoder(stream,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnDemand);
                Check(dec.Frames.Count==parts.Count);
                for(int i=0;i<parts.Count;i++)
                {
                    var f=parts[i];
                    var source=dec.Frames[i];
                    Check(source.PixelWidth==f.w && source.PixelHeight==f.h);
                    var rgba=Pixels(source);
                    byte[] before=f.dispose==3 ? (byte[])canvas.Clone() : null;
                    for(int row=0;row<f.h;row++)
                    {
                        int pos=((row+f.y)*w+f.x)*4;
                        for(int col=0;col<f.w;col++,pos+=4)
                        {
                            int src=(row*f.w+col)*4;
                            if(rgba[src+3]==0)continue;
                            canvas[pos]=rgba[src];canvas[pos+1]=rgba[src+1];canvas[pos+2]=rgba[src+2];canvas[pos+3]=255;
                        }
                    }
                    frames[i]=Raster(w,h,canvas); ms[i]=f.ms;
                    if(f.dispose==2) Background(canvas,w,b,f.transparent?0:bg,f.x,f.y,f.w,f.h);
                    else if(before!=null) canvas=before;
                }
            }
            return new Clip{Frames=frames,Ms=ms,X=0,Y=0};
        }
        static void Background(byte[] canvas,int w,byte[] b,int bg,int x,int y,int rw,int rh)
        {
            for(int row=y;row<y+rh;row++)
            {
                int k=(row*w+x)*4;
                if(bg==0){Array.Clear(canvas,k,rw*4);continue;}
                for(int col=0;col<rw;col++,k+=4)
                {
                    canvas[k]=b[bg+2];canvas[k+1]=b[bg+1];canvas[k+2]=b[bg];canvas[k+3]=255;
                }
            }
        }

        static Clip Cursor(byte[] b,int start,int length)
        {
            Check(length>=22 && U16(b,start)==0);
            int type=U16(b,start+2), n=U16(b,start+4);
            Check((type==1 || type==2) && n>0 && n<=256 && length>=6+n*16);
            int chosen=-1, quality=-1, w=0, h=0;
            for(int i=0;i<n;i++)
            {
                int p=start+6+i*16, size=I32(b,p+8), offset=I32(b,p+12);
                Check(offset>=6+n*16 && size>=12 && offset<=length-size);
                int cw=b[p]==0?256:b[p],ch=b[p+1]==0?256:b[p+1];
                int depth=(size>=40 && I32(b,start+offset)==40)?U16(b,start+offset+14):32;
                int score=cw*ch*64+Math.Min(32,depth);
                if(score>quality){chosen=p;quality=score;w=cw;h=ch;}
            }
            int data=start+I32(b,chosen+12),bytes=I32(b,chosen+8);
            double x=type==2?Math.Min(w-1,U16(b,chosen+4))/(double)w:0;
            double y=type==2?Math.Min(h-1,U16(b,chosen+6))/(double)h:0;
            var frame=BE(b,data)==unchecked((int)0x89504e47) ? Png(b,data,bytes,w,h) : Dib(b,data,bytes,w,h);
            return Still(frame,x,y);
        }
        static byte Component(uint v,uint mask)
        {
            if(mask==0)return 0;
            while((mask&1)==0){mask>>=1;v>>=1;}
            return (byte)(((v&mask)*255UL+mask/2)/mask);
        }
        static BitmapSource Dib(byte[] b,int s,int length,int w,int h)
        {
            int head=I32(b,s);
            Check((head==12 || head==40 || head==52 || head==56 || head==108 || head==124) && head<=length);
            int width=head==12?U16(b,s+4):I32(b,s+4),height=head==12?U16(b,s+6):I32(b,s+8);
            Check(width==w && (height==2*h || height==-2*h || height==h || height==-h));
            int depth=U16(b,s+(head==12?10:14));
            int compression=head==12?0:I32(b,s+16);
            Check(depth==1 || depth==4 || depth==8 || depth==16 || depth==24 || depth==32);
            Check(compression==0 || ((compression==3 || compression==6) && (depth==16 || depth==32)));
            int colors=head==12?0:I32(b,s+32);
            if(colors==0 && depth<=8) colors=1<<depth;
            Check(colors>=0 && colors<=256);
            int entry=head==12?3:4;
            int masks= compression==0?0:(compression==6?16:12);
            int palette=s+head+(head==40?masks:0);
            int start=palette+colors*entry;
            int row=((depth*w+31)/32)*4, maskrow=((w+31)/32)*4;
            int and=start+row*h;
            Check(and<=s+length);
            bool hasMask=and+h*maskrow<=s+length, useAlpha=false;
            uint rm=0x7c00,gm=0x03e0,bm=0x1f,am=0;
            if(masks!=0)
            {
                Check(length>=40+masks);
                rm=(uint)I32(b,s+40);gm=(uint)I32(b,s+44);bm=(uint)I32(b,s+48);
                if(head>=56 || masks==16) am=(uint)I32(b,s+52);
            }
            var dst=new byte[w*h*4];
            for(int y=0;y<h;y++)
            {
                int pos=start+(height<0?y:h-1-y)*row;
                for(int x=0;x<w;x++)
                {
                    int d=(y*w+x)*4,c=pos+x*depth/8; byte a=255;
                    if(depth<=8)
                    {
                        int idx=(b[c]>>(8-depth-(x*depth)%8)) & ((1<<depth)-1);
                        Check(idx<colors); c=palette+idx*entry;
                    }
                    if(depth==16 || masks!=0)
                    {
                        uint v=depth==16?(uint)U16(b,c):(uint)I32(b,c);
                        dst[d]=Component(v,bm);dst[d+1]=Component(v,gm);dst[d+2]=Component(v,rm);
                        if(am!=0) a=Component(v,am);
                    }
                    else
                    {
                        dst[d]=b[c];dst[d+1]=b[c+1];dst[d+2]=b[c+2];
                        if(depth==32)a=b[c+3];
                    }
                    dst[d+3]=a;
                    if((am!=0 || (depth==32 && masks==0)) && a>0)useAlpha=true;
                }
            }
            if(!useAlpha) for(int y=0;y<h;y++) for(int x=0;x<w;x++)
            {
                int d=(y*w+x)*4;
                bool clear=hasMask && (b[and+(height<0?y:h-1-y)*maskrow+x/8] & (128>>(x%8)))!=0;
                // Windows monochrome XOR/invert pixels have no RGBA equivalent.
                bool invert=depth==1 && dst[d]>127;
                dst[d+3]=(byte)(clear && !invert?0:255);
            }
            return Raster(w,h,dst);
        }

        static Clip Ani(byte[] data)
        {
            Check(data.Length>=12 && Tag(data,0)=="RIFF" && Tag(data,8)=="ACON");
            int n=I32(data,4);Check(n>=4 && n<=data.Length-8);
            int last=8+n,header=0,rate=0,rateN=0,seq=0,seqN=0,chunkCount=0;
            var icons=new List<Clip>();
            for(int p=12;p<last;)
            {
                Check(p<=last-8 && ++chunkCount<=4096);
                string tag=Tag(data,p); int length=I32(data,p+4); p+=8;
                Check(length>=0 && length<=last-p);
                if(tag=="anih"){Check(length>=36 && header==0);header=p;}
                if(tag=="rate"){rate=p;rateN=length/4;}
                if(tag=="seq "){seq=p;seqN=length/4;}
                if(tag=="LIST" && length>=4 && Tag(data,p)=="fram")
                {
                    int end=p+length;
                    for(int q=p+4;q<end;)
                    {
                        Check(q<=end-8 && ++chunkCount<=4096);
                        int size=I32(data,q+4);
                        Check(size>=0 && size<=end-q-8);
                        if(Tag(data,q)=="icon")
                        {
                            Check(icons.Count<MaxFrames);
                            icons.Add(Cursor(data,q+8,size));
                        }
                        q+=8+size+(size&1);
                    }
                }
                p+=length+(length&1);
            }
            Check(header!=0 && icons.Count>0 && I32(data,header+4)==icons.Count);
            int steps=I32(data,header+8), jif=I32(data,header+28);
            if(steps==0)steps=icons.Count;
            Check(steps>0 && steps<=MaxFrames && (seq==0 || seqN>=steps) && (rate==0 || rateN>=steps));
            var frames=new BitmapSource[steps];var delays=new int[steps];
            double x=0,y=0;
            for(int i=0;i<steps;i++)
            {
                int id=seq==0?i%icons.Count:I32(data,seq+i*4);
                Check(id>=0 && id<icons.Count);
                if(i==0){x=icons[id].X;y=icons[id].Y;}
                frames[i]=icons[id].Frames[0];
                int ticks=rate==0?jif:I32(data,rate+i*4);
                delays[i]=Milliseconds(ticks>0?ticks:(jif>0?jif:6));
            }
            return new Clip { Frames=frames,Ms=delays,X=x,Y=y };
        }

        // Area sampling for reductions and bilinear interpolation for enlargement.
        // Weight RGB by alpha to avoid black fringes around transparent edges.
        static byte[] Fit(byte[] src,int w,int h,int side,out int rw,out int rh)
        {
            double factor=(double)side/Math.Max(w,h);
            rw=Math.Max(1,(int)Math.Round(w*factor));
            rh=Math.Max(1,(int)Math.Round(h*factor));
            int ox=(side-rw)/2,oy=(side-rh)/2;
            byte[] dest=new byte[side*side*4];
            double dx=(double)w/rw,dy=(double)h/rh;
            for(int y=0;y<rh;y++) for(int x=0;x<rw;x++)
            {
                double l=(x+0.5)*dx-0.5*Math.Max(1,dx),r=l+Math.Max(1,dx);
                double t=(y+0.5)*dy-0.5*Math.Max(1,dy),b=t+Math.Max(1,dy);
                double aa=0,rr=0,gg=0,bb=0,weight=0;
                for(int sy=Math.Max(0,(int)t);sy<b && sy<h;sy++)
                {
                    double ay=Math.Min(b,sy+1)-Math.Max(t,sy);
                    for(int sx=Math.Max(0,(int)l);sx<r && sx<w;sx++)
                    {
                        double a=ay*(Math.Min(r,sx+1)-Math.Max(l,sx));
                        int p=(sy*w+sx)*4; weight+=a; a*=src[p+3];
                        aa+=a;bb+=a*src[p];gg+=a*src[p+1];rr+=a*src[p+2];
                    }
                }
                if(aa<=0 || Math.Round(aa/weight)==0)continue;
                int q=((y+oy)*side+x+ox)*4;
                dest[q]=(byte)Math.Round(bb/aa);dest[q+1]=(byte)Math.Round(gg/aa);
                dest[q+2]=(byte)Math.Round(rr/aa);dest[q+3]=(byte)Math.Round(aa/weight);
            }
            return dest;
        }
        // Only boost local contrast inside solid artwork. Never change alpha or
        // sample a transparent neighbour (which would add a fringe to the tip).
        static void Detail(byte[] pixels,int side)
        {
            var src=(byte[])pixels.Clone();
            int row=side*4;
            for(int y=1;y<side-1;y++) for(int x=1;x<side-1;x++)
            {
                int p=y*row+x*4;
                if(src[p+3]!=255 || src[p-1]!=255 || src[p+7]!=255 ||
                   src[p-row+3]!=255 || src[p+row+3]!=255)continue;
                for(int c=p;c<p+3;c++)
                {
                    int diff=4*src[c]-src[c-4]-src[c+4]-src[c-row]-src[c+row];
                    int boost=Math.Max(-12,Math.Min(12,diff/16));
                    pixels[c]=(byte)Math.Max(0,Math.Min(255,src[c]+boost));
                }
            }
        }

        static int DibLength(int side) { return 40+side*(4*side+4*((side+31)/32)); }
        static void WriteBitmap(BinaryWriter wr,byte[] pixels,int side,bool png)
        {
            if(png)
            {
                var encoder=new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(Raster(side,side,pixels)));
                using(var data=new MemoryStream())
                {
                    encoder.Save(data);
                    data.WriteTo(wr.BaseStream);
                }
                return;
            }
            int stride=4*((side+31)/32);
            byte[] mask=new byte[stride*side];
            wr.Write(40);wr.Write(side);wr.Write(side*2);wr.Write((ushort)1);wr.Write((ushort)32);
            wr.Write(0);wr.Write(pixels.Length+mask.Length);wr.Write(0L);wr.Write(0L);
            for(int yy=0;yy<side;yy++)
            {
                int row=(side-yy-1)*side*4;
                wr.Write(pixels,row,side*4);
                for(int xx=0;xx<side;xx++) if(pixels[row+xx*4+3]==0)
                    mask[yy*stride+xx/8]|=(byte)(128>>(xx%8));
            }
            wr.Write(mask);
        }
        // The first entry is the requested size for callers loading at 0x0.
        // Every tier is sampled from the original, never from a smaller tier.
        static int[] WindowsSizes(Clip clip,int size,int frameBudget)
        {
            int top=256;
            foreach(var f in clip.Frames)top=Math.Min(top,Math.Max(f.PixelWidth,f.PixelHeight));
            var sizes=new List<int>{size};
            if(top<=size)return sizes.ToArray();
            if(clip.Frames.Length==1)
            {
                foreach(int n in new[]{32,48,64,80,96,128,(size*5+2)/4,(size*3+1)/2,size*2,top})
                    if(n<=top && !sizes.Contains(n))sizes.Add(n);
            }
            else
            {
                // Keep an intermediate 2x image when the master is too far
                // above that target. Budget for the uncompressed worst case.
                int left=frameBudget-22-DibLength(size);
                foreach(int n in new[]{size*3<=top ? size*2 : top,top,192,160,128,96,64})
                {
                    if(n<=sizes[sizes.Count-1] || n>top || 16+DibLength(n)>left)continue;
                    sizes.Add(n);
                    left-=16+DibLength(n);
                }
            }
            return sizes.ToArray();
        }

        static byte[] EncodeCursor(BitmapSource src,int[] sizes,double x,double y,bool detail,bool png)
        {
            using(var stream=new MemoryStream())
            using(var wr=new BinaryWriter(stream))
            {
                wr.Write((ushort)0);wr.Write((ushort)2);wr.Write((ushort)sizes.Length);
                byte[] original=Pixels(src);
                int offset=6+16*sizes.Length;
                for(int i=0;i<sizes.Length;i++)
                {
                    if(png && offset>UInt16.MaxValue)return null;
                    int side=sizes[i],w=side,h=side;
                    byte[] pixels;
                    if(src.PixelWidth==side && src.PixelHeight==side)pixels=original;
                    else
                    {
                        pixels=Fit(original,src.PixelWidth,src.PixelHeight,side,out w,out h);
                        if(detail && side<=64 && Math.Max(src.PixelWidth,src.PixelHeight)>=2*side)
                            Detail(pixels,side);
                    }
                    stream.Position=offset;
                    WriteBitmap(wr,pixels,side,png);
                    int end=(int)stream.Position;
                    stream.Position=6+16*i;
                    wr.Write((byte)(side%256));wr.Write((byte)(side%256));wr.Write((ushort)0);
                    wr.Write((ushort)((side-w)/2+Math.Min(w-1,(int)(x*w+1e-7))));
                    wr.Write((ushort)((side-h)/2+Math.Min(h-1,(int)(y*h+1e-7))));
                    wr.Write(end-offset);wr.Write(offset);
                    offset=end;
                }
                return stream.ToArray();
            }
        }
        static void Four(BinaryWriter w,string tag) { w.Write(Encoding.ASCII.GetBytes(tag)); }
        // Keep the single-size API for tools that specifically request one bitmap.
        public static byte[] Write(Clip clip,int size) { return WriteCore(clip,size,0); }
        public static byte[] WriteForWindows(Clip clip,int size,int frameBudget=MaxBytes)
        {
            return WriteCore(clip,size,frameBudget);
        }
        static byte[] WriteCore(Clip clip,int size,int frameBudget)
        {
            if(size<24 || size>128)throw new ArgumentOutOfRangeException("size");
            Check(clip!=null && clip.Frames!=null && clip.Frames.Length>0 && clip.Frames.Length<=MaxFrames);
            Check(clip.X>=0 && clip.X<1 && clip.Y>=0 && clip.Y<1);
            long area=0;
            foreach(var src in clip.Frames)
            {
                Check(src!=null);Budget(src.PixelWidth,src.PixelHeight,1);
                area+=(long)src.PixelWidth*src.PixelHeight;
                Check(area<=MaxPixels);
            }
            int n=clip.Frames.Length;
            bool windows=frameBudget>0;
            int limit=Math.Min(windows?frameBudget:MaxBytes,(MaxBytes-4096)/n);
            int[] sizes=windows?WindowsSizes(clip,size,limit):new[]{size};
            if(n==1)return EncodeCursor(clip.Frames[0],sizes,clip.X,clip.Y,windows,false);
            int[] rates=new int[n];
            for(int i=0;i<n;i++)
            {
                int ms=clip.Ms!=null && clip.Ms.Length>i && clip.Ms[i]>0?clip.Ms[i]:100;
                rates[i]=Math.Max(1,(int)((Math.Min(3600000,ms)*60L+500)/1000));
            }
            // Windows rejects an ANI image offset beyond 64 KiB and may
            // ignore PNG entries mixed with DIBs. Use one format for the whole
            // animation. For incompressible frames retry with fewer tiers.
            while(true)
            {
                int last=6+16*sizes.Length;
                for(int j=0;j<sizes.Length-1;j++)last+=DibLength(sizes[j]);
                bool png=last>UInt16.MaxValue;
                var data=WriteAnimation(clip,sizes,rates,windows,png,limit);
                if(data!=null)return data;
                Check(sizes.Length>1);
                Array.Resize(ref sizes,sizes.Length-1);
            }
        }
        static byte[] WriteAnimation(Clip clip,int[] sizes,int[] rates,bool detail,bool png,int limit)
        {
            int n=rates.Length;
            using(var stream=new MemoryStream())
            using(var wr=new BinaryWriter(stream))
            {
                Four(wr,"RIFF");wr.Write(0);Four(wr,"ACON");
                Four(wr,"anih");wr.Write(36);wr.Write(36);wr.Write(n);wr.Write(n);wr.Write(0);wr.Write(0);
                wr.Write(32);wr.Write(1);wr.Write(rates[0]);wr.Write(1);
                Four(wr,"rate");wr.Write(4*n);foreach(int tick in rates)wr.Write(tick);
                Four(wr,"LIST");long at=stream.Position;wr.Write(0);Four(wr,"fram");
                for(int i=0;i<n;i++)
                {
                    var cur=EncodeCursor(clip.Frames[i],sizes,clip.X,clip.Y,detail,png);
                    if(cur==null || cur.Length>limit)return null;
                    Four(wr,"icon");wr.Write(cur.Length);wr.Write(cur);
                    if((cur.Length&1)!=0)wr.Write((byte)0);
                }
                int len=(int)stream.Length;
                stream.Position=at;wr.Write((int)(len-at-4));stream.Position=4;wr.Write(len-8);
                return stream.ToArray();
            }
        }
    }
}
