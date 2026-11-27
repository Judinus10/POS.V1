using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Xpos.UI.Models;
namespace Xpos.UI.Views;
public sealed partial class OffersView
{
    private sealed partial class OfferEditor
    {
        private bool collectingErrors;
        private decimal N(string key,bool required=false)
        {
            var box=key=="Value"?value:numbers[key];
            try{return OfferFormPolicy.Number(box.Text,fields[key].Caption.Text.TrimEnd(' ','*'),required);}
            catch(InvalidOperationException error){RememberError(key,error.Message);if(collectingErrors)return 0;throw;}
        }
        private int I(string key,int blank=0)
        {try{return OfferFormPolicy.Count(numbers[key].Text,fields[key].Caption.Text,blank);}catch(InvalidOperationException error){RememberError(key,error.Message);if(collectingErrors)return 0;throw;}}
        private TimeSpan? Time(TextBox input,string key,bool optional)
        {
            if(optional&&string.IsNullOrWhiteSpace(input.Text))return null;
            if(!TimeSpan.TryParseExact(input.Text.Trim(),@"hh\:mm",CultureInfo.InvariantCulture,out var time))
            {RememberError(key,"Use HH:mm, for example 09:30.");if(collectingErrors)return null;throw new InvalidOperationException("Enter a valid time for "+fields[key].Caption.Text+".");}
            var prior=key=="DailyStart"?original.DailyStart:key=="DailyEnd"?original.DailyEnd:null;
            return prior.HasValue&&input.Text==prior.Value.ToString(@"hh\:mm")?prior:time;
        }
        private DateTimeOffset Date(bool start)
        {
            var picker=start?startDate:endDate;var key=start?"Start":"End";var saved=start?initial.Starts:initial.Ends;var local=host.Local(saved);var input=start?startTime:endTime;var zone=PromotionStore.Zone(host.catalog);
            if(picker.SelectedDate is not DateTime date||!DateTime.TryParse(picker.Text,CultureInfo.CurrentCulture,DateTimeStyles.AllowWhiteSpaces,out var typedDate)||typedDate.Date!=date.Date)
            {RememberError(key,"Choose a valid date.");if(collectingErrors)return saved;throw new InvalidOperationException("Choose a valid "+key.ToLowerInvariant()+" date.");}
            TimeSpan? time=useTimes.IsChecked==true?Time(input,start?"StartTime":"EndTime",true):null;
            var originalDay=start?local.Date:OfferFormPolicy.InclusiveEndDate(saved,zone);
            var displayedOriginal=local.TimeOfDay==TimeSpan.Zero?"":local.ToString("HH:mm");
            if(date.Date==originalDay&&(useTimes.IsChecked==true?input.Text==displayedOriginal:local.TimeOfDay==TimeSpan.Zero))return saved;
            try{return start?PromotionStore.ToInstant(date.Date,time??TimeSpan.Zero,zone):OfferFormPolicy.EndBoundary(date.Date,time,zone);}
            catch(InvalidOperationException e){RememberError(key,e.Message);if(collectingErrors)return saved;throw;}
        }
        private Promotion Draft()
        {
            var tierEntries=tierRows.Items.OfType<TierEntry>().Where(t=>!string.IsNullOrWhiteSpace(t.Threshold)||!string.IsNullOrWhiteSpace(t.Value));
            PromotionTier[] tiers;
            try{tiers=tierEntries.Select(t=>new PromotionTier(OfferFormPolicy.Number(t.Threshold,"tier minimum",true),OfferFormPolicy.Number(t.Value,"tier discount",true))).ToArray();}
            catch(InvalidOperationException e){RememberError("Tiers",e.Message);if(!collectingErrors)throw;tiers=[];}
            CouponRule[] coupons;
            try{coupons=couponRows.Items.OfType<CouponEntry>().Where(c=>!string.IsNullOrWhiteSpace(c.Code)||!string.IsNullOrWhiteSpace(c.Total)||!string.IsNullOrWhiteSpace(c.Customer)).Select(c=>new CouponRule(PricingEngine.NormalizeCoupon(c.Code),OfferFormPolicy.Count(c.Total,"coupon total uses"),OfferFormPolicy.Count(c.Customer,"coupon uses per customer"))).ToArray();}
            catch(InvalidOperationException e){RememberError("Coupons",e.Message);if(!collectingErrors)throw;coupons=[];}
            BundlePart[] parts;
            try{parts=bundle.Select(p=>new BundlePart(p.Products,OfferFormPolicy.Number(p.Quantity,"bundle quantity",true),p.Optional)).ToArray();}
            catch(InvalidOperationException e){RememberError("Bundle",e.Message);if(!collectingErrors)throw;parts=[];}
            var rules=original with
            {
                Scope=Scope,Reward=Reward,Description=description.Text.Trim(),Reference=reference.Text.Trim(),Categories=Scope==OfferScope.Category||original.Scope==Scope&&original.Categories.Length>0?categories.SelectedItems.Cast<string>().ToArray():[],
                MinimumQuantity=Scope is OfferScope.Quantity or OfferScope.Category||original.Scope==Scope&&original.MinimumQuantity!=0?N("MinQty"):0,MinimumWeightKg=Scope==OfferScope.Weight||original.Scope==Scope&&original.MinimumWeightKg!=0?N("Weight")/(weightUnit.SelectedIndex==1?1000m:1m):0,MinimumVolumeL=Scope==OfferScope.Volume||original.Scope==Scope&&original.MinimumVolumeL!=0?N("Volume")/(volumeUnit.SelectedIndex==1?1000m:1m):0,MinimumSpend=N("Spend"),StrictThreshold=strict.IsChecked==true,
                MaximumDiscount=N("Cap"),TierBasis=(ThresholdBasis)tierBasis.SelectedValue,Tiers=tiers,BuyQuantity=N("Buy",true),RewardQuantity=N("Get",true),RewardProducts=rewards.AllIds,Bundle=parts,
                PaymentMethods=Scope==OfferScope.Payment||original.Scope==Scope&&original.PaymentMethods.Length>0?payments.SelectedItems.Cast<string>().ToArray():[],Bank=Scope==OfferScope.Payment||original.Scope==Scope&&original.Bank.Length>0?bank.Text.Trim():"",Customers=Scope==OfferScope.Customer||original.Scope==Scope&&original.Customers.Length>0?people.SelectedItems.Cast<Customer>().Select(c=>c.Id).ToArray():[],Groups=Scope==OfferScope.Customer||original.Scope==Scope&&original.Groups.Length>0?groups.ToArray():[],
                LoyaltyMember=loyalty.IsChecked==true||Reward==RewardKind.BonusPoints,FirstPurchase=first.IsChecked==true,Birthday=birthday.IsChecked==true,Coupons=Scope==OfferScope.Coupon||original.Scope==Scope&&original.Coupons.Length>0?coupons:[],
                Weekdays=days.SelectedItems.Cast<DayOfWeek>().ToArray(),DailyStart=Time(dailyStart,"DailyStart",true),DailyEnd=Time(dailyEnd,"DailyEnd",true),TotalLimit=I("TotalLimit"),CustomerLimit=I("CustomerLimit"),TransactionLimit=I("TransactionLimit",1),Priority=I("Priority"),Stackable=stack.IsChecked==true
            };
            // Retain all configured values when changing display modes. Only a deliberate scope change alters which target set is used.
            var ids=Scope is OfferScope.Product or OfferScope.Quantity or OfferScope.Weight or OfferScope.Volume or OfferScope.BuyGet?selected.AllIds:
                original.Scope==Scope&&initial.ProductIds.Length>0?selected.AllIds:[];
            return new(offerId,name.Text.Trim(),ids,Reward==RewardKind.Percentage?PromotionKind.Percentage:PromotionKind.FixedAmount,N("Value",true),Date(true),Date(false),enabled.IsChecked==true){Rules=rules};
        }
        private Dictionary<string,string> Validate(Promotion offer)
        {
            var errors=PromotionValidation.SaveErrors(offer);var rule=PromotionRules.For(offer);
            if(rule.Scope==OfferScope.Quantity&&rule.MinimumQuantity<=0&&rule.Tiers.Length==0)errors["MinQty"]="Enter a minimum quantity, or configure a quantity tier.";
            if(type.SelectedIndex==10&&rule.Tiers.Length==0)errors["Tiers"]="Add at least one discount tier.";
            return errors;
        }
        private void RememberError(string key,string message)
        {currentErrors[key]=message;if(fields.TryGetValue(key,out var field)&&OfferFormPolicy.ShowError(key,touched,submitted))field.SetError(message);}
        private Promotion? Capture()
        {
            currentErrors.Clear();foreach(var field in fields.Values)field.SetError(null);
            if(string.IsNullOrWhiteSpace(name.Text))RememberError("Name","Enter an offer name.");
            try{_ = OfferFormPolicy.Number(value.Text,"a discount value",true);}catch(InvalidOperationException e){RememberError("Value",e.Message);}
            Promotion? offer=null;
            try{collectingErrors=true;offer=Draft();foreach(var entry in Validate(offer))if(!currentErrors.ContainsKey(entry.Key))RememberError(entry.Key,entry.Value);}
            catch(Exception error) when(error is InvalidOperationException or OverflowException){if(currentErrors.Count==0)RememberError("Value",error.Message);}
            finally{collectingErrors=false;}
            RenderValidation();return offer;
        }
        private void RenderValidation()
        {
            foreach(var entry in fields)entry.Value.SetError(currentErrors.TryGetValue(entry.Key,out var message)&&OfferFormPolicy.ShowError(entry.Key,touched,submitted)?message:null);
            foreach(var entry in sectionErrors)
            {
                int count=currentErrors.Count(e=>OfferFormPolicy.SectionFor(e.Key)==entry.Key&&OfferFormPolicy.ShowError(e.Key,touched,submitted));
                entry.Value.Text=count==0?"":$"● {count}";
            }
            RenderProgress();
        }
        private void GoToFirstError()
        {
            var key=currentErrors.Keys.OrderBy(k=>(int)OfferFormPolicy.SectionFor(k)).FirstOrDefault();if(key==null)return;
            var section=OfferFormPolicy.SectionFor(key);if(section==OfferFormSection.Rules&&!isAdvanced)SetMode(true);Navigate(section);
            if(fields.TryGetValue(key,out var field)){ExpandFor(field);Dispatcher.BeginInvoke(new System.Action(()=>{field.BringIntoView();if(field.Input is Control control)control.Focus();}));}
        }
        private void ExpandFor(FrameworkElement field)
        {
            for(DependencyObject? node=field;node!=null;node=LogicalTreeHelper.GetParent(node))if(node is Expander expander)expander.IsExpanded=true;
        }
        private void Save()
        {
            if(busy)return;busy=true;save.IsEnabled=false;feedback.Text="";feedback.Visibility=Visibility.Collapsed;
            try
            {
                if(!tierRows.CommitEdit(DataGridEditingUnit.Cell,true)||!tierRows.CommitEdit(DataGridEditingUnit.Row,true)||!couponRows.CommitEdit(DataGridEditingUnit.Cell,true)||!couponRows.CommitEdit(DataGridEditingUnit.Row,true))throw new InvalidOperationException("Finish editing the highlighted table cell.");
                submitted=true;var offer=Capture();
                if(offer==null||currentErrors.Count>0){feedback.Text="Review the highlighted fields.";feedback.Visibility=Visibility.Visible;GoToFirstError();return;}
                if(bundleChoice.AllIds.Length>0){RememberError("Bundle","Add these products to a bundle group, or remove the selection.");RenderValidation();GoToFirstError();return;}
                if(!string.IsNullOrWhiteSpace(groupName.Text)){RememberError("Group","Create this customer group or clear its name.");RenderValidation();GoToFirstError();return;}
                PromotionStore.Save(offer,revision,identities.ToArray());saveCommitted=true;DialogResult=true;
            }
            catch(Exception error)
            {
                feedback.Text=error.Message;feedback.Visibility=Visibility.Visible;
                if(currentErrors.Count>0){RenderValidation();GoToFirstError();}
            }
            finally{busy=false;save.IsEnabled=true;}
        }
    }
}
