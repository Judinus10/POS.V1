using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Xpos.Application.Hardware;
using Xpos.Application.Settings;
using Xpos.Application.Security;

namespace Xpos.UI.Views;

public sealed partial class SettingsView
{
    private FrameworkElement HardwareDiagnostics()
    {
        var body = SectionBody("Hardware diagnostics", "Tests use saved settings. Save Changes before testing.", DashboardIcons.Printer);
        var result = Label("No test run yet.", 13); result.TextWrapping = TextWrapping.Wrap;
        void Run(Action test) { try { OperationAccess.Require(Permission.Settings); test(); } catch(Exception ex) { result.Text = ex.Message; } }
        var actions = new WrapPanel();
        actions.Children.Add(Button("List Windows printers", () => Run(() => {
            var names = WindowsHardware.Printers(); result.Text = names.Length == 0 ? "No Windows printer queues found." : string.Join("\n", names);
        }), DashboardIcons.Printer));
        actions.Children.Add(Button("Choose Label Printer", () => Run(() => {
            var dialog = new PrintDialog(); if(dialog.ShowDialog()!=true || dialog.PrintQueue==null) return;
            draft.Values["label_printer"] = dialog.PrintQueue.FullName; DisplaySection();
        }), DashboardIcons.Printer));
        actions.Children.Add(Button("Check receipt printer", () => Run(() => result.Text = WindowsHardware.Status(App.Settings.Read().Printer)), DashboardIcons.Printer));
        actions.Children.Add(Button("Check label printer", () => Run(() => {
            var name = App.Settings.Read().Get("label_printer"); if(string.IsNullOrWhiteSpace(name)) throw new InvalidOperationException("Select and save a label printer first.");
            result.Text = WindowsHardware.Status(name);
        }), DashboardIcons.Printer));
        actions.Children.Add(Button("Print test receipt", () => Run(() => {
            var p=App.Settings.Read();
            ReceiptPrintJob.Print(p,"XPOS TEST RECEIPT",new[]{"XPOS HARDWARE TEST", "Not a sale · no payment taken", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),"Check paper width, alignment and legibility."},"Test receipt");
            result.Text = "Check the Windows queue and physical output if you submitted the test.";
        }), DashboardIcons.Printer));
        var labelTest = Button("Print test label", () => {}, DashboardIcons.Printer);
        labelTest.Click += async (_,_) => {
            labelTest.IsEnabled = false;
            try { OperationAccess.Require(Permission.Settings); await ProductsView.TestLabel(App.Settings.Read()); result.Text = "Windows accepted the test label. Check the printed label and scan XPOS-TEST in the scanner test field."; }
            catch(Exception ex) { result.Text = "Test label not confirmed: " + ex.Message; }
            finally { labelTest.IsEnabled = true; }
        }; actions.Children.Add(labelTest);
        actions.Children.Add(Button("Test cash drawer", () => Run(() => {
            var p=App.Settings.Read();
            if(MessageBox.Show(Window.GetWindow(this),"This sends a real ESC/POS drawer pulse (pin 2, 50 ms on/off). Confirm the printer and drawer manual support this command, the drawer is clear to open, and you have permission. Continue?", "Physical drawer test",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes) return;
            var job=WindowsHardware.PulseDrawer(p,"Test drawer",Guid.NewGuid().ToString("N"));
            if(job!=null && MessageBox.Show(Window.GetWindow(this),"Did the physical drawer actually open? Confirm only after checking.","Confirm drawer test",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes){
                HardwareJobs.ConfirmDrawerTest(job.Id);result.Text="Physical drawer opening confirmed. You may enable automatic opening in Cash Drawer & Finance.";
            }else result.Text="Windows accepted the command but physical opening is not confirmed. Automatic opening is not enabled by this test.";
        }), DashboardIcons.Printer));
        body.Children.Add(actions); body.Children.Add(result);
        var guide = Label("Scanner test (keyboard-wedge USB/Bluetooth): focus the input, then scan a barcode. Enter/Tab terminators are reported. Without a suffix, use the manual Check button. No product or sale is changed.",13); guide.TextWrapping=TextWrapping.Wrap; body.Children.Add(guide);
        var scan = new TextBox { MaxLength=256, Margin=new Thickness(0,8,0,8), MinHeight=36 };
        var scanResult=Label("",13); scanResult.TextWrapping=TextWrapping.Wrap;
        void CheckScan(string suffix) {
            var value=scan.Text.Trim(); var expected=App.Settings.Read().Get("scanner_suffix","Enter");
            scanResult.Text=value.Length==0?"No input received.":$"Received {value.Length} characters; terminator: {suffix}. Configured: {expected}. "+(suffix==expected||suffix=="Manual"&&expected=="None"?"Input matches configuration.":"Check scanner configuration.");
            scan.Clear(); scan.Focus();
        }
        scan.PreviewKeyDown += (_,e) => { if((e.Key is Key.Enter or Key.Tab) && Keyboard.Modifiers==ModifierKeys.None && scan.Text.Length>0){e.Handled=true; Run(()=>CheckScan(e.Key==Key.Enter?"Enter":"Tab"));} };
        body.Children.Add(scan); body.Children.Add(Button("Check scanner input",()=>Run(()=>CheckScan("Manual")),Check));body.Children.Add(scanResult);
        var unsupported=Label("Serial/USB drawer adapters, direct scale reading, customer displays and cutter commands require model-specific integration. Windows queue availability is not physical device detection.",13); unsupported.TextWrapping=TextWrapping.Wrap;body.Children.Add(unsupported);
        return Card(body,16);
    }

    private FrameworkElement HardwareHistory()
    {
        var body=SectionBody("Hardware submission history", "Interrupted or failed submissions require physical inspection before deliberate reprinting. No automatic retries.",DashboardIcons.Receipt);
        var rows=new StackPanel(); var note=new TextBox { MaxLength=300, MinHeight=34, Margin=new Thickness(0,6,0,6) };
        var feedbackText=Label("",13); feedbackText.TextWrapping=TextWrapping.Wrap;
        void RefreshJobs()
        {
            rows.Children.Clear();
            try {
                var jobs=HardwareJobs.Read();
                var visible=jobs.OrderByDescending(j=>j.State is HardwareJobState.Submitting or HardwareJobState.NeedsReview).ThenByDescending(j=>j.At).Take(100).ToArray();
                feedbackText.Text=$"Showing {visible.Length} of {jobs.Length} submissions. Submitted = accepted by Windows, not verified physical output.";
                foreach(var j in visible){
                    var item=new StackPanel{Margin=new Thickness(0,8,0,8)};
                    var status=j.State==HardwareJobState.Submitting?"Submitting / unconfirmed":j.State.ToString();
                    var text=Label($"{j.Kind} · {j.Reference} · {status}\n{j.At.LocalDateTime:g} · {j.Operator} · {j.Printer} · {j.Copies} copies/units",13);text.TextWrapping=TextWrapping.Wrap;item.Children.Add(text);
                    if(j.ReviewNote!=null){var reviewed=Label($"Reviewed by {j.ReviewBy}: {j.ReviewNote}",12);reviewed.TextWrapping=TextWrapping.Wrap;item.Children.Add(reviewed);}
                    if(j.State == HardwareJobState.NeedsReview) item.Children.Add(Button("Mark reviewed",()=>{
                        try{if(MessageBox.Show(Window.GetWindow(this),"Confirm you inspected the Windows queue and physical output. This does not send another job.","Review submission",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return; HardwareJobs.Review(j.Id,note.Text);note.Clear();RefreshJobs();}
                        catch(Exception ex){feedbackText.Text=ex.Message;}
                    },Check));
                    rows.Children.Add(item);
                }
            } catch(Exception ex){feedbackText.Text=ex.Message;}
        }
        body.Children.Add(Button("Refresh job history",RefreshJobs,ResetIcon)); body.Children.Add(Label("Review note (required for uncertain jobs)",13)); body.Children.Add(note);body.Children.Add(feedbackText);body.Children.Add(rows);RefreshJobs();
        return Card(body,16);
    }
}
