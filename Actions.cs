using System;
using System.IO;
using System.Linq;
using System.ComponentModel;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace CursorStudio {
 internal sealed partial class Studio {
    const string Filters="可导入的主题与光标|*.cape;*.zip;*.inf;*.cur;*.ani;*.png;*.gif;*.ico;scheme.json|主题包|*.cape;*.zip;*.inf;scheme.json|单个指针或图片|*.cur;*.ani;*.png;*.gif;*.ico";
    string Clean(string title, Theme ignore=null) {
        var s=new String((title??"").Where(c=>!Char.IsControl(c)).Take(44).ToArray()).Trim();
        if(s=="")s="我的主题";
        string n=s;int k=2;
        while(all.Any(t=>t!=ignore && String.Equals(t.Name,n,StringComparison.OrdinalIgnoreCase)))n=s+" ("+(k++)+")";
        return n;
    }
    void Open() {
        var dlg=new OpenFileDialog{Title="导入光标主题或图片",Filter=Filters,Multiselect=false,CheckFileExists=true};
        if(dlg.ShowDialog(this)==true)ImportPath(dlg.FileName);
    }
    internal void ImportFile(string file){Try(()=>ImportPath(file));}
    void ImportPath(string file){
        var t=Packs.Import(file);
        t.Name=Clean(t.Name);t.Size=Normalize(t.Size);
        SaveNew(t);
        Note(t.Count==1?"已存入主题库。点击图案可调整点击位置。":"已导入 "+t.Name+"，点击「应用主题」后生效。");
    }
    static int Normalize(int n){return Math.Max(32,Math.Min(128,8*(int)Math.Round(n/8.0)));}
    void SaveNew(Theme item){
        item.Id=Guid.NewGuid().ToString("N");item.BuiltIn=false;
        UserStore.Save(folder,item);all.Insert(0,item);Select(item);
    }
    void Export() {
        var safe=new string(focus.Name.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c).ToArray());
        var save=new SaveFileDialog{Title="导出 Windows 光标包",FileName=safe+"-"+focus.Size+"px.zip",DefaultExt=".zip",Filter="Windows 光标包|*.zip",OverwritePrompt=true};
        if(save.ShowDialog(this)!=true)return;
        Packs.Export(focus,save.FileName); Note("已导出 ZIP 光标包，可在其他电脑上导入。");
    }
    void EditSlot(int id){
        Clip updated;
        if(!SlotEditor.Edit(this,id,focus.Items[id],focus.BuiltIn,out updated))return;
        var next=focus.Fork(focus.Name);
        next.Items[id]=updated;
        if(next.Count==0) {Note("主题至少要保留一个指针。");return;}
        if(focus.BuiltIn) {
            next.Name=Clean(focus.Name+" · 自定义");
            SaveNew(next);Note("已另存为自定义主题，内置主题保持原样。");
        }else{
            next.Id=focus.Id;
            UserStore.Save(folder,next);
            if(active==next.Id)unsynced.Add(next.Id);
            all[all.IndexOf(focus)]=next; Select(next);Note("已保存。点击「应用主题」后生效。");
        }
    }
    void More() {
        var menu=new ContextMenu{MinWidth=162,FontFamily=UI.Font,FontSize=14,Padding=new Thickness(3)};
        Action<string,Action> add=(label,action)=>{
            var mi=new MenuItem{Header=label,Height=36};
            mi.Click+=delegate{Try(action);};menu.Items.Add(mi);
        };
        add("复制主题",delegate{
            var name=UI.Ask(this,"复制主题",Clean(focus.Name+" · 副本"));
            if(name!=null){SaveNew(focus.Fork(Clean(name)));Note("已保存主题副本。");}
        });
        if(!focus.BuiltIn){
            add("重命名",delegate{
                var name=UI.Ask(this,"重命名主题",focus.Name);
                if(name==null)return;
                var renamed=focus.Fork(Clean(name,focus));renamed.Id=focus.Id;
                UserStore.Save(folder,renamed);all[all.IndexOf(focus)]=renamed;Select(renamed);
            });
            add("删除主题",delegate{
                if(active==focus.Id){Note("请先应用其他主题或恢复原光标。");return;}
                if(MessageBox.Show(this,"确认从本机主题库删除「"+focus.Name+"」？原始导入文件会保留。","删除主题",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                UserStore.Remove(folder,focus);all.Remove(focus);Select(all[0]);Note("已从主题库移除。");
            });
        }
        menu.Items.Add(new Separator());
        add("从文件夹导入…",delegate{
            using(var pick=new System.Windows.Forms.FolderBrowserDialog{Description="选择包含光标文件的主题目录",ShowNewFolderButton=false}){
                if(pick.ShowDialog(new WinOwner(this))==System.Windows.Forms.DialogResult.OK)ImportPath(pick.SelectedPath);
            }
        });
        menu.PlacementTarget=ButtonAt("More");menu.Placement=PlacementMode.Bottom;menu.IsOpen=true;
    }
    sealed class WinOwner : System.Windows.Forms.IWin32Window{
        public IntPtr Handle{get;private set;}
        public WinOwner(Window w){Handle=new System.Windows.Interop.WindowInteropHelper(w).Handle;}
    }
    internal void ApplyNow(){
        if(!focus.BuiltIn) UserStore.Save(folder,focus);
        var set=focus.Encode();
        engine.Apply(focus.Id,focus.Name,focus.Size,set);
        active=focus.Id;activeSize=focus.Size;unsynced.Clear();
        UpdateList();SyncButtons();Note("已应用「"+focus.Name+"」 · "+activeSize+" px");
    }
    void Reset(bool defaults){
        string question=defaults?"切换到 Windows 默认光标？\n已保存的原方案仍可恢复。":"换回第一次使用樱桃光标前的指针和大小？";
        if(MessageBox.Show(this,question,defaults?"Windows 默认":"恢复原光标",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
        if(defaults)engine.Reset();else engine.Restore();
        active=null;unsynced.Clear();UpdateList();SyncButtons();Note(defaults?"已切换至 Windows 默认光标。":"已恢复原光标和大小。");
    }
    void Help(){
        var d=UI.Dialog(this,"使用说明",554,480);
        var stack=new StackPanel{Margin=new Thickness(26,19,26,20)};
        stack.Children.Add(UI.Label("樱桃光标   "+typeof(App).Assembly.GetName().Version.ToString(3),22,UI.Ink,true));
        Action<string,string> item=(title,text)=>{
            var head=UI.Label(title,14,UI.Red,true);head.Margin=new Thickness(0,16,0,5);stack.Children.Add(head);
            var desc=UI.Label(text,13,"#495062");desc.LineHeight=22;desc.TextWrapping=TextWrapping.Wrap;stack.Children.Add(desc);
        };
        item("切换与试用","选中主题后，先点右下角的「试用指针」。要在 Windows 里使用，选好大小再点「应用主题」。关闭本程序后仍然生效。");
        item("导入与编辑","把一套光标文件夹、ZIP、INF、含 PNG 的 .cape 或单个 CUR、ANI、PNG、GIF 拖入窗口。点击任意图案可替换图片、设置点击位置。内置主题的编辑会另存为副本。");
        item("动画与大小","「大笨狗」有 17 种静态指针，选文字、悬停链接时会换图。想在停下时也看见动画，可选「奶茶鼠 2.0」或「轻松熊」。缺少的指针使用系统默认。显示缩放会影响大小，部分软件和远程桌面会显示自己的指针。");
        item("保存与恢复","导出得到含 CUR / ANI 的 Windows ZIP 包。应用前会备份原光标，点击「恢复原光标」可切回。使用中的文件保存在 %LOCALAPPDATA%\\CherryCursor，请先恢复再移除。");
        d.Content=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=stack};d.ShowDialog();
    }
    internal Window Trial(out List<Cursor> handles){
        var d=UI.Dialog(this,"试用指针 · "+focus.Name,580,445);
        var resources=new List<Cursor>();handles=resources;
        var panel=UI.Rows(53,0,-1,55);
        panel.Margin=new Thickness(23,5,23,8);
        UI.Position(panel,UI.Label("移动鼠标，看看指针怎么变",20,UI.Ink,true));
        UI.Position(panel,UI.Label("仅在下方区域试用，不会更改你的系统光标。",13,UI.Muted),0,1);
        var grid=new UniformGrid{Columns=3,Rows=3,Margin=new Thickness(-4,15,-4,12)};
        UI.Position(panel,grid,0,2);
        var slots=new[]{0,5,14,4,3,7,9,8,12};
        var sys=new[]{Cursors.Arrow,Cursors.IBeam,Cursors.Hand,Cursors.Cross,Cursors.Wait,Cursors.No,Cursors.SizeWE,Cursors.SizeNS,Cursors.SizeAll};
        string[] labels={"普通指针","选取这段文字","链接选择","十字定位","正在等待","不可用","↔  左右调整","↕  上下调整","✥  移动"};
        for(int j=0;j<slots.Length;j++){
            var clip=focus.Items[slots[j]];
            var label=UI.Label(labels[j],14,j==2?"#3567A6":UI.Ink);
            if(j==2)label.TextDecorations=TextDecorations.Underline;
            label.HorizontalAlignment=HorizontalAlignment.Center;
            var box=UI.Box(label,j%2==0?"#F5F6FA":"#FFF0F2",10);
            box.Margin=new Thickness(4);box.ToolTip=null;
            if(clip!=null){
                using(var mem=new MemoryStream(Codec.Write(clip,focus.Size))){
                    // The file is already encoded at the chosen size. Do not request LR_DEFAULTSIZE.
                    var cur=new Cursor(mem,false);resources.Add(cur);box.Cursor=cur;
                }
            }else{box.Cursor=sys[j];label.Foreground=UI.B(UI.Muted);label.Text+=" · 默认";}
            grid.Children.Add(box);
        }
        var ok=UI.Btn("完成",delegate{d.Close();},"Hero");ok.HorizontalAlignment=HorizontalAlignment.Right;
        UI.Position(panel,ok,0,3);UI.Position(panel,UI.Label("基准大小  "+focus.Size+" px",13,UI.Muted),0,3);
        d.Content=panel;return d;
    }
    void TestDrive(){
        List<Cursor> handles=null;
        try{Trial(out handles).ShowDialog();}
        finally{if(handles!=null) foreach(var h in handles)h.Dispose();}
    }
 }
}
