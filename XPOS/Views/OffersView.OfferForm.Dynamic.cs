using System.Windows;
using System.Windows.Controls;
using Xpos.UI.Models;
using static Xpos.UI.Views.CustomerUi;
namespace Xpos.UI.Views;
public sealed partial class OffersView
{
    private sealed partial class OfferEditor
    {
        private void BuildBundles()
        {
            var panel=new StackPanel();Field("Bundle","Choose bundle products",bundleChoice,panel);var actions=new WrapPanel();
            void Add(bool alternatives)
            {
                var ids=bundleChoice.AllIds;if(ids.Length==0){fields["Bundle"].SetError("Choose at least one product.");return;}
                if(alternatives)bundle.Add(new(){Products=ids});else foreach(var id in ids)if(!bundle.Any(b=>b.Products.Length==1&&b.Products[0]==id))bundle.Add(new(){Products=[id]});
                bundleChoice.Clear();DrawBundle();QueuePreview();
            }
            actions.Children.Add(Action("Add required products",()=>Add(false),Plus));actions.Children.Add(Action("Add as mix-and-match alternatives",()=>Add(true)));panel.Children.Add(actions);panel.Children.Add(bundleRows);
            Help(panel,"Set each quantity in the product's selling unit. A group with alternatives accepts any combination of those products. Optional groups are included only when present.");AddSection(bundleSection,panel);DrawBundle();
        }
        private void DrawBundle()
        {
            bundleRows.Children.Clear();
            foreach(var part in bundle.ToArray())
            {
                var row=new Grid{Margin=new Thickness(0,7,0,0)};row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new(){Width=new(84)});row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
                var label=Text(string.Join(" OR ",part.Products.Select(id=>productCatalog.Products.FirstOrDefault(p=>p.Id==id) is ProductRecord p?$"{p.Name} ({p.Unit})":"Unavailable product")),12);label.TextWrapping=TextWrapping.Wrap;row.Children.Add(label);
                var qty=new TextBox{Text=part.Quantity,ToolTip="Required quantity",MinHeight=36,Margin=new Thickness(6,0,6,0)};Grid.SetColumn(qty,1);row.Children.Add(qty);qty.TextChanged+=(_,_)=>{part.Quantity=qty.Text;QueuePreview();};
                var optional=new CheckBox{Content="Optional",IsChecked=part.Optional,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(4)};Grid.SetColumn(optional,2);row.Children.Add(optional);optional.Checked+=(_,_)=>{part.Optional=true;QueuePreview();};optional.Unchecked+=(_,_)=>{part.Optional=false;QueuePreview();};
                var remove=Action("×",()=>{bundle.Remove(part);DrawBundle();QueuePreview();});Grid.SetColumn(remove,3);row.Children.Add(remove);bundleRows.Children.Add(row);
            }
        }
        private void Show(string key,bool visible)
        {
            var f=fields[key];FrameworkElement container=f;
            if(f.Parent is StackPanel parent&&parent.Parent is FormGrid)container=parent;
            container.Visibility=visible?Visibility.Visible:Visibility.Collapsed;
        }
        private void UpdateVisibility()
        {
            if(!ready)return;var s=Scope;var basic=((FormType)type.SelectedItem).Scope==null;
            target.IsEnabled=basic;selected.Visibility=s is OfferScope.Product or OfferScope.Quantity or OfferScope.Weight or OfferScope.Volume or OfferScope.BuyGet?Visibility.Visible:Visibility.Collapsed;
            categories.Visibility=s==OfferScope.Category?Visibility.Visible:Visibility.Collapsed;
            reward.Visibility=isAdvanced&&type.SelectedIndex>2?Visibility.Visible:Visibility.Collapsed;
            startTime.Visibility=endTime.Visibility=useTimes.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
            if(endTime.Parent is StackPanel dates)foreach(var t in dates.Children.OfType<TextBlock>())t.Visibility=endTime.Visibility;
            Show("TransactionLimit",s is OfferScope.Bundle or OfferScope.BuyGet||original.TransactionLimit!=1);
            Show("MinQty",s is OfferScope.Quantity or OfferScope.Category||original.MinimumQuantity!=0);
            Show("Weight",s==OfferScope.Weight||original.MinimumWeightKg!=0);Show("Volume",s==OfferScope.Volume||original.MinimumVolumeL!=0);
            foreach(var key in new[]{"Buy","Get","RewardProducts","FreeReward"})Show(key,s==OfferScope.BuyGet);
            Show("Payment",s==OfferScope.Payment||original.PaymentMethods.Length>0);Show("Bank",s==OfferScope.Payment||original.Bank.Length>0);
            Show("Customers",s==OfferScope.Customer||original.Customers.Length>0);Show("Group",s==OfferScope.Customer||original.Groups.Length>0);Show("BirthdayDate",birthday.IsChecked==true);
            foreach(var section in new[]{purchase,discount,schedule,limits,eligibility})section.Visibility=isAdvanced?Visibility.Visible:Visibility.Collapsed;
            bundleSection.Visibility=isAdvanced&&(s==OfferScope.Bundle||bundle.Count>0)?Visibility.Visible:Visibility.Collapsed;
            couponSection.Visibility=isAdvanced&&(s==OfferScope.Coupon||original.Coupons.Length>0)?Visibility.Visible:Visibility.Collapsed;
            purchase.IsExpanded=s is OfferScope.Quantity or OfferScope.Weight or OfferScope.Volume or OfferScope.BuyGet or OfferScope.Cart or OfferScope.Coupon;
            bundleSection.IsExpanded=s==OfferScope.Bundle;couponSection.IsExpanded=s==OfferScope.Coupon;
            discount.IsExpanded=type.SelectedIndex is 10 or 11||original.Tiers.Length>0;schedule.IsExpanded=type.SelectedIndex==11||original.Weekdays.Length>0||original.DailyStart.HasValue;
            limits.IsExpanded=s==OfferScope.Coupon||original.TotalLimit>0||original.CustomerLimit>0||original.TransactionLimit!=1;
            eligibility.IsExpanded=s is OfferScope.Customer or OfferScope.Payment||birthday.IsChecked==true;
            fields["Value"].Caption.Text=Reward==RewardKind.BonusPoints?"Bonus Points *":Reward==RewardKind.Percentage?"Discount Value (%) *":"Discount Value (LKR) *";
            modeNotice.Text=!isAdvanced&&HasAdvancedSettings()?"Advanced settings are retained and will still apply. Choose Advanced Offer to review or change them.":isAdvanced?"Optional settings are grouped below. Blank fields mean no additional restriction.":"Choose products, categories or the whole bill, enter a discount and save.";
            foreach(var grid in Grids)grid.ArrangeFields();QueuePreview();
        }
        private bool HasAdvancedSettings()=>Scope is not (OfferScope.Product or OfferScope.Category or OfferScope.Cart)||Reward==RewardKind.BonusPoints||
            numbers.Any(p=>p.Key is not ("Buy" or "Get" or "TransactionLimit")&&!string.IsNullOrWhiteSpace(p.Value.Text))||groups.Count>0||bundle.Count>0||couponRows.Items.OfType<CouponEntry>().Any(c=>!string.IsNullOrWhiteSpace(c.Code)||!string.IsNullOrWhiteSpace(c.Total)||!string.IsNullOrWhiteSpace(c.Customer))||tierRows.Items.OfType<TierEntry>().Any(t=>!string.IsNullOrWhiteSpace(t.Threshold)||!string.IsNullOrWhiteSpace(t.Value))||rewards.AllIds.Length>0||numbers["TransactionLimit"].Text.Trim()!="1"||strict.IsChecked==true||bank.Text.Length>0||
            description.Text.Length>0||reference.Text.Length>0||stack.IsChecked==true||loyalty.IsChecked==true||birthday.IsChecked==true||first.IsChecked==true||payments.SelectedItems.Count>0||people.SelectedItems.Count>0||days.SelectedItems.Count>0||dailyStart.Text.Length>0||dailyEnd.Text.Length>0;
    }
}
