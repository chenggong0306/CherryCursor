using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Diagnostics;
namespace CursorStudio {
 internal sealed partial class Studio {
    internal void Snapshot(string name,double w,double h,int scale=1) {
        var size=new Size(w,h);
        ui.Measure(size);ui.Arrange(new Rect(size));ui.UpdateLayout();
        var bmp=new RenderTargetBitmap((int)w*scale,(int)h*scale,96*scale,96*scale,PixelFormats.Pbgra32);
        bmp.Render(ui);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
        using(var file=File.Create("qa/"+name+".png"))enc.Save(file);
    }
    static void Ensure(bool b,string text){if(!b)throw new InvalidOperationException(text);}
    static void VerifyDpi(string home) {
        var pixels=new byte[256*256*4];
        for(int p=0;p<pixels.Length;p+=4) {
            pixels[p]=(byte)(p/4%256);pixels[p+1]=(byte)(p/1024);
            pixels[p+3]=(byte)(pixels[p]<8?0:255);
        }
        var img=BitmapSource.Create(256,256,96,96,PixelFormats.Bgra32,null,pixels,1024);
        img.Freeze();
        var t=new Theme{Name="DPI",Id="dpi",Size=64};
        t.Items[0]=new Clip{Frames=new[]{img},Ms=new[]{100},X=1/16d,Y=1/8d};
        t.Items[3]=new Clip{Frames=new[]{img,img},Ms=new[]{100,250},X=.5,Y=.5};
        var engine=new Engine(Path.Combine(home,"dpi"),true);
        var files=t.Encode();
        var raw=files[0];
        int count=BitConverter.ToUInt16(raw,4);
        var sizes=new HashSet<int>();
        for(int j=0;j<count;j++){
            int p=6+16*j,n=raw[p]==0?256:raw[p];
            Ensure(sizes.Add(n) && raw[p+1]==raw[p],"duplicate or nonsquare variant");
            Ensure(BitConverter.ToUInt16(raw,p+4)==n/16 && BitConverter.ToUInt16(raw,p+6)==n/8,"variant hotspot");
        }
        Ensure(raw[6]==64 && sizes.IsSupersetOf(new[]{32,48,64,80,96,128,256}),"base size and DPI variants");
        var copy=new byte[pixels.Length];
        Codec.Read(raw,".cur").Frames[0].CopyPixels(copy,1024,0);
        Ensure(pixels.SequenceEqual(copy),"master changed");
        var path=Path.Combine(home,"dpi.zip");
        Packs.Export(t,path);
        var back=Packs.Import(path);
        Ensure(back.Size==64 && back.Items[0].Frames[0].PixelWidth==256 && back.Items[3].Frames.All(f=>f.PixelWidth==256)
            && back.Items[3].Ms.SequenceEqual(t.Items[3].Ms),"DPI pack roundtrip");
        foreach(int n in new[]{32,40,48,64,80,96,128}){
            t.Size=n;
            engine.Apply(t.Id,t.Name,n,t.Encode());
            Ensure(engine.CurrentSize==n,"size independent of master");
        }
        engine.Restore();
        var longClip=new Clip{Frames=Enumerable.Repeat(img,128).ToArray()};
        var longAni=Codec.WriteForWindows(longClip,128);
        Ensure(longAni.Length<=32*1024*1024 && Codec.Read(longAni,".ani").Frames.Length==128,"long ANI budget");
        Console.WriteLine("OK multi-size, hotspots, lossless master, ZIP, animation timings and 128-frame limit");
    }
    static void VerifyAdjacentTheme(string home) {
        // Use a freshly exported mixed theme in a different directory from the app and the library.
        var dir=Path.Combine(home,"解压目录 with spaces");
        Directory.CreateDirectory(Path.Combine(dir,"Cursors"));
        var profile=Path.Combine(home,"buyer");
        Ensure(Packs.Bundled(dir)==null,"no manifest, no startup import");
        using(var z=new System.IO.Compression.ZipArchive(File.OpenRead(Path.Combine(home,"milk.zip")))){
            foreach(var entry in z.Entries)
                using(var src=entry.Open())
                using(var dst=File.Create(Path.Combine(dir,entry.FullName)))src.CopyTo(dst);
        }
        var original=new Studio(profile,true);
        original.ApplyNow();
        var activeBefore=original.engine.CurrentId;
        original.Close();
        var marker=Directory.GetFiles(Path.Combine(profile,"Windows"),"theme.txt",SearchOption.AllDirectories).Single();
        File.WriteAllLines(marker,File.ReadAllLines(marker).Take(3).ToArray());
        var legacy=new Studio(profile,true);
        Ensure(legacy.focus.Id==activeBefore && legacy.unsynced.Contains(activeBefore),"legacy needs reapply");
        legacy.Close();
        var first=new Studio(profile,true,dir);
        var t=first.focus;
        Ensure(t==first.bundled && t==first.all[0] && t.BuiltIn && t.Animated && t.Size==128,"bundled selection");
        Ensure(first.engine.CurrentId==activeBefore && activeBefore!=t.Id,"launch must not apply");
        first.Find<Slider>("Sizing").Value=48;
        first.ApplyNow();
        Ensure(first.engine.Matches(t.Encode()),"applied bundle");
        first.Close();
        var again=new Studio(profile,true,dir);
        Ensure(again.focus.Id==t.Id && again.focus.Size==48 && !again.unsynced.Contains(t.Id),"bundle restart");
        Ensure(again.all.Count==first.all.Count && !Directory.Exists(Path.Combine(profile,"Themes")),"no duplicate themes");
        again.engine.Restore();
        again.Close();
        string manifest=Path.Combine(dir,"scheme.json");
        string body=File.ReadAllText(manifest);
        File.WriteAllText(manifest,body.Replace("Cursors/","../Cursors/"));
        bool rejected=false;
        try{Packs.Bundled(dir);}catch(InvalidDataException){rejected=true;}
        Ensure(rejected,"no path traversal or guessing missing roles");
        File.WriteAllText(manifest,"{}");
        var fallback=new Studio(profile,true,dir);
        Ensure(fallback.bundled==null && fallback.focus.Id=="maruko","regular app survives unrelated manifest");
        fallback.Close();
        Console.WriteLine("OK adjacent theme, preview only, restart, restore, malformed and missing files");
    }
    internal void Verify(string home){
        Directory.CreateDirectory(home);
        VerifyDpi(home);
        Snapshot("main",1100,752);
        Snapshot("high-dpi",1100,752,2);
        const int builtins=7;
        Ensure(all.Count==builtins && focus.Count==17 && focus.Id=="maruko","Initial state");
        var menu=Find<StackPanel>("Library");
        ((Button)menu.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var dog=focus;
        Ensure(dog.Id=="dog" && dog.BuiltIn && !dog.Animated && dog.Count==17 && dog.Size==48 && !engine.HasBackup,"Dog theme");
        Ensure(dog.Items.All(c=>c.X>=0 && c.X<1 && c.Y>=0 && c.Y<1),"Dog hotspots");
        Snapshot("dog",1100,752);
        new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle();
        ((Button)menu.Children[all.FindIndex(t=>t.Id=="milk")]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Ensure(focus.Id=="milk" && !engine.HasBackup,"theme select must not install");
        ButtonAt("BackgroundMode").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Ensure(night,"background toggle");
        ButtonAt("BackgroundMode").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Find<Slider>("Sizing").Value=64;
        ButtonAt("Apply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Ensure(engine.CurrentId=="milk" && engine.CurrentSize==64,"apply button");
        engine.Restore(); active=null;
        foreach(var t in all.ToArray()){
            Select(t);
            if(t.Id=="milk"){Snapshot("milk",1100,752);night=true;UpdateTiles();Snapshot("night",900,598);night=false;UpdateTiles();}
            List<Cursor> cursors;
            var w=Trial(out cursors);
            Ensure(cursors.Count>0,"preview cursors missing");
            w.Close();
            foreach(var c in cursors)c.Dispose();
            Console.WriteLine("OK preview "+t.Id+" "+t.Count+" pointers; frames="+t.Items.Where(x=>x!=null).Sum(x=>x.Frames.Length));
            foreach(int size in new[]{32,48,80,128}){
                Find<Slider>("Sizing").Value=size;
                ApplyNow();
                Ensure(engine.CurrentId==t.Id && engine.CurrentSize==size && engine.HasBackup,"Mock apply "+t.Name);
            }
            var path=Path.Combine(home,t.Id+".zip");
            Packs.Export(t,path);
            var imported=Packs.Import(path);
            Ensure(imported.Count==t.Count && t.Animated==imported.Animated && t.Size==imported.Size,"Export mismatch");
        }
        VerifyAdjacentTheme(home);
        engine.Reset();Ensure(engine.HasBackup && engine.CurrentId==null,"reset");
        engine.Restore();Ensure(!engine.HasBackup && engine.CurrentId==null,"restore");
        var one=App.Builtins()[0].Fork("我的小丸子");
        SaveNew(one);
        Ensure(all.Count==builtins+1 && focus.Id==one.Id,"Clone");
        ApplyNow();
        Ensure(engine.Matches(one.Encode()),"loaded image identity");
        var changed=one.Fork("编辑过的小丸子");
        changed.Id=one.Id;changed.Items[0]=one.Items[1];
        Ensure(!engine.Matches(changed.Encode()),"edited image comparison");
        UserStore.Save(folder,changed);
        var second=new Studio(home,true);
        Ensure(second.focus.Id==one.Id && second.unsynced.Contains(one.Id),"unsaved application marker");
        second.Close();
        engine.Restore();
        var personal=dog.Fork("大笨狗 · 完整17项");
        personal.Size=64;
        SaveNew(personal);
        string sample=Path.Combine(home,"奶茶鼠.cape");
        using(var z=new System.IO.Compression.ZipArchive(App.Data("Builtins.zip"),System.IO.Compression.ZipArchiveMode.Read))
            File.WriteAllBytes(sample,App.Raw(z.GetEntry("milk.cape").Open()));
        ImportPath(sample);
        Ensure(focus.Animated && all.Count==builtins+3,"Cape");
        var other=new Studio(home,true);
        Ensure(other.all.Count==builtins+3 && other.all.Any(t=>t.Id==focus.Id && t.Animated),"Restart");
        Ensure(other.all.Any(t=>t.Id==personal.Id && !t.BuiltIn && t.Name==personal.Name && t.Size==64)
            && other.all.Any(t=>t.Id=="dog" && t.BuiltIn && t.Size==48),"Custom and built-in Dog themes coexist");
        other.Close();
        Console.WriteLine("OK signed-off: "+builtins+" themes x 4 sizes, previews, exports + reimports, reset, restore, custom copies, .cape import and persistence.");
    }
 }
 class Validation {
    [STAThread] public static int Main(){
        try{
           var watch=Stopwatch.StartNew();
           var app=App.Init();
           app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
           var dir=Path.GetFullPath("qa/test-"+Guid.NewGuid().ToString("N"));
           var studio=new Studio(dir,true);
           Console.WriteLine("Startup ms "+watch.ElapsedMilliseconds);
           studio.Verify(dir);studio.Close();
           Console.WriteLine("All OK, elapsed ms "+watch.ElapsedMilliseconds);
           return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
 }
}
