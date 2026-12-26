// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sonhuy2601-jpg

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Automation;
using Portlight.Core;
using Path=System.Windows.Shapes.Path;

namespace Portlight.Desktop;

public partial class Shell
{
    static readonly FontFamily Icons = new("Segoe MDL2 Assets");
    Brush B(string color) => (Brush)FindResource(color);
    static Thickness M(double left=0,double top=0,double right=0,double bottom=0) => new(left,top,right,bottom);
    TextBlock Text(string value,double size=14,string color="Ink",bool strong=false)
        => new(){Text=value,FontSize=size,Foreground=B(color),FontWeight=strong ? FontWeights.SemiBold : FontWeights.Normal};
    TextBlock Glyph(string glyph,double size=17,string color="Accent") => new()
        {Text=glyph,FontFamily=Icons,FontSize=size,Foreground=B(color),TextWrapping=TextWrapping.NoWrap,VerticalAlignment=VerticalAlignment.Center};
    static T Inset<T>(T item,Thickness m) where T:FrameworkElement { item.Margin=m; return item; }
    static StackPanel Stack(params UIElement[] items)
    {
        var panel=new StackPanel();
        foreach(var child in items) panel.Children.Add(child);
        return panel;
    }
    static StackPanel Row(params UIElement[] items) { var panel=Stack(items); panel.Orientation=Orientation.Horizontal; return panel; }
    static DockPanel Dock(FrameworkElement left,FrameworkElement? right=null,FrameworkElement? prefix=null)
    {
        var panel=new DockPanel();
        if (right!=null) { DockPanel.SetDock(right,System.Windows.Controls.Dock.Right); panel.Children.Add(right); }
        if (prefix!=null) panel.Children.Add(prefix);
        panel.Children.Add(left);
        return panel;
    }
    static Grid Columns(params FrameworkElement[] items)
    {
        var panel=new Grid();
        foreach(var item in items)
        {
            Grid.SetColumn(item,panel.ColumnDefinitions.Count);
            panel.ColumnDefinitions.Add(new ColumnDefinition());
            panel.Children.Add(item);
        }
        return panel;
    }
    Button ActionButton(string label,Action onClick,bool primary=false,string? glyph=null)
    {
        var button=new Button{Content=label,VerticalAlignment=VerticalAlignment.Center};
        AutomationProperties.SetName(button,label);
        if (glyph!=null) button.Content=Row(Inset(Glyph(glyph,15),M(right:9)),Text(label,14,"Ink",true));
        if (primary)
        {
            button.Background=button.BorderBrush=new SolidColorBrush(Color.FromRgb(54,86,203));
            button.Foreground=Brushes.White;
        }
        button.Click+=(_,_)=>onClick();
        return button;
    }
    Button Tool(string glyph,string label,Action onClick)
    {
        var b=ActionButton(label,onClick);
        b.Content=Glyph(glyph,16,"Ink");
        b.Padding=new(11); b.ToolTip=label; b.Margin=M(left:9);
        return b;
    }
    Border PanelBox(UIElement content,double padding=21,string color="Panel") => new()
    {
        Background=B(color),Child=content,CornerRadius=new(14),Padding=new(padding),
        BorderBrush=B("Border"),BorderThickness=new(1),Margin=M(bottom:14)
    };
    Border Tile(string glyph,bool green=false,double size=44) => new()
    {
        Background=B(green?"GreenSoft":"BlueSoft"),CornerRadius=new(12),Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center,
        Child=new Viewbox{Margin=new(size*0.25),Child=Glyph(glyph,20,green?"Green":"Accent")}
    };
    Border Chip(string label,bool good=false) => new()
    {
        Background=B(good?"GreenSoft":"CanvasBg"),CornerRadius=new(16),Padding=new(11,5,11,5),
        VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Left,
        Child=Text(label,12,good?"Green":"Muted",true)
    };
    TextBlock CardTitle(string label) => Text(label,17,"Ink",true);
    TextBlock Hint(string label) => Inset(Text(label,13,"Muted"),M(top:5));
    TextBlock Section(string label) => Inset(Text(label,11,"Muted",true),M(12,0,0,10));
    Border Line() => new(){Height=1,Background=B("Border"),Margin=M(0,17,0,17)};
    StackPanel Pair(string label,string value) => Stack(Text(label,13,"Muted"),Inset(Text(value,14,"Ink",true),M(0,5,10)));
    DockPanel Field(string caption,string value)
    {
        var header=Text(caption,13,"Muted"); header.Width=164;
        return Inset(Dock(Text(value,14),null,header),M(top:10));
    }
    static string Bytes(double value)
    {
        int n=0;
        while(value>=1024 && n<4){value/=1024;n++;}
        return value.ToString(n==0?"0":"0.0")+" "+new[]{"B","KB","MB","GB","TB"}[n];
    }
    static string Show(IEnumerable<string>? data) => data?.Any()==true ? string.Join("  ·  ",data) : "—";
    static string Duration(TimeSpan t) => $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";

    sealed class Chart(Meter meter,Brush line, Brush rx,Brush tx,Brush muted) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc)
        {
            var data=meter.Graph.ToArray();
            double width=ActualWidth,height=ActualHeight-18;
            if (width<10 || height<10) return;
            double peak=Math.Max(1024,data.Select(s=>Math.Max(s.Receive,s.Send)).DefaultIfEmpty().Max());
            void Label(string text,double x,double y,bool center=false)
            {
                var t=new FormattedText(text,System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                    new Typeface("Segoe UI"),12,muted,VisualTreeHelper.GetDpi(this).PixelsPerDip);
                dc.DrawText(t,new Point(center?x-t.Width/2:x,y));
            }
            for(int i=0;i<4;i++) dc.DrawLine(new Pen(line,1),new(0,height*i/3),new(width,height*i/3));
            Label("60s",0,height+3); Label("30s",width/2,height+3,true); Label("Now",width-26,height+3);
            if(data.Length<2) { Label("Waiting for USB traffic",width/2,height/2-9,true); return; }
            Label(Bytes(peak)+"/s",0,1);
            for (int k=0;k<2;k++)
            {
                var pen=new Pen(k==0?rx:tx,2);
                Point Value(int i)=>new(width*(60-data.Length+i)/59.0,height-height*(k==0?data[i].Receive:data[i].Send)/peak);
                for(int i=1;i<data.Length;i++) dc.DrawLine(pen,Value(i-1),Value(i));
            }
        }
    }
}
