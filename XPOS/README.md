# XPOS Grocery UI
Windows WPF source project, using .NET 10. No external NuGet dependencies.

## Run
Install the .NET 10 SDK on Windows. Open Xpos.UI.csproj in Visual Studio with the .NET desktop development workload, or run:

    dotnet run --project Xpos.UI.csproj

## Scope
Seven screens use one shared theme in Themes/Shared.xaml. Small page builders live in Controls/Ui.cs. Each screen has its own file.
Navigation, product search, adding sample products, cart editing, holding/resuming bills, cash payment preview, receipt search, and finance entry/reconciliation work in memory.
F2 opens checkout. Select a product and click Add selected item.
The dashboard/report/history figures are static example receipts. Checkout previews do not post sales. Sample changes disappear on exit.
This UI iteration uses code-created page controls to keep screen files compact. The shell and styles are XAML.
The XPOS wordmark is text. The custom image logo is not embedded.
Printing, persistence, barcode keyboard handling, weighted quantities, discounts, actual returns, CSV operations, licensing and production finance are later integration work.
Default sample dates follow the local PC date.

## Verification
XAML and project XML were parsed successfully. This package was generated on Linux without a .NET SDK. Compilation and Windows rendering have not been verified. Run and review on Windows before integrating.
