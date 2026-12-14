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
    internal void Verify(string home){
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
