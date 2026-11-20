using System.ComponentModel;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using static Xpos.UI.Views.CustomerUi;
namespace Xpos.UI.Views;
public sealed partial class OffersView
{
    private sealed partial class OfferEditor
    {
        private string? editBaseline;private bool saveCommitted,discardConfirmed,askingDiscard;
        private Button CloseButton()
        {
            var button=new Button{Width=36,Height=36,MinWidth=36,MinHeight=36,MaxWidth=36,MaxHeight=36,Padding=new Thickness(0),Background=Brushes.White,BorderBrush=CustomerUi.Line,BorderThickness=new Thickness(1),VerticalContentAlignment=VerticalAlignment.Center,HorizontalContentAlignment=HorizontalAlignment.Center,ToolTip="Close (Esc)"};
            button.Content=new System.Windows.Shapes.Path{Data=Geometry.Parse("M 2,2 L 14,14 M 14,2 L 2,14"),Width=14,Height=14,Stretch=Stretch.Uniform,Stroke=Paint("#515963"),StrokeThickness=1.8,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
            button.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
                <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
                  <Border x:Name="Face" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="1" CornerRadius="8">
                    <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Face" Property="Background" Value="#F1F3F5"/></Trigger>
                    <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="Face" Property="BorderBrush" Value="#72AA60"/></Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
                """);
            System.Windows.Automation.AutomationProperties.SetName(button,"Close offer dialog");button.Click+=(_,_)=>RequestClose();return button;
        }
        private void InitializeCloseProtection()
        {
            Loaded+=(_,_)=>editBaseline=EditSnapshot();Closing+=CheckClosing;
            PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){e.Handled=true;if(!e.IsRepeat)RequestClose();}};
        }
        private void RequestClose(){if(!busy&&!askingDiscard)Close();}
        private void CheckClosing(object? sender,CancelEventArgs e)
        {
            if(saveCommitted||discardConfirmed)return;
            if(askingDiscard){e.Cancel=true;return;}
            if(!OfferProgressPolicy.Dirty(editBaseline,EditSnapshot(),saveCommitted))return;
            askingDiscard=true;
            try{if(ConfirmDiscard())discardConfirmed=true;else e.Cancel=true;}
            finally{askingDiscard=false;}
        }
        private bool ConfirmDiscard()
        {
            var dialog=new Window{Owner=this,Title="Unsaved changes",Width=Math.Min(440,Math.Max(280,ActualWidth-32)),SizeToContent=SizeToContent.Height,MaxHeight=Math.Max(180,ActualHeight-24),WindowStartupLocation=WindowStartupLocation.CenterOwner,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,FontFamily=FontFamily,Background=Brushes.White,ShowInTaskbar=false};
            dialog.Resources.MergedDictionaries.Add(OfferResources());var body=new StackPanel{Margin=new Thickness(20)};
            var message=Text("You have unsaved changes. Discard them?",16,true);message.TextWrapping=TextWrapping.Wrap;body.Children.Add(message);
            var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,18,0,0)};
            var keep=Action("Keep Editing",()=>dialog.DialogResult=false);keep.IsDefault=true;keep.IsCancel=true;keep.Margin=new Thickness(0,0,8,6);
            var discard=Action("Discard Changes",()=>dialog.DialogResult=true,primary:true);discard.Margin=new Thickness(0,0,0,6);buttons.Children.Add(keep);buttons.Children.Add(discard);body.Children.Add(buttons);
            dialog.Content=new Border{Child=body,BorderBrush=CustomerUi.Line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10)};dialog.Loaded+=(_,_)=>keep.Focus();
            return dialog.ShowDialog()==true;
        }
        private string EditSnapshot() => JsonSerializer.Serialize(new
        {
            Name=name.Text,Type=type.SelectedIndex,Target=target.SelectedValue,Reward=reward.SelectedValue,Value=value.Text,Enabled=enabled.IsChecked,
            Description=description.Text,Reference=reference.Text,Numbers=numbers.OrderBy(p=>p.Key).Select(p=>new{p.Key,p.Value.Text}),
            Start=startDate.SelectedDate,StartText=startDate.Text,End=endDate.SelectedDate,EndText=endDate.Text,Times=useTimes.IsChecked,StartTime=startTime.Text,EndTime=endTime.Text,
            DailyStart=dailyStart.Text,DailyEnd=dailyEnd.Text,Weekdays=days.SelectedItems.Cast<DayOfWeek>().Order(),
            Products=selected.AllIds,RewardProducts=rewards.AllIds,PendingBundle=bundleChoice.AllIds,WeightUnit=weightUnit.SelectedIndex,VolumeUnit=volumeUnit.SelectedIndex,
            Categories=categories.SelectedItems.Cast<string>().Order(StringComparer.Ordinal),Payments=payments.SelectedItems.Cast<string>().Order(StringComparer.Ordinal),
            Customers=people.SelectedItems.Cast<Xpos.UI.Models.Customer>().Select(c=>c.Id).Order(),Bank=bank.Text,GroupName=groupName.Text,
            Groups=groups.OrderBy(g=>g.Name,StringComparer.Ordinal).Select(g=>new{g.Name,Members=g.Members.Order()}),Identities=identities.OrderBy(i=>i.CustomerId),
            Bundle=bundle.Select(p=>new{Products=p.Products.Order(),p.Quantity,p.Optional}),TierBasis=tierBasis.SelectedValue,
            Tiers=tierRows.Items.OfType<TierEntry>().Where(t=>!string.IsNullOrWhiteSpace(t.Threshold)||!string.IsNullOrWhiteSpace(t.Value)).Select(t=>new{t.Threshold,t.Value}),
            Coupons=couponRows.Items.OfType<CouponEntry>().Where(c=>!string.IsNullOrWhiteSpace(c.Code)||!string.IsNullOrWhiteSpace(c.Total)||!string.IsNullOrWhiteSpace(c.Customer)).Select(c=>new{c.Code,c.Total,c.Customer}),
            PendingBirthdayCustomer=(fields["BirthdayDate"].Input as Panel)?.Children.OfType<ComboBox>().FirstOrDefault()?.SelectedItem is Xpos.UI.Models.Customer pendingCustomer?pendingCustomer.Id:(Guid?)null,
            PendingBirthday=(fields["BirthdayDate"].Input as Panel)?.Children.OfType<DatePicker>().FirstOrDefault()?.SelectedDate,
            PendingBirthdayText=(fields["BirthdayDate"].Input as Panel)?.Children.OfType<DatePicker>().FirstOrDefault()?.Text,
            Strict=strict.IsChecked,Stack=stack.IsChecked,Loyalty=loyalty.IsChecked,First=first.IsChecked,Birthday=birthday.IsChecked
        });
    }
}
