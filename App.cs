using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media.Imaging;

[assembly: AssemblyTitle("樱桃光标")]
[assembly: AssemblyDescription("Windows 光标主题管理器")]
[assembly: AssemblyProduct("樱桃光标")]
[assembly: AssemblyVersion("1.1.2.0")]

namespace CursorStudio {
 internal static class App {
    internal static readonly string Home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CherryCursor");
    internal static Stream Data(string key) {return Assembly.GetExecutingAssembly().GetManifestResourceStream(key);}
    internal static byte[] Raw(Stream input) {
      using(input) using(var b=new MemoryStream()){input.CopyTo(b);return b.ToArray();}
    }
    internal static object Markup(string key){using(var s=Data(key))return XamlReader.Load(s);}
    static Theme PngTheme(ZipArchive z,string id,string name,string prefix,string points) {
      var theme=new Theme{Id=id,Name=name};
      using(var reader=new StreamReader(z.GetEntry(prefix+points).Open())){
        for(int i=0;i<Slots.Keys.Length;i++){
          var c=Codec.Read(Raw(z.GetEntry(prefix+Slots.Keys[i]+".png").Open()),".png");
          var pt=reader.ReadLine().Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries);
          c.X=Double.Parse(pt[0],CultureInfo.InvariantCulture);
          c.Y=Double.Parse(pt[1],CultureInfo.InvariantCulture);
          theme.Items[i]=c;
        }
      }
      return theme;
    }
    internal static List<Theme> Builtins() {
      var ts=new List<Theme>();
      var resource=Data("Builtins.zip");
      if(resource==null)return ts; // The single-theme build ships its artwork beside the EXE.
      using(var z=new ZipArchive(resource,ZipArchiveMode.Read)){
        ts.Add(PngTheme(z,"maruko","樱桃小丸子","","maruko.txt"));
        ts.Add(PngTheme(z,"dog","大笨狗","dog/","points.txt"));
        string[] keys={"milk","bear","miffy","girls","naiwa"}, names={"奶茶鼠 2.0","轻松熊","米菲 Miffy","飞天小女警","奶蛙"};
        for(int i=0;i<keys.Length;i++) {
            var t=Cape.Read(Raw(z.GetEntry(keys[i]+".cape").Open()));
            t.Id=keys[i]; t.Name=names[i];ts.Add(t);
        }
        foreach(var t in ts){t.BuiltIn=true; t.Origin="内置"; t.Size=48;}
      }
      return ts;
    }
    internal static Application Init() {
        var app=new Application();
        app.Resources=(ResourceDictionary)Markup("Styles.xaml");
        return app;
    }
    [STAThread] static void Main(string[] args) {
       bool fresh;
       using(var mutex=new Mutex(true,@"Local\CherryCursorDeskV1",out fresh)){
        if(!fresh){MessageBox.Show("樱桃光标已打开。要打开另一套随包主题，请先关闭原窗口，再双击新文件夹里的樱桃光标。","樱桃光标");return;}
        try {
           var app=Init();
           app.DispatcherUnhandledException+=(s,e)=>{e.Handled=true;MessageBox.Show(e.Exception.Message,"樱桃光标");};
           var shell=new Studio(Home,false,AppDomain.CurrentDomain.BaseDirectory);
           if(args.Length>0 && (File.Exists(args[0])||Directory.Exists(args[0])))
              shell.ContentRendered+=(s,e)=>shell.ImportFile(args[0]);
           app.Run(shell);
        } catch(Exception e){MessageBox.Show(e.GetBaseException().Message,"樱桃光标 · 启动失败");}
       }
    }
 }
}
