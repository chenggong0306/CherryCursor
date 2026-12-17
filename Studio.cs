using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;

namespace CursorStudio {
 internal sealed partial class Studio : Window {
    readonly string folder;
    readonly Engine engine;
    readonly List<Theme> all;
    readonly Theme bundled;
    internal Theme focus;
    string active;
    int activeSize;
    bool night,selecting,working;
    readonly HashSet<string> unsynced=new HashSet<string>();
    readonly Grid ui;
    readonly Dictionary<Image,Clip> motion=new Dictionary<Image,Clip>(), thumbs=new Dictionary<Image,Clip>();
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly DispatcherTimer timer=new DispatcherTimer(),noteTimer=new DispatcherTimer();
    T Find<T>(string id) where T:class {return (T)ui.FindName(id);}
    Button ButtonAt(string name) {return Find<Button>(name);}
    void Command(string id,object obj,Action run){
        var b=ButtonAt(id);b.Content=obj;
        b.Click+=delegate{Try(run);};
    }
    internal Studio(string home,bool sandbox,string bundleDirectory=null) {
        folder=Path.Combine(home,"Themes");engine=new Engine(Path.Combine(home,"Windows"),sandbox);
        Title="樱桃光标";FontFamily=UI.Font;Foreground=UI.B(UI.Ink);FontSize=14;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Width=Math.Min(1100,SystemParameters.WorkArea.Width-16);
        Height=Math.Min(752,SystemParameters.WorkArea.Height-12);
        MinWidth=Math.Min(876,Width); MinHeight=Math.Min(590,Height);
        UseLayoutRounding=true;
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        ui=(Grid)App.Markup("Main.xaml");Content=ui;
        var chrome=new WindowChrome{CaptionHeight=36,ResizeBorderThickness=new Thickness(5),GlassFrameThickness=new Thickness(0),CornerRadius=new CornerRadius(0),UseAeroCaptionButtons=false};
        WindowChrome.SetWindowChrome(this,chrome);
        StateChanged+=delegate{ui.Margin=new Thickness(WindowState==WindowState.Maximized?7:0);};
        WindowChrome.SetIsHitTestVisibleInChrome(Find<StackPanel>("Caps"),true);
        WindowChrome.SetIsHitTestVisibleInChrome(ButtonAt("Guide"),true);
        var logo=Codec.Read(App.Raw(App.Data("Logo.png")),".png").Frames[0];
        Icon=logo;Find<Image>("Cherry").Source=logo;
        Command("Min",UI.Icon("min",15,UI.Muted,1.6),delegate{WindowState=WindowState.Minimized;});
        Command("Max",UI.Icon("max",15,UI.Muted,1.55),delegate{WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;});
        Command("Exit",UI.Icon("close",17,UI.Muted,1.6),Close);
        Command("Guide",UI.Icon("help",18,UI.Muted),Help);
        Command("Restore",UI.Pair("restore","恢复原光标","#55596B",13),delegate{Reset(false);});
        Command("SystemDefault",UI.Pair("win","Windows 默认","#55596B",13,16),delegate{Reset(true);});
        Command("Import",UI.Pair("plus","导入主题",UI.Red,14,18,true),Open);
        ButtonAt("Import").BorderBrush=UI.B("#F5D2DA");
        ButtonAt("Import").Background=UI.B("#FFFAFB");
        Command("Apply",UI.Pair("check","应用主题","White",14,19,true),ApplyNow);
        Command("BackgroundMode",UI.Icon("moon",17),delegate{night=!night;UpdateTiles();});
        Command("Export",UI.Pair("export","导出",UI.Ink,13,16),Export);
        Command("More",UI.Icon("more",20,UI.Muted,3.6),More);
        Find<StackPanel>("SizeTitle").Children.Add(UI.Pair("pointer","指针大小",UI.Ink,14,19,true));
        Find<Slider>("Sizing").ValueChanged+=(s,e)=>{
            if(selecting || focus==null)return;
            focus.Size=(int)Math.Round(e.NewValue);
            SyncButtons();
        };
        SizeChanged+=delegate{Find<ColumnDefinition>("SideWidth").Width=new GridLength(ActualWidth<960?192:226);};
        KeyDown+=(s,e)=>{
            if(e.Key==Key.F1) {Try(Help);e.Handled=true;}
            if(Keyboard.Modifiers!=ModifierKeys.Control)return;
            if(e.Key==Key.O)Try(Open);else if(e.Key==Key.E)Try(Export);else if(e.Key==Key.Enter)Try(ApplyNow);else return;
            e.Handled=true;
        };
        AllowDrop=true;
        DragOver+=(s,e)=>{e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
        Drop+=(s,e)=>{
           var files=e.Data.GetData(DataFormats.FileDrop) as string[];
           if(files==null || files.Length==0)return;
           if(files.Length>1){Note("请一次拖入一个主题，整套光标可以拖入文件夹。");return;}
           ImportFile(files[0]);
        };
        noteTimer.Interval=TimeSpan.FromSeconds(3.8);
        noteTimer.Tick+=delegate{noteTimer.Stop();Find<Border>("Toast").Visibility=Visibility.Collapsed;};
        bool legacy;
        active=engine.CurrentTheme(out legacy); activeSize=engine.CurrentSize;
        all=App.Builtins();
        string warning=null;
        if(bundleDirectory!=null) {
            try { bundled=Packs.Bundled(bundleDirectory); }
            catch(Exception e) {
                if(e is OutOfMemoryException || e is StackOverflowException)throw;
                warning="随包主题读取失败，请将整个 ZIP 解压到新文件夹再打开。";
                if(all.Count==0)throw new InvalidDataException(warning+"\n"+e.Message,e);
            }
        }
        if(all.Count==0 && bundled==null)
            throw new InvalidDataException("未找到随包主题。请先将 ZIP 全部解压，再打开解压目录里的「樱桃光标.exe」。\n请将程序、scheme.json 和 Cursors 文件夹放在一起。");
        int skipped;var custom=UserStore.Load(folder,out skipped);
        all.InsertRange(0,custom);
        if(bundled!=null){
            bundled.Size=Normalize(bundled.Size);
            all.Insert(0,bundled);
        }
        var current=all.FirstOrDefault(t=>t.Id==active);
        if(current!=null && activeSize>=32 && activeSize<=128){
            if(current.BuiltIn)current.Size=activeSize;
            if(legacy)unsynced.Add(current.Id);
            else if(!current.BuiltIn || current==bundled) {
                try { if(!engine.Matches(current.Encode()))unsynced.Add(current.Id); }
                catch(IOException){unsynced.Add(current.Id);}
                catch(UnauthorizedAccessException){unsynced.Add(current.Id);}
            }
        }
        Activated+=delegate{
            if(working)return;
            var previous=active;active=engine.CurrentId;activeSize=engine.CurrentSize;
            if(previous!=active)UpdateList();
            SyncButtons();
        };
        Select(bundled??current??all[0]);
        if(warning!=null) Note(warning);
        else if(skipped>0) Note("跳过了 "+skipped+" 个无法读取的本地主题。");
        timer.Interval=TimeSpan.FromMilliseconds(32);
        timer.Tick+=delegate{
           if(WindowState==WindowState.Minimized)return;
           long t=clock.ElapsedMilliseconds;
           Frame(motion,t);Frame(thumbs,t);
        };
        timer.Start();
        Closed+=delegate{timer.Stop();noteTimer.Stop();};
    }
    static void Frame(Dictionary<Image,Clip> images,long t){
        foreach(var p in images){var frame=p.Value.At(t);if(!Object.ReferenceEquals(frame,p.Key.Source))p.Key.Source=frame;}
    }
    void Note(string message){
        Find<TextBlock>("Message").Text=message;
        Find<Border>("Toast").Visibility=Visibility.Visible;noteTimer.Stop();noteTimer.Start();
    }
    void Try(Action run) {
        if(working)return;
        try{working=true;run();}
        catch(Exception e){MessageBox.Show(this,e.Message,"樱桃光标",MessageBoxButton.OK,MessageBoxImage.Information);}
        finally{working=false;}
    }
    void Select(Theme t){
        selecting=true;focus=t;
        try{
            noteTimer.Stop();Find<Border>("Toast").Visibility=Visibility.Collapsed;
            Find<TextBlock>("Heading").Text=t.Name;Find<TextBlock>("Heading").ToolTip=t.Name;
            Find<Slider>("Sizing").Value=t.Size;
            int movies=t.Items.Count(c=>c!=null && c.IsMovie);
            Find<TextBlock>("Kind").Text=movies>0 && movies<t.Count?movies+" 款动态":t.Animated?"动态":"静态";
            Find<TextBlock>("Kind").Foreground=UI.B(t.Animated?"#875800":"#636776");
            Find<Border>("KindBox").Background=UI.B(t.Animated?"#FFF1CA":"#E9EBF1");
            UpdateList();UpdateTiles();SyncButtons();
        }finally{selecting=false;}
    }
    void SyncButtons(){
        bool applied=focus.Id==active && activeSize==focus.Size && !unsynced.Contains(focus.Id);
        int missing=17-focus.Count;
        string hint=unsynced.Contains(focus.Id)?"点击「应用主题」更新系统指针":
            focus!=bundled?"点击图案可编辑":applied?"关闭窗口后仍可使用":"点右下角「应用主题」即可使用";
        Find<TextBlock>("Subtitle").Text=focus.Count+" 种指针"+(missing>0?"，另 "+missing+" 项使用系统默认":"")+"  ·  "+hint;
        var a=ButtonAt("Apply");
        a.Content=UI.Pair("check",applied?"已应用":"应用主题","White",14,18,true);
        a.Background=UI.B(applied?"#21865F":UI.Red);
        a.ToolTip=applied?"点击可重新应用":"将这套光标应用到 Windows   Ctrl+Enter";
        Find<TextBlock>("Measure").Text=focus.Size+" px";
        ButtonAt("Restore").IsEnabled=engine.HasBackup;
        ToolTipService.SetShowOnDisabled(ButtonAt("Restore"),true);
        ButtonAt("Restore").ToolTip=engine.HasBackup?"换回第一次应用之前的指针":"首次应用主题时会自动备份";
    }
    void UpdateList(){
        var list=Find<StackPanel>("Library");
        Find<TextBlock>("Count").Text=all.Count.ToString();
        list.Children.Clear();thumbs.Clear();
        foreach(var t in all) {
            bool sel=focus==t;
            var item=UI.Cols(45,-1,17);
            var c=t.Items[0]??t.Items.First(x=>x!=null);
            var im=UI.Img(c.Frames[0],38);
            im.HorizontalAlignment=HorizontalAlignment.Left;
            if(c.IsMovie)thumbs[im]=c;
            UI.Position(item,im);
            var words=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(4,0,0,0)};
            words.Children.Add(UI.Label(t.Name,14,sel?"#C32948":UI.Ink,sel));
            var sub=UI.Label((t.Animated?"动态":"静态")+"  ·  "+t.Count+" 种",11.5,sel?"#AD5766":UI.Muted);
            sub.Margin=new Thickness(0,3,0,0);
            words.Children.Add(sub);UI.Position(item,words,1);
            if(t.Id==active && !unsynced.Contains(t.Id))UI.Position(item,UI.Icon("check",16,"#219267",2.8),2);
            var b=UI.Btn(null,()=>Select(t),"Plain");
            b.Content=item;b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            b.Height=62;b.Margin=new Thickness(0,2,1,2);b.Padding=new Thickness(10,0,6,0);
            if(sel)b.Background=UI.B(UI.Pink);
            b.ToolTip=t.Name+" · "+t.Origin;
            list.Children.Add(b);
            if(sel && IsLoaded) b.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>b.BringIntoView()));
        }
    }
    void UpdateTiles(){
        var gallery=Find<UniformGrid>("Gallery");gallery.Children.Clear();motion.Clear();
        ButtonAt("BackgroundMode").Content=UI.Icon(night?"sun":"moon",18,UI.Ink);
        foreach(int slot in Slots.Layout){
            Clip clip=focus.Items[slot];
            var inner=UI.Rows(-1,31);
            if(clip!=null){
                var im=new Image{Source=clip.Frames[0],MaxWidth=88,MaxHeight=88,Margin=new Thickness(8,9,8,2),Stretch=Stretch.Uniform};
                RenderOptions.SetBitmapScalingMode(im,BitmapScalingMode.HighQuality);
                if(clip.IsMovie)motion.Add(im,clip);
                UI.Position(inner,im);
                if(clip.IsMovie){
                    var flag=UI.Icon("play",10,night?"#EFC4CE":"#D37586");
                    flag.HorizontalAlignment=HorizontalAlignment.Right;flag.VerticalAlignment=VerticalAlignment.Top;
                    flag.Margin=new Thickness(0,9,9,0);UI.Position(inner,flag);
                }
            }else{
                var empty=UI.Label("系统默认",12,night?"#C5C6CD":"#858998");
                empty.HorizontalAlignment=HorizontalAlignment.Center;
                UI.Position(inner,empty);
            }
            var name=UI.Label(Slots.Names[slot],13,night?"#F6F6FA":"#444856");
            name.HorizontalAlignment=HorizontalAlignment.Center;name.Margin=new Thickness(0,0,0,8);
            UI.Position(inner,name,0,1);
            int id=slot;
            var card=UI.Btn(null,delegate{Try(()=>EditSlot(id));});
            card.Padding=new Thickness(0);card.HorizontalContentAlignment=HorizontalAlignment.Stretch;card.VerticalContentAlignment=VerticalAlignment.Stretch;
            card.Content=inner;card.Margin=new Thickness(5);
            card.Background=UI.B(night?"#333543":"#FFFFFF");
            card.BorderBrush=UI.B(night?"#333543":"#E5E7ED");
            card.MouseEnter+=delegate{card.BorderBrush=UI.B("#E98294");};
            card.MouseLeave+=delegate{card.BorderBrush=UI.B(night?"#333543":"#E5E7ED");};
            card.ToolTip=Slots.Names[slot]+"  ·  "+(clip==null?"点击添加图案":(clip.IsMovie?clip.Frames.Length+" 帧  ·  ":"")+"替换图案或调整点击位置");
            gallery.Children.Add(card);
        }
        var test=UI.Btn(null,delegate{Try(TestDrive);},"Plain");
        test.Margin=new Thickness(5);
        var txt=UI.Label("试用指针",13,UI.Red,true);txt.Margin=new Thickness(0,8,0,0);
        var col=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        col.Children.Add(UI.Icon("test",28,UI.Red));col.Children.Add(txt);
        test.Content=col;test.Background=UI.B("#FFEBEF");test.ToolTip="在试用窗口中体验光标，无需应用到系统";
        gallery.Children.Add(test);
    }
 }
}
