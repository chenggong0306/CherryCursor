using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace CursorStudio
{
    internal static class SlotEditor
    {
        public static bool Edit(Window owner,int index,Clip original,bool builtin,out Clip result)
        {
            var editor=new Editor(owner,index,original,builtin);
            bool saved=editor.Dialog.ShowDialog()==true;
            result=saved ? editor.Board.Item : null;
            return saved;
        }

        // Rendering and pointer hit testing share exactly the same content rectangle.
        // This keeps non-square text cursors and letterboxed images aligned.
        sealed class Surface : FrameworkElement
        {
            internal Clip Item;
            internal BitmapSource Picture;
            internal Action Changed;
            readonly DrawingBrush checks;
            internal Surface()
            {
                Cursor=Cursors.Cross; Focusable=true;
                RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);
                var tile=new DrawingGroup();
                using(var context=tile.Open()) {
                    context.DrawRectangle(Brushes.White,null,new Rect(0,0,24,24));
                    context.DrawRectangle(UI.B("#F1F2F6"),null,new Rect(0,0,12,12));
                    context.DrawRectangle(UI.B("#F1F2F6"),null,new Rect(12,12,12,12));
                }
                checks=new DrawingBrush(tile){TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,
                    Viewport=new Rect(0,0,24,24)};
                checks.Freeze();
            }
            Rect ContentRect()
            {
                double w=Picture.PixelWidth,h=Picture.PixelHeight;
                double factor=Math.Min((Math.Max(ActualWidth,45)-44)/w,(Math.Max(ActualHeight,45)-44)/h);
                return new Rect((ActualWidth-w*factor)/2,(ActualHeight-h*factor)/2,w*factor,h*factor);
            }
            protected override void OnRender(DrawingContext dc)
            {
                if(ActualWidth<2 || ActualHeight<2) return;
                Brush edge=IsKeyboardFocused ? UI.B("#F58093") : UI.B(UI.Line);
                dc.DrawRoundedRectangle(UI.B("#F7F8FB"),new Pen(edge,1),
                    new Rect(.5,.5,ActualWidth-1,ActualHeight-1),14,14);
                if(Picture==null || Item==null) return;
                Rect r=ContentRect();
                dc.DrawRectangle(checks,new Pen(UI.B(UI.Line),1),r);
                dc.DrawImage(Picture,r);
                double x=r.Left+Item.X*r.Width,y=r.Top+Item.Y*r.Height;
                var center=new Point(x,y);
                for(int i=0;i<2;i++) {
                    var pen=new Pen(i==0?Brushes.White:UI.B(UI.Red),i==0?4:1.8) {
                        StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round
                    };
                    dc.DrawEllipse(null,pen,center,7,7);
                    dc.DrawLine(pen,new Point(x-13,y),new Point(x-4,y));
                    dc.DrawLine(pen,new Point(x+4,y),new Point(x+13,y));
                    dc.DrawLine(pen,new Point(x,y-13),new Point(x,y-4));
                    dc.DrawLine(pen,new Point(x,y+4),new Point(x,y+13));
                }
                dc.DrawEllipse(UI.B(UI.Red),new Pen(Brushes.White,1),center,2,2);
            }
            internal void SetPoint(double x,double y)
            {
                if(Item==null) return;
                Item.X=Math.Min(.999999,Math.Max(0,x));
                Item.Y=Math.Min(.999999,Math.Max(0,y));
                InvalidateVisual(); Changed();
            }
            void Drag(Point p) {
                if(Picture==null) return;
                Rect r=ContentRect();
                SetPoint((p.X-r.Left)/r.Width,(p.Y-r.Top)/r.Height);
            }
            protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
            {
                if(Picture==null) return;
                Focus(); CaptureMouse(); Drag(e.GetPosition(this)); e.Handled=true;
            }
            protected override void OnMouseMove(MouseEventArgs e)
            {
                if(IsMouseCaptured && e.LeftButton==MouseButtonState.Pressed) Drag(e.GetPosition(this));
            }
            protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
            {
                if(!IsMouseCaptured) return;
                ReleaseMouseCapture(); e.Handled=true;
            }
            protected override void OnIsKeyboardFocusedChanged(DependencyPropertyChangedEventArgs e)
            {
                base.OnIsKeyboardFocusedChanged(e); InvalidateVisual();
            }
            protected override void OnKeyDown(KeyEventArgs e)
            {
                if(Item==null || Picture==null) return;
                int dx=e.Key==Key.Left ? -1 : e.Key==Key.Right ? 1 : 0;
                int dy=e.Key==Key.Up ? -1 : e.Key==Key.Down ? 1 : 0;
                if(dx==0 && dy==0) return;
                SetPoint(Item.X+(double)dx/Picture.PixelWidth,Item.Y+(double)dy/Picture.PixelHeight);
                e.Handled=true;
            }
        }

        sealed class Editor
        {
            internal readonly Window Dialog;
            internal readonly Surface Board=new Surface();
            readonly Stopwatch clock=new Stopwatch();
            readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(20)};
            readonly Clip original;
            readonly Button play,clear,corner,center,save,empty;
            readonly TextBlock info=UI.Label("",13,UI.Muted);
            readonly TextBlock posX=UI.Label("",14,UI.Ink,true), posY=UI.Label("",14,UI.Ink,true);

            internal Editor(Window owner,int index,Clip source,bool builtin)
            {
                original=source;
                Dialog=UI.Dialog(owner,"编辑光标",642,488);
                Dialog.Width=Math.Min(Dialog.Width,SystemParameters.WorkArea.Width-10);
                var wrap=new Viewbox{Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly};
                var layout=UI.Rows(52,294,70);
                layout.Width=586; layout.Height=416;
                wrap.Child=layout;
                Dialog.Content=wrap;

                var header=UI.Cols(-1,0,0);
                UI.Position(header,UI.Label(Slots.Names[index],21,UI.Ink,true));
                UI.Position(header,info,1);
                play=UI.Btn("暂停预览",Toggle);
                play.Padding=new Thickness(11,5,11,5); play.VerticalAlignment=VerticalAlignment.Center;
                UI.Gap(play,12); UI.Position(header,play,2);
                UI.Position(layout,header);

                var body=UI.Cols(348,24,-1);
                var stage=new Grid();
                stage.Children.Add(Board);
                empty=UI.Btn("",Pick,"Plain");
                empty.Content=UI.Pair("plus","选择或拖入图案",UI.Red,15,19,true);
                stage.Children.Add(empty);
                UI.Position(body,stage);
                UI.Position(layout,body,0,1);
                var tools=UI.Rows(41,30,16,23,24,9,43,10,37,-1,33);
                UI.Position(body,tools,2);
                var replace=UI.Btn("",Pick);
                replace.Content=UI.Pair("folder","更换图案",UI.Ink,14,17,true);
                UI.Position(tools,replace);
                var formats=UI.Label("CUR  ·  ANI  ·  PNG  ·  GIF  ·  ICO",12,UI.Muted);
                formats.HorizontalAlignment=HorizontalAlignment.Center;
                UI.Position(tools,formats,0,1);
                UI.Position(tools,UI.Label("点击位置",15,UI.Ink,true),0,3);
                UI.Position(tools,UI.Label("点击或拖动十字，方向键微调",13,UI.Muted),0,4);
                var coords=UI.Cols(-1,1,-1);
                posX.HorizontalAlignment=posY.HorizontalAlignment=HorizontalAlignment.Center;
                UI.Position(coords,posX);
                UI.Position(coords,new Border{Background=UI.B("#E3E5EB"),Margin=new Thickness(0,11,0,11)},1);
                UI.Position(coords,posY,2);
                UI.Position(tools,UI.Box(coords,"#F6F7F9",9),0,6);
                var actions=UI.Cols(-1,10,-1);
                corner=UI.Btn("左上角",delegate{Board.SetPoint(0,0); Board.Focus();});
                center=UI.Btn("居中",delegate{Board.SetPoint(.5,.5); Board.Focus();});
                UI.Position(actions,corner);
                UI.Position(actions,center,2);
                UI.Position(tools,actions,0,8);
                clear=UI.Btn("",delegate{SetClip(null);},"Plain");
                clear.Content=UI.Pair("restore","改用系统默认",UI.Muted,13,16);
                UI.Position(tools,clear,0,10);

                var footer=UI.Cols(-1,82,10,98);
                footer.Height=42; footer.VerticalAlignment=VerticalAlignment.Bottom;
                UI.Position(footer,UI.Label(builtin?"保存时会创建副本，保留内置主题。":"更改只影响当前这一项。",13,UI.Muted));
                var cancel=UI.Btn("取消",delegate{Dialog.DialogResult=false;});
                cancel.IsCancel=true; UI.Position(footer,cancel,1);
                save=UI.Btn("保存",delegate{Dialog.DialogResult=true;},"Hero");
                save.IsDefault=true; UI.Position(footer,save,3);
                UI.Position(layout,footer,0,2);

                Board.Changed=UpdatePosition;
                timer.Tick+=delegate{ShowFrame();};
                Dialog.AllowDrop=true;
                Dialog.PreviewDragOver+=delegate(object sender,DragEventArgs e){
                    e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;
                    e.Handled=true;
                };
                Dialog.PreviewDrop+=delegate(object sender,DragEventArgs e){
                    e.Handled=true;
                    var files=e.Data.GetData(DataFormats.FileDrop) as string[];
                    if(files==null || files.Length!=1) { Warn("请一次拖入一个图案。"); return; }
                    Load(files[0]);
                };
                Dialog.Closed+=delegate{timer.Stop();clock.Stop();};
                SetClip(source==null?null:source.Copy());
            }

            void UpdatePosition()
            {
                Clip c=Board.Item;
                posX.Text=c==null?"X   —":"X   "+(int)(c.X*Board.Picture.PixelWidth+1e-9)+" px";
                posY.Text=c==null?"Y   —":"Y   "+(int)(c.Y*Board.Picture.PixelHeight+1e-9)+" px";
                save.IsEnabled=c==null ? original!=null : original==null ||
                    original.Frames!=c.Frames || original.X!=c.X || original.Y!=c.Y;
            }
            void ShowFrame()
            {
                BitmapSource frame=Board.Item==null?null:Board.Item.At(clock.ElapsedMilliseconds);
                if(Board.Picture==frame) return;
                Board.Picture=frame;
                Board.InvalidateVisual();
                info.Text=frame==null?"使用系统默认指针":frame.PixelWidth+" × "+frame.PixelHeight+" px"+
                    (Board.Item.IsMovie?"    ·    "+Board.Item.Frames.Length+" 帧":"");
                UpdatePosition();
            }
            void SetClip(Clip c)
            {
                timer.Stop(); clock.Reset();
                Board.Item=c;
                Board.Focusable=c!=null;
                clear.IsEnabled=corner.IsEnabled=center.IsEnabled=c!=null;
                empty.Visibility=c==null?Visibility.Visible:Visibility.Collapsed;
                bool motion=c!=null && c.IsMovie;
                play.Visibility=motion?Visibility.Visible:Visibility.Collapsed;
                play.Content="暂停预览";
                if(c==null) info.Text="使用系统默认指针";
                ShowFrame(); UpdatePosition();
                if(motion){clock.Start();timer.Start();}
            }
            void Toggle()
            {
                if(clock.IsRunning){ timer.Stop(); clock.Stop(); play.Content="继续预览"; }
                else { clock.Start(); timer.Start(); play.Content="暂停预览"; }
            }
            void Pick()
            {
                var pick=new OpenFileDialog {Title="选择一个光标图案",
                    Filter="光标与图像|*.cur;*.ani;*.png;*.gif;*.ico",Multiselect=false,CheckFileExists=true};
                if(pick.ShowDialog(Dialog)==true) Load(pick.FileName);
            }
            void Load(string file)
            {
                try {
                    var f=new FileInfo(file);
                    if(!f.Exists || f.Length<1 || f.Length>32*1024*1024)
                        throw new InvalidDataException("请选择一个不超过 32 MB 的光标或图像文件。");
                    Clip clip=Codec.Read(File.ReadAllBytes(f.FullName),f.Extension.ToLowerInvariant());
                    SetClip(clip);
                    Board.Focus();
                } catch (Exception ex) { Warn(ex.Message); }
            }
            void Warn(string message)
            {
                MessageBox.Show(Dialog,message,"选择图案",MessageBoxButton.OK,MessageBoxImage.Information);
            }
        }
    }
}
