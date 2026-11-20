using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Xpos.UI.Models;
using static Xpos.UI.Views.CustomerUi;
namespace Xpos.UI.Views;
public sealed partial class OffersView
{
    private sealed record FormType(string Name,OfferScope? Scope=null,RewardKind? Reward=null){public override string ToString()=>Name;}
    private static readonly FormType[] FormTypes=[new("Percentage Discount",Reward:RewardKind.Percentage),new("Fixed Amount Discount",Reward:RewardKind.FixedDiscount),new("Fixed Promotional Price",Reward:RewardKind.FixedPrice),
        new("Quantity-Based Offer",OfferScope.Quantity),new("Weight-Based Offer",OfferScope.Weight),new("Volume-Based Offer",OfferScope.Volume),new("Buy X Get Y",OfferScope.BuyGet),new("Bundle / Mix-and-Match",OfferScope.Bundle),
        new("Category Discount",OfferScope.Category),new("Cart / Minimum Purchase Offer",OfferScope.Cart),new("Tiered Discount"),new("Festival / Time-Based Offer"),new("Payment-Based Offer",OfferScope.Payment),new("Customer / Loyalty Offer",OfferScope.Customer),new("Coupon Offer",OfferScope.Coupon),new("Loyalty Bonus Points",Reward:RewardKind.BonusPoints)];
    private sealed partial class OfferEditor : Window
    {
        private readonly OffersView host;private readonly Promotion initial;private readonly PromotionRules original;private readonly long revision;private readonly Guid offerId;
        private readonly ProductCatalog productCatalog;private readonly OfferProduct[] products;private readonly CustomerData customers;private readonly PromotionRedemption[] usage;
        private readonly Dictionary<string,OfferField> fields=[];private readonly Dictionary<string,TextBox> numbers=[];
        private readonly StackPanel content=new();private readonly FormGrid essential=new(),conditionsGrid=new(),discountGrid=new(),scheduleGrid=new(),limitsGrid=new(),eligibilityGrid=new();
        private readonly TextBox name=new(),description=new(),reference=new(),value=new(),startTime=new(),endTime=new(),dailyStart=new(),dailyEnd=new(),bank=new(),groupName=new();
        private readonly ComboBox type=new(),target=new(),reward=new(),weightUnit=new(),volumeUnit=new(),tierBasis=new();
        private readonly CheckBox enabled=new(){Content="Offer enabled"},useTimes=new(){Content="Set start/end times"},strict=new(){Content="More than the minimum (instead of at least)"},stack=new(){Content="Combine with other offers"},loyalty=new(){Content="Loyalty members only"},first=new(){Content="First purchase only"},birthday=new(){Content="On the customer's birthday"};
        private readonly DatePicker startDate=new(),endDate=new();private readonly ProductChoice selected,rewards,bundleChoice;
        private readonly ListBox categories,payments,people,days;
        private readonly DataGrid tierRows,couponRows;private readonly List<BundleEntry> bundle;private readonly List<CustomerGroup> groups;private readonly List<PromotionIdentity> identities;
        private readonly StackPanel bundleRows=new(),groupRows=new(),previewBody=new();private readonly TextBlock feedback=Text("",13,color:Paint("#AD2325")),modeNotice=Text("",12,color:Muted),previewSummary=Text("",14,true);
        private readonly Expander purchase=new(){Header="Purchase Conditions"},discount=new(){Header="Discount Rules"},schedule=new(){Header="Schedule"},limits=new(){Header="Usage Limits"},eligibility=new(){Header="Customer / Payment Eligibility"},bundleSection=new(){Header="Required Bundle Products"},couponSection=new(){Header="Coupon Codes"},preview=new(){Header="Live Offer Preview",IsExpanded=true};
        private readonly Button quick,advanced,save;private readonly DispatcherTimer previewTimer=new(){Interval=TimeSpan.FromMilliseconds(180)};
        private bool isAdvanced,ready,busy,updating;private readonly bool duplicate;
        private OfferScope Scope=>((FormType)type.SelectedItem).Scope??(OfferScope)target.SelectedValue;
        private RewardKind Reward=>(RewardKind)reward.SelectedValue;
        internal OfferEditor(OffersView host,Promotion? existing,bool duplicate)
        {
            this.host=host;this.duplicate=duplicate;revision=host.catalog.Revision;var today=TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow,PromotionStore.Zone(host.catalog)).Date;
            initial=existing??new(Guid.NewGuid(),"",[],PromotionKind.Percentage,0,PromotionStore.ToInstant(today,TimeSpan.Zero,PromotionStore.Zone(host.catalog)),PromotionStore.ToInstant(today.AddDays(7),TimeSpan.Zero,PromotionStore.Zone(host.catalog)));
            original=PromotionRules.For(initial);offerId=duplicate?Guid.NewGuid():initial.Id;productCatalog=InventoryCatalog.Read();products=host.readProducts().ToArray();customers=new CustomerStore().Data;usage=PromotionStore.Usage();
            bundle=original.Bundle.Select(p=>new BundleEntry{Products=p.Products,Quantity=p.Quantity.ToString(CultureInfo.CurrentCulture),Optional=p.Optional}).ToList();groups=original.Groups.ToList();identities=PromotionStore.Identities().ToList();isAdvanced=existing!=null&&OfferFormPolicy.NeedsAdvanced(initial);
            Language=System.Windows.Markup.XmlLanguage.GetLanguage(CultureInfo.CurrentCulture.IetfLanguageTag);Owner=Window.GetWindow(host);Title=existing==null?"Create Offer":duplicate?"Duplicate Offer":"Edit Offer";FontFamily=host.FontFamily;Background=Paint("#FAFBFC");ShowInTaskbar=false;WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var area=SystemParameters.WorkArea;Width=Math.Min(880,area.Width-24);Height=Math.Min(isAdvanced?760:690,area.Height-24);MinWidth=Math.Min(420,Width);MinHeight=Math.Min(360,Height);MaxHeight=area.Height-12;MaxWidth=area.Width-12;
            WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.CanResizeWithGrip;UseLayoutRounding=true;Resources.MergedDictionaries.Add(OfferResources());
            var itemStyle=new Style(typeof(ListBoxItem));itemStyle.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(8,5,8,5)));itemStyle.Setters.Add(new Setter(Control.BackgroundProperty,Brushes.Transparent));
            var selection=new Trigger{Property=ListBoxItem.IsSelectedProperty,Value=true};selection.Setters.Add(new Setter(Control.BackgroundProperty,Paint("#EAF8DF")));selection.Setters.Add(new Setter(Control.ForegroundProperty,Green));itemStyle.Triggers.Add(selection);Resources.Add(typeof(ListBoxItem),itemStyle);
            var root=new DockPanel{Margin=new Thickness(20)};var titlebar=new DockPanel{Margin=new Thickness(0,0,0,12)};
            var close=Action("×",()=>DialogResult=false);close.ToolTip="Close";DockPanel.SetDock(close,Dock.Right);titlebar.Children.Add(close);titlebar.Children.Add(Text(Title,23,true));titlebar.MouseLeftButtonDown+=(_,e)=>{if(e.OriginalSource is not Button&&e.ButtonState==MouseButtonState.Pressed)DragMove();};DockPanel.SetDock(titlebar,Dock.Top);root.Children.Add(titlebar);
            var mode=Horizontal();quick=Action("Quick Offer",()=>SetMode(false));advanced=Action("Advanced Offer",()=>SetMode(true));quick.Margin=new Thickness(0,0,5,0);mode.Children.Add(quick);mode.Children.Add(advanced);mode.Margin=new Thickness(0,0,0,8);DockPanel.SetDock(mode,Dock.Top);root.Children.Add(mode);
            var footer=Horizontal();footer.HorizontalAlignment=HorizontalAlignment.Right;footer.Margin=new Thickness(0,12,0,0);save=Action("Save Offer",Save,primary:true);var cancel=Action("Cancel",()=>DialogResult=false);cancel.IsCancel=true;save.Margin=new Thickness(0,0,10,0);save.MinHeight=cancel.MinHeight=40;footer.Children.Add(save);footer.Children.Add(cancel);DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
            feedback.TextWrapping=TextWrapping.Wrap;feedback.MaxHeight=64;DockPanel.SetDock(feedback,Dock.Bottom);root.Children.Add(feedback);
            var scroll=Scroll(content);scroll.Padding=new Thickness(0,0,12,0);root.Children.Add(scroll);Content=new Border{Child=root,BorderBrush=CustomerUi.Line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10)};
            modeNotice.TextWrapping=TextWrapping.Wrap;modeNotice.Margin=new Thickness(0,0,0,8);content.Children.Add(modeNotice);content.Children.Add(essential);
            selected=new(products,initial.ProductIds);rewards=new(products,original.RewardProducts);bundleChoice=new(products,[]);
            categories=Multi(original.Categories.Concat(productCatalog.Categories).Concat(productCatalog.Products.Select(p=>p.Category)).Distinct(StringComparer.OrdinalIgnoreCase).Order(),original.Categories,92);
            payments=Multi(new[]{"Cash","Card","Other"},original.PaymentMethods,85);people=Multi(customers.Customers,customers.Customers.Where(c=>original.Customers.Contains(c.Id)),110);days=Multi(Enum.GetValues<DayOfWeek>(),original.Weekdays,100);
            tierRows=EntryGrid(original.Tiers.Select(t=>new TierEntry{Threshold=t.Threshold.ToString(CultureInfo.CurrentCulture),Value=t.Value.ToString(CultureInfo.CurrentCulture)}),("Minimum","Threshold"),("Discount Value","Value"));
            couponRows=EntryGrid((duplicate?Array.Empty<CouponRule>():original.Coupons).Select(c=>new CouponEntry{Code=c.Code,Total=OfferFormPolicy.Optional(c.TotalLimit),Customer=OfferFormPolicy.Optional(c.PerCustomerLimit)}),("Coupon Code","Code"),("Total Uses (optional)","Total"),("Uses per Customer","Customer"));
            BuildEssential(existing);BuildConditions();BuildDiscounts();BuildSchedule();BuildLimits();BuildEligibility();BuildBundles();BuildCoupons();
            preview.Content=previewBody;preview.Margin=new Thickness(0,10,0,0);previewBody.Children.Add(previewSummary);content.Children.Add(preview);
            foreach(var grid in Grids)grid.SizeChanged+=(_,_)=>grid.ArrangeFields();
            AddHandler(TextBox.TextChangedEvent,new TextChangedEventHandler((_,_)=>QueuePreview()));AddHandler(ComboBox.SelectionChangedEvent,new SelectionChangedEventHandler((_,_)=>QueuePreview()));
            AddHandler(CheckBox.CheckedEvent,new RoutedEventHandler((_,_)=>QueuePreview()));AddHandler(CheckBox.UncheckedEvent,new RoutedEventHandler((_,_)=>QueuePreview()));
            previewTimer.Tick+=(_,_)=>{previewTimer.Stop();UpdatePreview();};Closed+=(_,_)=>previewTimer.Stop();Loaded+=(_,_)=>{name.Focus();UpdatePreview();};
            ready=true;SetMode(isAdvanced);UpdateVisibility();
        }
        private IEnumerable<FormGrid> Grids=>[essential,conditionsGrid,discountGrid,scheduleGrid,limitsGrid,eligibilityGrid];
        private OfferField Field(string key,string label,FrameworkElement input,Panel area)
        {var f=new OfferField(label,input);fields[key]=f;area.Children.Add(f);return f;}
        private TextBox Number(string key,string label,decimal initial,Panel area,bool optional=true)
        {var box=new TextBox{Text=optional?OfferFormPolicy.Optional(initial):initial.ToString(CultureInfo.CurrentCulture)};numbers[key]=box;Field(key,label,box,area);return box;}
        private void AddSection(Expander section,FrameworkElement body){section.Content=body;section.Margin=new Thickness(0,4,0,4);content.Children.Add(section);}
        private void QueuePreview(){if(!ready||busy)return;previewTimer.Stop();previewTimer.Start();}
        private void SetMode(bool advancedMode)
        {
            isAdvanced=advancedMode;foreach(var pair in new[]{(quick,!isAdvanced),(advanced,isAdvanced)}){pair.Item1.Background=pair.Item2?Green:Brushes.White;pair.Item1.Foreground=pair.Item2?Brushes.White:Ink;pair.Item1.BorderBrush=pair.Item2?Green:CustomerUi.Line;if(pair.Item1.Content is Panel labels)foreach(var label in labels.Children.OfType<TextBlock>())label.Foreground=pair.Item2?Brushes.White:Ink;}
            if(ready)UpdateVisibility();QueuePreview();
        }
    }
}
