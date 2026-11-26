using System.Windows;
using System.Windows.Controls;
using Xpos.Application.Security;
using Xpos.Infrastructure.Security;

namespace Xpos.UI.Views;

internal static class AccountDialogs
{
    private static Window Form(Window owner, string title, out StackPanel panel)
    {
        panel = new StackPanel { Margin = new Thickness(24) };
        return new Window { Owner=owner, Title=title, Width=490, SizeToContent=SizeToContent.Height,
            MaxHeight=SystemParameters.WorkArea.Height-40, WindowStartupLocation=WindowStartupLocation.CenterOwner,
            ResizeMode=ResizeMode.NoResize, ShowInTaskbar=false, Content=new ScrollViewer { Content=panel, VerticalScrollBarVisibility=ScrollBarVisibility.Auto } };
    }
    private static void Label(StackPanel panel,string name) => panel.Children.Add(new TextBlock { Text=name, Margin=new Thickness(0,10,0,4), TextWrapping=TextWrapping.Wrap });
    private static TextBox Text(StackPanel panel,string name,string value="") { Label(panel,name); var field=new TextBox { Text=value, MinHeight=32, MaxLength=100 }; panel.Children.Add(field); return field; }
    private static PasswordBox Password(StackPanel panel,string name,int max=128) { Label(panel,name); var field=new PasswordBox { MinHeight=32, MaxLength=max }; panel.Children.Add(field); return field; }
    private static void Button(StackPanel panel,string name,Action action,bool primary=false)
    {
        var button=new Button { Content=name, Margin=new Thickness(0,12,0,0), MinHeight=34, IsDefault=primary };
        button.Click+=(_,_)=>action(); panel.Children.Add(button);
    }
    private static void Attempt(Window window,Action action)
    { try { action(); } catch(InvalidOperationException ex) { MessageBox.Show(window,ex.Message,"XPOS",MessageBoxButton.OK,MessageBoxImage.Warning); } catch(Exception) { MessageBox.Show(window,"The account operation could not be completed. Check local storage and try again.","XPOS",MessageBoxButton.OK,MessageBoxImage.Error); } }
    private static string Confirm(PasswordBox first,PasswordBox second)
    { if(first.Password!=second.Password) throw new InvalidOperationException("Passwords do not match."); return first.Password; }
    private static void ShowRecovery(Window owner,string code)
    {
        var window=Form(owner,"Save your owner recovery code",out var panel);
        Label(panel,"Keep this code in a secure place outside this computer. It is required if the owner forgets the password. The code is shown only now.");
        var field=Text(panel,"Recovery code",code); field.IsReadOnly=true; field.SelectAll();
        Button(panel,"I have saved the code",()=>window.DialogResult=true,true); window.ShowDialog();
    }
    internal static bool Setup(Window owner,LocalAuthentication auth)
    {
        var window=Form(owner,"First-time XPOS setup",out var panel);
        Label(panel,"Create your local shop and owner account. Passwords must contain at least 12 characters.");
        var shop=Text(panel,"Business / shop name"); var branch=Text(panel,"Branch name","Main Branch"); var device=Text(panel,"Counter / device name","Counter 01"); var username=Text(panel,"Owner username");
        var password=Password(panel,"Password"); var confirmation=Password(panel,"Confirm password");
        Button(panel,"Create business",()=>Attempt(window,()=>{ var code=auth.Setup(shop.Text,branch.Text,device.Text,username.Text,Confirm(password,confirmation)); password.Clear(); confirmation.Clear(); ShowRecovery(window,code); window.DialogResult=true; }),true);
        return window.ShowDialog()==true;
    }
    internal static bool ChangePassword(Window owner,LocalAuthentication auth)
    {
        var window=Form(owner,"Change password",out var panel);
        Label(panel,"Use a new password containing at least 12 characters.");
        var old=Password(panel,"Current password"); var next=Password(panel,"New password"); var confirm=Password(panel,"Confirm new password");
        Button(panel,"Change password",()=>Attempt(window,()=>{ auth.ChangePassword(old.Password,Confirm(next,confirm)); window.DialogResult=true; }),true);
        return window.ShowDialog()==true;
    }
    internal static void Recover(Window owner,LocalAuthentication auth)
    {
        var window=Form(owner,"Owner password recovery",out var panel);
        Label(panel,"Other operators must ask the owner to reset their password. Owner recovery requires the code saved during setup.");
        var code=Password(panel,"Owner recovery code",64); var next=Password(panel,"New owner password"); var confirm=Password(panel,"Confirm password");
        Button(panel,"Reset owner password",()=>Attempt(window,()=>{ var newCode=auth.RecoverOwner(code.Password,Confirm(next,confirm)); code.Clear(); next.Clear(); confirm.Clear(); ShowRecovery(window,newCode); window.DialogResult=true; }),true);
        window.ShowDialog();
    }
    internal static void Manage(Window owner,LocalAuthentication auth)
    {
        var window=Form(owner,"Local user accounts",out var panel);
        var users=new ListBox { Height=180, DisplayMemberPath="Username" }; panel.Children.Add(users);
        var detail=new TextBlock { TextWrapping=TextWrapping.Wrap, Margin=new Thickness(0,8,0,0) }; panel.Children.Add(detail);
        void Refresh() { users.ItemsSource=auth.Users(); users.SelectedIndex=0; }
        users.SelectionChanged+=(_,_)=>{ detail.Text=users.SelectedItem is UserSummary u?$"{u.Role} · {(u.Active?"Active":"Disabled")} · {(u.MustChangePassword?"Password change required":"Password set")}":""; };
        Button(panel,"Enable / disable selected account",()=>Attempt(window,()=>{ if(users.SelectedItem is not UserSummary u) throw new InvalidOperationException("Select an account."); auth.SetActive(u.Username,!u.Active); Refresh(); }));
        var reset=Password(panel,"Temporary password for selected account");
        Button(panel,"Reset selected password",()=>Attempt(window,()=>{ if(users.SelectedItem is not UserSummary u) throw new InvalidOperationException("Select an account."); auth.ResetUser(u.Username,reset.Password); reset.Clear(); Refresh(); }));
        Label(panel,"Create operator"); var name=Text(panel,"Username"); Label(panel,"Role");
        var role=new ComboBox { ItemsSource=Enum.GetValues<UserRole>().Where(r=>r!=UserRole.Owner).ToArray(), SelectedItem=UserRole.Cashier, MinHeight=32 }; panel.Children.Add(role);
        var temporary=Password(panel,"Temporary password");
        Button(panel,"Create account",()=>Attempt(window,()=>{ auth.CreateUser(name.Text,(UserRole)role.SelectedItem,temporary.Password); name.Clear(); temporary.Clear(); Refresh(); }));
        Attempt(window,Refresh); window.ShowDialog();
    }
}
