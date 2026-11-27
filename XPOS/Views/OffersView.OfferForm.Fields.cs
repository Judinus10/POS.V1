using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Xpos.UI.Models;
using static Xpos.UI.Views.CustomerUi;
namespace Xpos.UI.Views;
public sealed partial class OffersView
{
    private sealed partial class OfferEditor
    {
        private void BuildEssential(Promotion? existing)
        {
            name.Text=duplicate?initial.Name+" (copy)":initial.Name;Field("Name","Offer Name *",Placeholder(name,"e.g. Christmas Special"),essential);
            type.ItemsSource=FormTypes;type.SelectedIndex=Array.FindIndex(FormTypes,t=>t.Scope==original.Scope);
            if(original.Scope is OfferScope.Product or OfferScope.Category or OfferScope.Cart)type.SelectedIndex=original.Reward switch{RewardKind.FixedDiscount=>1,RewardKind.FixedPrice=>2,_=>0};
            if(original.Reward==RewardKind.BonusPoints&&original.Scope is OfferScope.Product or OfferScope.Category or OfferScope.Cart)type.SelectedIndex=15;
            if(type.SelectedIndex<0)type.SelectedIndex=0;Field("Type","Offer Type",type,essential);
            target.ItemsSource=new[]{new FormChoice<OfferScope>(OfferScope.Product,"Selected Products"),new(OfferScope.Category,"Selected Categories"),new(OfferScope.Cart,"Entire Bill"),new(OfferScope.Customer,"Eligible Customers"),new(OfferScope.Payment,"Payment Method")};target.DisplayMemberPath="Value";target.SelectedValuePath="Key";
            target.SelectedValue=original.Scope==OfferScope.Coupon?OfferScope.Cart:original.Scope is OfferScope.Category or OfferScope.Cart or OfferScope.Customer or OfferScope.Payment?original.Scope:OfferScope.Product;
            Field("ApplyTo","Apply To",target,essential);
            Field("Targets","Selected Products",selected,sectionPanels[OfferFormSection.Products]);Field("Categories","Selected Categories",categories,sectionPanels[OfferFormSection.Products]);
            var allBill=Text("This promotion applies to the eligible bill. No product selection is required.",14,color:Muted);allBill.TextWrapping=TextWrapping.Wrap;allBill.Tag="EntireBillHint";sectionPanels[OfferFormSection.Products].Children.Add(allBill);
            reward.ItemsSource=new[]{new FormChoice<RewardKind>(RewardKind.Percentage,"Percentage (%)"),new(RewardKind.FixedDiscount,"Fixed amount (LKR)"),new(RewardKind.FixedPrice,"Fixed selling / bundle price (LKR)"),new(RewardKind.BonusPoints,"Bonus loyalty points")};reward.DisplayMemberPath="Value";reward.SelectedValuePath="Key";reward.SelectedValue=original.Reward;
            value.Text=existing==null?"":initial.Value.ToString(CultureInfo.CurrentCulture);var valuePanel=new StackPanel();valuePanel.Children.Add(reward);valuePanel.Children.Add(value);value.Margin=new Thickness(0,6,0,0);
            enabled.IsChecked=existing==null||!duplicate&&initial.Enabled;enabled.Margin=new Thickness(0,8,0,0);valuePanel.Children.Add(enabled);Field("Value","Discount Value *",valuePanel,essential);
            var localStart=host.Local(initial.Starts);var localEnd=host.Local(initial.Ends);startDate.SelectedDate=localStart.Date;endDate.SelectedDate=OfferFormPolicy.InclusiveEndDate(initial.Ends,PromotionStore.Zone(host.catalog));
            startTime.Text=localStart.TimeOfDay==TimeSpan.Zero?"":localStart.ToString("HH:mm");endTime.Text=localEnd.TimeOfDay==TimeSpan.Zero?"":localEnd.ToString("HH:mm");useTimes.IsChecked=localStart.TimeOfDay!=TimeSpan.Zero||localEnd.TimeOfDay!=TimeSpan.Zero;
            startDate.MinHeight=endDate.MinHeight=40;Field("Start","Start Date *",startDate,dateGrid);Field("End","End Date *",endDate,dateGrid);
            sectionPanels[OfferFormSection.Schedule].Children.Insert(0,useTimes);useTimes.Margin=new Thickness(0,0,0,10);
            Field("StartTime","Start Time (optional, HH:mm)",startTime,dateGrid);Field("EndTime","End Time (optional, HH:mm)",endTime,dateGrid);
            Help(sectionPanels[OfferFormSection.Schedule],"The offer includes the selected end date. Leave times blank to cover the full day.");
            name.ToolTip="For example: Christmas Special";
            type.SelectionChanged+=(_,_)=>
            {
                if(updating||!ready)return;updating=true;var chosen=(FormType)type.SelectedItem;
                if(chosen.Reward is RewardKind kind)reward.SelectedValue=kind;
                if(chosen.Scope==OfferScope.Category)target.SelectedValue=OfferScope.Category;
                else if(chosen.Scope is OfferScope.Cart or OfferScope.Payment or OfferScope.Customer)target.SelectedValue=chosen.Scope.Value;
                else if(chosen.Scope==OfferScope.Coupon)target.SelectedValue=OfferScope.Cart;
                else if(chosen.Scope.HasValue)target.SelectedValue=OfferScope.Product;
                if(type.SelectedIndex>=3)isAdvanced=true;
                if(chosen.Scope==OfferScope.Bundle)bundleSection.IsExpanded=true;
                if(chosen.Scope==OfferScope.Coupon)couponSection.IsExpanded=true;
                updating=false;SetMode(isAdvanced);
            };
            target.SelectionChanged+=(_,_)=>{if(ready&&!updating){if(Scope is OfferScope.Customer or OfferScope.Payment)SetMode(true);else UpdateVisibility();}};
            reward.SelectionChanged+=(_,_)=>{if(ready&&!updating){if(type.SelectedIndex<=2&&Reward!=RewardKind.BonusPoints){updating=true;type.SelectedIndex=Reward switch{RewardKind.FixedDiscount=>1,RewardKind.FixedPrice=>2,_=>0};updating=false;}UpdateVisibility();}};
            useTimes.Checked+=(_,_)=>UpdateVisibility();useTimes.Unchecked+=(_,_)=>UpdateVisibility();selected.Changed+=()=>{touched.Add("Targets");QueuePreview();};rewards.Changed+=QueuePreview;
            startDate.SelectedDateChanged+=(_,_)=>QueuePreview();endDate.SelectedDateChanged+=(_,_)=>QueuePreview();
        }
        private void BuildConditions()
        {
            Number("MinQty","Minimum Quantity",original.MinimumQuantity,conditionsGrid);var weightPanel=new StackPanel();var weight=Number("Weight","Minimum Weight",original.MinimumWeightKg,weightPanel);weightUnit.ItemsSource=new[]{"kg","g"};weightUnit.SelectedIndex=0;weightPanel.Children.Add(weightUnit);conditionsGrid.Children.Add(weightPanel);
            var volumePanel=new StackPanel();Number("Volume","Minimum Volume",original.MinimumVolumeL,volumePanel);volumeUnit.ItemsSource=new[]{"L","ml"};volumeUnit.SelectedIndex=0;volumePanel.Children.Add(volumeUnit);conditionsGrid.Children.Add(volumePanel);
            Number("Spend","Minimum Purchase (LKR)",original.MinimumSpend,conditionsGrid);strict.IsChecked=original.StrictThreshold;Field("Strict","Minimum Requirement Rule",strict,conditionsGrid);
            Number("Buy","Buy Quantity",original.BuyQuantity,conditionsGrid,false);Number("Get","Reward Quantity",original.RewardQuantity,conditionsGrid,false);
            Field("RewardProducts","Reward Products (blank = same products)",rewards,conditionsGrid);
            var free=Action("Make reward items free",()=>{reward.SelectedValue=RewardKind.Percentage;value.Text="100";QueuePreview();});Field("FreeReward","Free or discounted reward",free,conditionsGrid);
            AddSection(purchase,conditionsGrid);
        }
        private void BuildDiscounts()
        {
            Number("Cap","Maximum Discount (LKR)",original.MaximumDiscount,discountGrid);
            tierBasis.ItemsSource=new[]{new FormChoice<ThresholdBasis>(ThresholdBasis.Quantity,"Quantity"),new(ThresholdBasis.WeightKg,"Weight (kg)"),new(ThresholdBasis.VolumeL,"Volume (L)"),new(ThresholdBasis.Spend,"Purchase amount (LKR)")};tierBasis.DisplayMemberPath="Value";tierBasis.SelectedValuePath="Key";tierBasis.SelectedValue=original.TierBasis;Field("TierBasis","Discount Based On",tierBasis,discountGrid);
            Field("Tiers","Discount Tiers (optional)",tierRows,discountGrid);Number("Priority","Offer Priority",original.Priority,discountGrid);stack.IsChecked=original.Stackable;Field("Stack","Combine With Other Offers",stack,discountGrid);
            description.Text=original.Description;reference.Text=original.Reference;Field("Description","Description / Festival",description,discountGrid);Field("Reference","Internal Reference (optional)",reference,discountGrid);AddSection(discount,discountGrid);
        }
        private void BuildSchedule()
        {
            Field("Days","Offer Days (none selected = every day)",days,scheduleGrid);dailyStart.Text=original.DailyStart?.ToString(@"hh\:mm")??"";dailyEnd.Text=original.DailyEnd?.ToString(@"hh\:mm")??"";
            Field("DailyStart","Daily Start Time (HH:mm, optional)",dailyStart,scheduleGrid);Field("DailyEnd","Daily End Time (HH:mm, optional)",dailyEnd,scheduleGrid);AddSection(schedule,scheduleGrid);
        }
        private void BuildLimits()
        {
            Number("TotalLimit","Total Uses (optional)",original.TotalLimit,limitsGrid);Number("CustomerLimit","Uses per Customer (optional)",original.CustomerLimit,limitsGrid);Number("TransactionLimit","Uses per Bill",original.TransactionLimit,limitsGrid,false);AddSection(limits,limitsGrid);
        }
        private void BuildEligibility()
        {
            Field("Payment","Eligible Payment Methods",payments,productEligibilityGrid);bank.Text=original.Bank;Field("Bank","Bank Name (verified integration required)",bank,productEligibilityGrid);
            Field("Customers","Specific Customers (optional)",people,productEligibilityGrid);groupName.Text="";var groupPanel=new StackPanel();groupPanel.Children.Add(groupName);
            groupPanel.Children.Add(Action("Create group from selected customers",()=>{if(string.IsNullOrWhiteSpace(groupName.Text)||people.SelectedItems.Count==0){fields["Group"].SetError("Enter a name and select customers.");return;}if(groups.Any(g=>g.Name.Equals(groupName.Text.Trim(),StringComparison.OrdinalIgnoreCase))){fields["Group"].SetError("That group name already exists.");return;}groups.Add(new(groupName.Text.Trim(),people.SelectedItems.Cast<Customer>().Select(c=>c.Id).ToArray()));people.SelectedItems.Clear();groupName.Clear();DrawGroups();QueuePreview();}));var savedGroup=new ComboBox{ItemsSource=CustomerStore.Groups(customers),DisplayMemberPath="Name",MinHeight=36};groupPanel.Children.Add(savedGroup);
            groupPanel.Children.Add(Action("Add saved group (membership snapshot)",()=>{if(savedGroup.SelectedItem is not CustomerGroup g)return;if(groups.Any(x=>x.Name.Equals(g.Name,StringComparison.OrdinalIgnoreCase))){fields["Group"].SetError("That group is already included.");return;}groups.Add(g);DrawGroups();QueuePreview();}));groupPanel.Children.Add(groupRows);Field("Group","Customer Groups (optional)",groupPanel,eligibilityGrid);DrawGroups();
            loyalty.IsChecked=original.LoyaltyMember;first.IsChecked=original.FirstPurchase;birthday.IsChecked=original.Birthday;Field("Loyalty","Loyalty Membership",loyalty,eligibilityGrid);Field("First","Purchase History",first,eligibilityGrid);Field("Birthday","Birthday Offer",birthday,eligibilityGrid);
            var birthdayPanel=new StackPanel();var person=new ComboBox{ItemsSource=customers.Customers,MinHeight=40};var date=new DatePicker{Height=40};var hint=Text("",12,color:Muted);person.SelectionChanged+=(_,_)=>date.SelectedDate=identities.FirstOrDefault(i=>i.CustomerId==(person.SelectedItem as Customer)?.Id)?.Birthday;birthdayPanel.Children.Add(person);birthdayPanel.Children.Add(date);
            birthdayPanel.Children.Add(Action("Use this birth date",()=>{if(person.SelectedItem is not Customer c||date.SelectedDate is not DateTime d||d>DateTime.Today){hint.Text="Select a customer and a valid birth date.";return;}identities.RemoveAll(i=>i.CustomerId==c.Id);identities.Add(new(c.Id,d.Date));hint.Text="Birth date retained until Save Offer.";QueuePreview();}));birthdayPanel.Children.Add(hint);Field("BirthdayDate","Recorded Birth Date",birthdayPanel,eligibilityGrid);
            AddSection(eligibility,eligibilityGrid);birthday.Checked+=(_,_)=>UpdateVisibility();birthday.Unchecked+=(_,_)=>UpdateVisibility();
        }
        private void DrawGroups()
        {groupRows.Children.Clear();foreach(var g in groups.ToArray())groupRows.Children.Add(Action(g.Name+" · "+g.Members.Length+" customers · Remove",()=>{groups.Remove(g);DrawGroups();QueuePreview();}));}
        private void BuildCoupons()
        {var panel=new StackPanel();Field("Coupons","Coupon Codes",couponRows,panel);Help(panel,"Leave limits blank for unlimited use. Enter 1 total use for a single-use code.");AddSection(couponSection,panel);}
    }
}
