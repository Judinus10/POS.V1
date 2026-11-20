using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Xpos.UI.Models;
using static Xpos.UI.Views.CustomerUi;
namespace Xpos.UI.Views;
public sealed partial class OffersView
{
    private sealed partial class OfferEditor
    {
        private readonly Grid progressSurface=new(){Margin=new Thickness(22,0,22,10),MinHeight=70};
        private readonly Grid progressTrack=new(){VerticalAlignment=VerticalAlignment.Top,Height=3,Margin=new Thickness(0,15,0,0)};
        private readonly Grid progressSteps=new();
        private OfferFormSection[] progressSections=[];
        private readonly Dictionary<OfferFormSection,(Border Circle,TextBlock Number,System.Windows.Shapes.Path Check,TextBlock Label)> progressParts=[];
        private void InitializeProgress(DockPanel root)
        {
            progressSurface.Children.Add(progressTrack);progressSurface.Children.Add(progressSteps);DockPanel.SetDock(progressSurface,Dock.Top);root.Children.Add(progressSurface);
            progressSurface.SizeChanged+=(_,_)=>ArrangeProgressTrack();
        }
        private void ArrangeProgressTrack()
        {
            if(progressSections.Length==0)return;
            var half=progressSurface.ActualWidth/progressSections.Length/2;
            progressTrack.Margin=new Thickness(half,15,half,0);
        }
        private void RenderProgress()
        {
            if(!ready)return;
            var sections=OfferProgressPolicy.Sections(isAdvanced,sectionButtons[OfferFormSection.Rules].Visibility==Visibility.Visible);
            if(!progressSections.SequenceEqual(sections))
            {
                progressSections=sections;progressParts.Clear();progressSteps.Children.Clear();progressSteps.ColumnDefinitions.Clear();progressTrack.Children.Clear();progressTrack.ColumnDefinitions.Clear();
                for(int i=0;i<sections.Length;i++)
                {
                    var section=sections[i];progressSteps.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
                    if(i<sections.Length-1){progressTrack.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});var line=new Border{Background=Paint("#DEE2E5"),Height=3};Grid.SetColumn(line,i);progressTrack.Children.Add(line);}
                    var number=Text((i+1).ToString(),13,true,Brushes.White);number.HorizontalAlignment=HorizontalAlignment.Center;number.VerticalAlignment=VerticalAlignment.Center;
                    var check=new System.Windows.Shapes.Path{Data=Geometry.Parse("M 2,7 L 6,11 L 14,3"),Stroke=Brushes.White,StrokeThickness=2,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,Width=14,Height=12,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
                    var symbol=new Grid();symbol.Children.Add(number);symbol.Children.Add(check);var circle=new Border{Width=32,Height=32,CornerRadius=new CornerRadius(16),Child=symbol,HorizontalAlignment=HorizontalAlignment.Center};
                    var label=Text(section switch{OfferFormSection.Products=>"Products & Eligibility",OfferFormSection.Schedule=>"Schedule",OfferFormSection.Rules=>"Additional Rules",_=>"Offer Details"},12,true);label.TextWrapping=TextWrapping.Wrap;label.TextAlignment=TextAlignment.Center;label.Margin=new Thickness(3,6,3,0);
                    var stack=new StackPanel();stack.Children.Add(circle);stack.Children.Add(label);
                    var button=new Button{Content=stack,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(0),HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Top,
                        Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Border Background='Transparent'><ContentPresenter HorizontalAlignment='Stretch' VerticalAlignment='Top'/></Border></ControlTemplate>")};
                    button.ToolTip="Go to "+label.Text;System.Windows.Automation.AutomationProperties.SetName(button,label.Text);button.Click+=(_,_)=>Navigate(section);button.MouseEnter+=(_,_)=>button.Opacity=.85;button.MouseLeave+=(_,_)=>button.Opacity=1;
                    Grid.SetColumn(button,i);progressSteps.Children.Add(button);progressParts[section]=(circle,number,check,label);
                }
                ArrangeProgressTrack();
            }
            for(int i=0;i<sections.Length;i++)
            {
                var section=sections[i];var state=OfferProgressPolicy.State(section,activeSection,currentErrors.Keys);var part=progressParts[section];
                bool filled=state!=OfferProgressState.Upcoming;part.Circle.Background=filled?Green:Paint("#E6E9EC");part.Number.Foreground=filled?Brushes.White:Muted;
                part.Number.Visibility=state==OfferProgressState.Completed?Visibility.Collapsed:Visibility.Visible;part.Check.Visibility=state==OfferProgressState.Completed?Visibility.Visible:Visibility.Collapsed;
                part.Label.Foreground=filled?Green:Muted;
                if(i<progressTrack.Children.Count)((Border)progressTrack.Children[i]).Background=OfferProgressPolicy.Complete(section,currentErrors.Keys)?Green:Paint("#DEE2E5");
            }
        }
    }
}
