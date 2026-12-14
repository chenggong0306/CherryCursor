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
[assembly: AssemblyVersion("1.0.0.0")]

namespace CursorStudio {
 internal static class App {
    internal static readonly string Home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CherryCursor");
    internal static Stream Data(string key) {return Assembly.GetExecutingAssembly().GetManifestResourceStream(key);}
    internal static byte[] Raw(Stream input) {
      using(input) using(var b=new MemoryStream()){input.CopyTo(b);return b.ToArray();}
    }
    internal static object Markup(string key){using(var s=Data(key))return XamlReader.Load(s);}
    internal static List<Theme> Builtins() {
      var ts=new List<Theme>();
      using(var z=new ZipArchive(Data("Builtins.zip"),ZipArchiveMode.Read)){
        var first=new Theme{Id="maruko",Name="樱桃小丸子"};
        var map=System.Text.Encoding.UTF8.GetString(Raw(z.GetEntry("maruko.txt").Open())).Split('\n');
        for(int i=0;i<17;i++){
            var c=Codec.Read(Raw(z.GetEntry(Slots.Keys[i]+".png").Open()),".png");
            var pt=map[i].Trim().Split(' ');
            c.X=Double.Parse(pt[0],CultureInfo.InvariantCulture);c.Y=Double.Parse(pt[1],CultureInfo.InvariantCulture);
            first.Items[i]=c;
        }
        ts.Add(first);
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
        if(!fresh){MessageBox.Show("樱桃光标已打开，请在原窗口中继续操作。","樱桃光标");return;}
        try {
           var app=Init();
           app.DispatcherUnhandledException+=(s,e)=>{e.Handled=true;MessageBox.Show(e.Exception.Message,"樱桃光标");};
           var shell=new Studio(Home,false);
           if(args.Length>0 && (File.Exists(args[0])||Directory.Exists(args[0])))
              shell.ContentRendered+=(s,e)=>shell.ImportFile(args[0]);
           app.Run(shell);
        } catch(Exception e){MessageBox.Show(e.GetBaseException().Message,"樱桃光标 · 启动失败");}
       }
    }
 }
}
