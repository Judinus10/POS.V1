using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Xpos.UI.Models;
using ShapePath=System.Windows.Shapes.Path;
namespace Xpos.UI.Views;
public sealed partial class ReportsView
{
    private void RenderCharts()
    {
        if(data==null)return;
        if(trendMetric.Parent is Panel parent)parent.Children.Remove(trendMetric);
        var content=new DockPanel();var header=new DockPanel();trendMetric.Width=110;TuneFilter(trendMetric,"Trend metric");DockPanel.SetDock(trendMetric,Dock.Right);header.Children.Add(trendMetric);header.Children.Add(Heading("Sales Trend",TrendIcon,18));DockPanel.SetDock(header,Dock.Top);content.Children.Add(header);
        var canvas=new Canvas{Width=560,Height=175};const double left=70,top=9,width=470,height=130;
        var points=data.Trend;var values=points.Select(p=>Value(trendMetric)=="Gross Sales"?p.Gross:Value(trendMetric)=="Transactions"?p.Transactions:p.Net).ToArray();var max=Math.Max(1,values.Max());var min=Math.Min(0,values.Min());var span=max-min;double Y(decimal v)=>top+(double)((max-v)/span)*height;
        for(int i=0;i<=4;i++){var v=max-span*i/4;var y=top+i*height/4;ShapeLine(canvas,left,y,left+width,y,LineBrush);var label=Text((Value(trendMetric)=="Transactions"?"":"LKR ")+v.ToString("N0"),10);label.Width=66;label.TextAlignment=TextAlignment.Right;Plot(canvas,label,0,y-7);}
        var dots=new List<Point>();int stride=Math.Max(1,(int)Math.Ceiling(points.Length/7d));
        for(int i=0;i<points.Length;i++){var x=left+(points.Length==1?width/2:i*width/(points.Length-1));dots.Add(new(x,Y(values[i])));if(i%stride==0||i==points.Length-1){var label=Text(points[i].Label,10);label.Width=70;label.TextAlignment=TextAlignment.Center;Plot(canvas,label,x-35,top+height+7);}}
        bool hasData=data.Lines.Length>0||data.Refunds.Any(r=>r.Payment!=null);
        if(hasData){canvas.Children.Add(new Polygon{Points=new PointCollection([new(dots[0].X,Y(0)),..dots,new(dots[^1].X,Y(0))]),Fill=new LinearGradientBrush(Color.FromArgb(100,103,211,23),Color.FromArgb(8,111,211,23),90)});canvas.Children.Add(new Polyline{Points=new PointCollection(dots),Stroke=Paint("#419A14"),StrokeThickness=2});for(int i=0;i<dots.Count;i++){var dot=new Ellipse{Width=7,Height=7,Fill=Paint("#67BB13"),Stroke=Green,ToolTip=points[i].At.ToString("dd MMM yyyy HH:mm")+" · "+(Value(trendMetric)=="Transactions"?values[i].ToString():Money(values[i]))};Plot(canvas,dot,dots[i].X-3.5,dots[i].Y-3.5);}}
        else Plot(canvas,Text("No recorded sales or paid refunds in this period",14),140,65);
        content.Children.Add(new Viewbox{Child=canvas,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly});trend.Child=content;
        var paymentPanel=new DockPanel();var title=Heading("Collections by Payment Method",DashboardIcons.Coins,17);title.ToolTip="Full-receipt collections, before refund payments; not net sales. Category/product filters do not invent tender splits.";DockPanel.SetDock(title,Dock.Top);paymentPanel.Children.Add(title);
        var layout=Columns(.85,1.35);var wheel=new Canvas{Width=180,Height=180};var total=data.Collections.Sum(c=>c.Collected);double angle=-90;string ColorFor(string method)=>method=="Cash"?"#165E08":method=="Card"?"#70C907":"#C4F4A7";
        if(total==0)Plot(wheel,new Ellipse{Width=142,Height=142,Stroke=LineBrush,StrokeThickness=23},19,19);
        foreach(var c in data.Collections.Where(c=>c.Collected>0))
        {
            var sweep=(double)(c.Collected/total)*360;if(sweep>=359.999)Plot(wheel,new Ellipse{Width=142,Height=142,Stroke=Paint(ColorFor(c.Method)),StrokeThickness=23},19,19);
            else{var geometry=new StreamGeometry();using(var context=geometry.Open()){context.BeginFigure(CirclePoint(new(90,90),70,angle),false,false);context.ArcTo(CirclePoint(new(90,90),70,angle+sweep),new Size(70,70),0,sweep>180,SweepDirection.Clockwise,true,false);}wheel.Children.Add(new ShapePath{Data=geometry,Stroke=Paint(ColorFor(c.Method)),StrokeThickness=23,ToolTip=c.Method+" · "+Money(c.Collected)+" · "+Share(c.Collected,total)});}angle+=sweep;
        }
        var center=new StackPanel{Width=140};foreach(var text in new[]{Text("LKR",14,true),Text(Number(total),17,true),Text("Collections",12)}){text.TextAlignment=TextAlignment.Center;center.Children.Add(text);}Plot(wheel,center,20,62);Place(layout,new Viewbox{Child=wheel,StretchDirection=StretchDirection.DownOnly},0);
        var legend=new StackPanel{VerticalAlignment=VerticalAlignment.Center};foreach(var c in data.Collections){var row=new DockPanel{Margin=new Thickness(0,6,0,6)};var amount=Text(Money(c.Collected)+"  ("+Share(c.Collected,total)+")",12);DockPanel.SetDock(amount,Dock.Right);row.Children.Add(amount);row.Children.Add(new Border{Width=10,Height=10,Background=Paint(ColorFor(c.Method)),Margin=new Thickness(0,0,6,0),VerticalAlignment=VerticalAlignment.Center});row.Children.Add(Text(c.Method,12));legend.Children.Add(row);}if(total==0)legend.Children.Add(Text("No collections for this filter",12));Place(layout,new ScrollViewer{Content=legend,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled},1);paymentPanel.Children.Add(layout);donut.Child=paymentPanel;
    }
}
