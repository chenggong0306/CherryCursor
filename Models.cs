using System;
using System.IO;
using System.Windows.Media.Imaging;
using System.Linq;

namespace CursorStudio {
 internal sealed class Clip {
    public BitmapSource[] Frames;
    public int[] Ms;
    public double X,Y;
    internal Clip Copy(){return (Clip)MemberwiseClone();}
    internal bool IsMovie {get{return Frames!=null&&Frames.Length>1;}}
    internal BitmapSource At(long tick) {
        if(!IsMovie) return Frames[0];
        var total=(long)0;
        foreach(int ms in Ms) total+=Math.Max(10,ms);
        tick%=Math.Max(1,total);
        for(int i=0;i<Frames.Length;i++){
            tick-=Math.Max(10,Ms[i]);
            if(tick<0) return Frames[i];
        }
        return Frames[0];
    }
 }
 internal sealed class Theme {
    public string Name,Id;
    public Clip[] Items=new Clip[17];
    public int Size=48;
    public bool BuiltIn;
    public string Origin="";
    public bool Animated {get{return Items.Any(c=>c!=null&&c.IsMovie);}}
    public int Count {get{return Items.Count(x=>x!=null);}}
    public Theme Fork(string name) {
        return new Theme{Name=name,Size=Size,Items=(Clip[])Items.Clone(),Origin="自定义"};
    }
    public byte[] EncodeSlot(Clip clip) {
        // Keep exports inside the pack reader's 160 MiB uncompressed limit.
        // Reserve 16 MiB for stills, RIFF headers and the manifest.
        int frames=Items.Where(c=>c!=null && c.IsMovie).Sum(c=>c.Frames.Length);
        return Codec.WriteForWindows(clip,Size,144*1024*1024/Math.Max(1,frames));
    }
    public byte[][] Encode() {
        return Items.Select(c=>c==null?null:EncodeSlot(c)).ToArray();
    }
 }
 internal static class Slots {
    internal static readonly string[] Keys="Arrow Help AppStarting Wait Crosshair IBeam NWPen No SizeNS SizeWE SizeNWSE SizeNESW SizeAll UpArrow Hand Pin Person".Split(' ');
    internal static readonly string[] Names="正常选择 帮助选择 后台运行 忙碌 精确选择 文本选择 手写 不可用 垂直调整 水平调整 对角调整一 对角调整二 移动 候选选择 链接选择 位置选择 人员选择".Split(' ');
    internal static readonly int[] Layout={0,5,14,1,2,3,4,6,7,12,13,15,8,9,10,11,16};
 }
}
