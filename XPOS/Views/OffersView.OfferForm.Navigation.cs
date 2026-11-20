using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Xpos.UI.Models;
using static Xpos.UI.Views.CustomerUi;
namespace Xpos.UI.Views;
public sealed partial class OffersView
{
    private sealed partial class OfferEditor
    {
        private readonly Dictionary<OfferFormSection,StackPanel> sectionPanels=[];
        private readonly Dictionary<OfferFormSection,Button> sectionButtons=[];
        private readonly Dictionary<OfferFormSection,TextBlock> sectionErrors=[];
        private readonly HashSet<string> touched=[],interacted=[];
        private readonly Dictionary<string,string> currentErrors=[];
        private readonly Dictionary<OfferFormSection,double> scrollPositions=[];
        private readonly Grid dialogBody=new();private readonly WrapPanel modeButtons=new(),sectionLinks=new();
        private Border navigation=null!;private ScrollViewer mainScroll=null!;private TextBlock sectionHeading=null!;
        private TextBlock modeLabel=null!,navigationLabel=null!;private OfferFormSection activeSection;
        private bool submitted;
        private const string Lightning="M 14,2 L 4,14 H 11 L 10,23 L 21,9 H 14 Z";
        private const string Sliders="M 3,5 H 21 M 3,12 H 21 M 3,19 H 21 M 8,2 V 8 M 16,9 V 15 M 10,16 V 22";
        private void BuildFrame(Promotion? existing)
        {
            var area=SystemParameters.WorkArea;
            var availableWidth=Owner is {ActualWidth:>0}?Math.Min(area.Width,Owner.ActualWidth):area.Width;
            var availableHeight=Owner is {ActualHeight:>0}?Math.Min(area.Height,Owner.ActualHeight):area.Height;
            Width=Math.Min(1080,Math.Max(300,availableWidth-24));Height=Math.Min(780,Math.Max(260,availableHeight-24));
            MinWidth=Math.Min(400,Width);MinHeight=Math.Min(320,Height);MaxWidth=area.Width-12;MaxHeight=area.Height-12;
            var root=new DockPanel();var header=new DockPanel{Margin=new Thickness(22,16,18,14)};
            var close=Action("×",()=>DialogResult=false);close.Width=34;close.Height=34;close.ToolTip="Close";DockPanel.SetDock(close,Dock.Right);header.Children.Add(close);
            var title=new StackPanel();title.Children.Add(Text(Title,23,true));title.Children.Add(Text(existing!=null&&!duplicate?"Update your existing promotion":"Configure your store promotion",13,color:Muted));header.Children.Add(title);
            header.MouseLeftButtonDown+=(_,e)=>{if(e.OriginalSource is TextBlock&&e.ButtonState==MouseButtonState.Pressed)DragMove();};
            DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
            var footer=new StackPanel{Margin=new Thickness(18,12,18,14)};var buttons=Horizontal();buttons.HorizontalAlignment=HorizontalAlignment.Right;
            var cancel=Action("Cancel",()=>DialogResult=false);cancel.IsCancel=true;cancel.Margin=new Thickness(0,0,10,0);
            save=Action(existing!=null&&!duplicate?"Save Changes":"Save Offer",Save,"M 4,12 L 10,18 L 21,6",true);cancel.MinHeight=save.MinHeight=42;buttons.Children.Add(cancel);buttons.Children.Add(save);
            feedback.TextWrapping=TextWrapping.Wrap;feedback.Margin=new Thickness(0,0,14,0);feedback.MaxHeight=54;feedback.Visibility=Visibility.Collapsed;footer.Children.Add(feedback);footer.Children.Add(buttons);
            DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
            dialogBody.ColumnDefinitions.Add(new(){Width=new GridLength(230)});dialogBody.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
            dialogBody.RowDefinitions.Add(new(){Height=GridLength.Auto});dialogBody.RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star)});
            var sidebar=new StackPanel();modeLabel=Text("OFFER MODE",11,true,color:Muted);modeLabel.Margin=new Thickness(6,0,0,8);sidebar.Children.Add(modeLabel);
            quick=NavigationButton("Quick Offer",Lightning,()=>SetMode(false));advanced=NavigationButton("Advanced Offer",Sliders,()=>SetMode(true));modeButtons.Children.Add(quick);modeButtons.Children.Add(advanced);sidebar.Children.Add(modeButtons);
            navigationLabel=Text("NAVIGATION",11,true,color:Muted);navigationLabel.Margin=new Thickness(6,20,0,8);sidebar.Children.Add(navigationLabel);
            var entries=new[]{(OfferFormSection.Details,"Offer Details",TagGlyph),(OfferFormSection.Products,"Products & Eligibility",Layers),(OfferFormSection.Schedule,"Schedule",CalendarGlyph),(OfferFormSection.Rules,"Additional Rules",Sliders)};
            foreach(var (key,label,icon) in entries)
            {
                var button=NavigationButton(label,icon,()=>Navigate(key));var badge=Text("",11,true,Paint("#AD2325"));if(button.Content is Panel row){badge.Margin=new Thickness(5,0,0,0);row.Children.Add(badge);}sectionErrors[key]=badge;sectionButtons[key]=button;sectionLinks.Children.Add(button);
                sectionPanels[key]=new StackPanel();
            }
            sidebar.Children.Add(sectionLinks);navigation=new Border{Child=sidebar,Background=Paint("#F5F8F2"),BorderBrush=CustomerUi.Line,BorderThickness=new Thickness(0,0,1,0),Padding=new Thickness(14,18,12,12)};
            Grid.SetRowSpan(navigation,2);dialogBody.Children.Add(navigation);
            sectionHeading=Text("Offer Details",19,true);sectionHeading.Margin=new Thickness(0,0,0,10);content.Children.Add(sectionHeading);modeNotice.TextWrapping=TextWrapping.Wrap;modeNotice.Margin=new Thickness(0,0,0,10);content.Children.Add(modeNotice);
            foreach(var panel in sectionPanels.Values)content.Children.Add(panel);
            sectionPanels[OfferFormSection.Details].Children.Add(essential);sectionPanels[OfferFormSection.Products].Children.Add(productEligibilityGrid);sectionPanels[OfferFormSection.Schedule].Children.Add(dateGrid);
            mainScroll=Scroll(content);mainScroll.Padding=new Thickness(20,16,20,12);Grid.SetColumn(mainScroll,1);Grid.SetRowSpan(mainScroll,2);dialogBody.Children.Add(mainScroll);root.Children.Add(dialogBody);
            Content=new Border{Margin=new Thickness(4),Child=root,Background=Background,BorderBrush=CustomerUi.Line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(11),Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=14,ShadowDepth=1,Opacity=.12}};
            SizeChanged+=(_,_)=>ArrangeNavigation();ArrangeNavigation();
        }
        private static Button NavigationButton(string label,string glyph,System.Action click)
        {var button=Action(label,click,glyph);button.MinHeight=42;button.Margin=new Thickness(0,2,0,2);button.Padding=new Thickness(10,0,10,0);button.HorizontalContentAlignment=HorizontalAlignment.Left;button.MouseEnter+=(_,_)=>{if(button.Tag is not true)button.Background=Paint("#EEF5E9");};button.MouseLeave+=(_,_)=>button.Background=button.Tag is true?Paint("#E7F8D9"):Brushes.Transparent;return button;}
        private static void StyleNav(Button button,bool active)
        {
            button.Tag=active;button.Background=active?Paint("#E7F8D9"):Brushes.Transparent;button.BorderBrush=Brushes.Transparent;
            if(button.Content is Panel row)foreach(var child in row.Children){if(child is TextBlock text&&text.FontSize!=11)text.Foreground=active?Green:Ink;if(child is System.Windows.Shapes.Shape shape)shape.Stroke=active?Green:Muted;}
        }
        private void ArrangeNavigation()
        {
            bool compact=Width<860;dialogBody.ColumnDefinitions[0].Width=compact?new GridLength(0):new GridLength(Width<1000?200:230);
            Grid.SetColumn(navigation,0);Grid.SetRow(navigation,0);Grid.SetColumnSpan(navigation,compact?2:1);Grid.SetRowSpan(navigation,compact?1:2);
            Grid.SetColumn(mainScroll,compact?0:1);Grid.SetRow(mainScroll,compact?1:0);Grid.SetColumnSpan(mainScroll,compact?2:1);Grid.SetRowSpan(mainScroll,compact?1:2);
            modeLabel.Visibility=navigationLabel.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
            navigation.Padding=compact?new Thickness(12,6,12,6):new Thickness(12,18,12,12);navigation.BorderThickness=compact?new Thickness(0,0,0,1):new Thickness(0,0,1,0);
            foreach(var button in new[]{quick,advanced}.Concat(sectionButtons.Values)){button.Width=compact?double.NaN:dialogBody.ColumnDefinitions[0].Width.Value-24;button.Margin=compact?new Thickness(0,2,7,2):new Thickness(0,2,0,2);if(button.Content is FrameworkElement row)row.Width=compact?double.NaN:Math.Max(100,button.Width-24);}
        }
        private void Navigate(OfferFormSection section)
        {
            if(section==OfferFormSection.Rules&&!isAdvanced)SetMode(true);
            scrollPositions[activeSection]=mainScroll.VerticalOffset;
            activeSection=section;foreach(var entry in sectionPanels)entry.Value.Visibility=entry.Key==section?Visibility.Visible:Visibility.Collapsed;
            foreach(var entry in sectionButtons)StyleNav(entry.Value,entry.Key==section);
            sectionHeading.Text=section switch{OfferFormSection.Products=>"Products & Eligibility",OfferFormSection.Schedule=>"Schedule",OfferFormSection.Rules=>"Additional Rules",_=>"Offer Details"};
            mainScroll.ScrollToVerticalOffset(scrollPositions.GetValueOrDefault(section));
        }
    }
}
