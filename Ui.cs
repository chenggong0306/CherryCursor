using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Input;

namespace CursorStudio {
 internal static class UI {
    public const string Ink="#262636",Muted="#737888",Line="#E4E6EB",Red="#DF3855",Pink="#FFEDF0";
    public static readonly FontFamily Font=new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI");
    static readonly Dictionary<string,Brush> colors=new Dictionary<string,Brush>();
    public static Brush B(string s){
        Brush b;
        if(!colors.TryGetValue(s,out b)){b=(Brush)new BrushConverter().ConvertFromString(s);b.Freeze();colors.Add(s,b);}
        return b;
    }
    public static TextBlock Label(string text,double size=14,string color=Ink,bool bold=false) {
        return new TextBlock{Text=text,FontSize=size,Foreground=B(color),FontWeight=bold?FontWeights.DemiBold:FontWeights.Normal,
          TextTrimming=TextTrimming.CharacterEllipsis, VerticalAlignment=VerticalAlignment.Center};
    }
    public static Image Img(BitmapSource source,double size) {
        var im=new Image{Source=source,Width=size,Height=size,Stretch=Stretch.Uniform,VerticalAlignment=VerticalAlignment.Center};
        RenderOptions.SetBitmapScalingMode(im,BitmapScalingMode.HighQuality);return im;
    }
    public static Border Box(UIElement content,string bg,int radius,int padding=0) {
        return new Border{Child=content,Background=B(bg),CornerRadius=new CornerRadius(radius),Padding=new Thickness(padding)};
    }
    public static StackPanel Row(params UIElement[] parts) {
        var p=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        foreach(var part in parts)p.Children.Add(part);return p;
    }
    public static Button Btn(string text,Action act,string style=null){
        var b=new Button{Content=text};
        if(style!=null)b.Style=(Style)Application.Current.FindResource(style);
        b.Click+=delegate{act();};return b;
    }
    static readonly Dictionary<string,string> glyph=new Dictionary<string,string>{
        {"plus","M12 5 V19 M5 12 H19"},
        {"restore","M3.5 10 A9 9 0 1 1 5.5 18 M3.5 4.5 V10 H9 M12 7.5 V12 L15.3 14.5"},
        {"win","M3 4 L10.5 3 L10.5 10.5 H3 Z M13.5 2.6 L21 1.7 V10.5 H13.5 Z M3 13.5 H10.5 V21 L3 20 Z M13.5 13.5 H21 V22.3 L13.5 21.4 Z"},
        {"export","M12 15 V3 M7 8 L12 3 L17 8 M4 14 V19 Q4 21 6 21 H18 Q20 21 20 19 V14"},
        {"check","M4.5 12 L9.6 17 L20 6.5"},
        {"moon","M20.8 14.4 A9 9 0 0 1 9.6 3.2 A9 9 0 1 0 20.8 14.4Z"},
        {"sun","M16.5 12 A4.5 4.5 0 1 1 7.5 12 A4.5 4.5 0 1 1 16.5 12 M12 2 V4 M12 20 V22 M2 12 H4 M20 12 H22 M5 5 L6.5 6.5 M17.5 17.5 L19 19 M5 19 L6.5 17.5 M17.5 6.5 L19 5"},
        {"more","M5 12 H5.1 M12 12 H12.1 M19 12 H19.1"},
        {"help","M22 12 A10 10 0 1 1 2 12 A10 10 0 1 1 22 12 M9 9 A3 3 0 1 1 13.5 11.6 Q12 12.3 12 13.6 M12 17 H12.05"},
        {"min","M4 12 H20"},{"max","M5 5 H19 V19 H5 Z"},{"close","M5 5 L19 19 M19 5 L5 19"},
        {"pointer","M4 3 L20 11.8 L13.5 13.5 L11 20 Z"},
        {"test","M9 4 H5 A1 1 0 0 0 4 5 V9 M15 4 H19 A1 1 0 0 1 20 5 V9 M4 15 V19 A1 1 0 0 0 5 20 H9 M10 10 L13 21 L15.3 16 L20.8 14 Z M16 16 L20.3 20.3"},
        {"play","M6 4 L20 12 L6 20 Z"},
        {"folder","M3 6 Q3 4 5 4 H10 L12.5 7 H19 Q21 7 21 9 V18 Q21 20 19 20 H5 Q3 20 3 18 Z"},
        {"pen","M5 15 L16 4 Q17 3 18 4 L20 6 Q21 7 20 8 L9 19 L3 21 Z M14 6 L18 10"}
    };
    public static FrameworkElement Icon(string name,double n=18,string color=Ink,double thick=1.8){
        var canvas=new Canvas{Width=24,Height=24};
        var p=new Path{Data=Geometry.Parse(glyph[name]),Stroke=B(color),StrokeThickness=thick,StrokeLineJoin=PenLineJoin.Round,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
        if(name=="play")p.Fill=B(color);
        canvas.Children.Add(p);
        return new Viewbox{Width=n,Height=n,Child=canvas,VerticalAlignment=VerticalAlignment.Center};
    }
    public static StackPanel Pair(string icon,string text,string color=Ink,int size=14,int ic=18,bool bold=false){
        var lbl=Label(text,size,color,bold);lbl.Margin=new Thickness(7,0,0,0);
        return Row(Icon(icon,ic,color,icon=="check"?2.4:1.75),lbl);
    }
    public static void Position(Panel layout,UIElement part,int col=0,int row=0) {
        Grid.SetColumn(part,col);Grid.SetRow(part,row);layout.Children.Add(part);
    }
    public static Grid Rows(params double[] sizes) {
        var g=new Grid();
        foreach(var n in sizes)g.RowDefinitions.Add(new RowDefinition{Height=n<0?new GridLength(-n,GridUnitType.Star):n==0?GridLength.Auto:new GridLength(n)});
        return g;
    }
    public static Grid Cols(params double[] sizes) {
        var g=new Grid();
        foreach(var n in sizes)g.ColumnDefinitions.Add(new ColumnDefinition{Width=n<0?new GridLength(-n,GridUnitType.Star):n==0?GridLength.Auto:new GridLength(n)});
        return g;
    }
    public static void Gap(FrameworkElement e,double n){e.Margin=new Thickness(n,0,0,0);}
    public static Window Dialog(Window owner,string title,int w,int h) {
        return new Window{Title=title,Owner=owner,Width=w,Height=Math.Min(h,SystemParameters.WorkArea.Height-10),
            ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            FontFamily=Font,FontSize=14,Foreground=B(Ink),Background=Brushes.White,UseLayoutRounding=true,Icon=owner.Icon};
    }
    public static string Ask(Window owner,string title,string initial) {
        var d=Dialog(owner,title,400,199);
        var box=new TextBox{Text=initial,MaxLength=42,Padding=new Thickness(10,9,10,9),BorderBrush=B(Line)};
        var panel=new StackPanel{Margin=new Thickness(23,24,23,15)};
        var ok=Btn("确定",delegate{if(box.Text.Trim().Length>0)d.DialogResult=true;},"Hero");
        ok.IsDefault=true;
        var cancel=Btn("取消",delegate{d.DialogResult=false;});cancel.IsCancel=true;cancel.Height=42;
        Gap(ok,9);var row=Row(cancel,ok);row.HorizontalAlignment=HorizontalAlignment.Right;row.Margin=new Thickness(0,20,0,0);
        panel.Children.Add(box);panel.Children.Add(row);d.Content=panel;
        d.Loaded+=delegate{box.Focus();box.SelectAll();};
        return d.ShowDialog()==true?box.Text.Trim():null;
    }
 }
}
