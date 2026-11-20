using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Xpos.UI.Models;
using static Xpos.UI.Views.CustomerUi;

namespace Xpos.UI.Views;

public sealed partial class OffersView
{
    private Border OfferRow(Promotion offer, OfferProduct? product, int number)
    {
        var rule = PromotionRules.For(offer);
        var cell = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        cell.Children.Add(Text(offer.Name, 14, true));
        if (PreviewOffers.Any(p => p.Id == offer.Id)) cell.Children.Add(Text("UI Preview · not saved", 11, color: Muted));
        var applies = offer.ProductIds.Length > 0 ? ProductNames(offer, offer.ProductIds) :
            rule.Categories.Length > 0 ? string.Join(", ", rule.Categories) : rule.Scope == OfferScope.Bundle ? $"{rule.Bundle.Length} bundle groups" : "Eligible cart";
        var conditions = Text(OfferSummary(offer), 12); conditions.TextWrapping = TextWrapping.Wrap;
        var dates = Text($"{Local(offer.Starts):dd MMM yy, HH:mm}\n{Local(offer.Ends):dd MMM yy, HH:mm}", 12);
        dates.ToolTip = $"{Local(offer.Starts):f} – {Local(offer.Ends):f} ({catalog.TimeZoneId})";
        var state = offer.Status(DateTimeOffset.UtcNow);
        var badge = Card(Text(state, 12, true, state == "Active" ? Green : Muted), 0,
            Paint(state switch { "Active" => "#D3F6C9", "Scheduled" => "#DFEBFD", "Expired" => "#FFF1E0", _ => "#E6E7EB" }));
        badge.Padding = new Thickness(7, 4, 7, 4); badge.BorderThickness = new Thickness(0); badge.HorizontalAlignment = HorizontalAlignment.Left; badge.VerticalAlignment = VerticalAlignment.Center;
        var edit = Action("", () => EditOffer(offer), CustomerUi.Edit); edit.ToolTip = "Edit Offer";
        var delete = Action("", () => Delete(offer), Trash, color: Paint("#AD2325")); delete.ToolTip = "Delete Offer";
        var menu = new ContextMenu { Style = (Style)FindResource("ProductMenu"), FontFamily = FontFamily };
        menu.Resources.MergedDictionaries.Add(OfferResources());
        void Item(string label, string glyph, Action action)
        { var item = new MenuItem { Header = label, Icon = Icon(glyph, 18) }; item.Click += (_, _) => { menu.IsOpen = false; action(); }; menu.Items.Add(item); }
        Item("View Offer Details", TagGlyph, () => ViewOffer(offer));
        Item("Duplicate Offer", Layers, () => EditOffer(offer, true));
        menu.Items.Add(new Separator { Style = (Style)FindResource("ProductMenuSeparator") });
        Item(offer.Enabled ? "Deactivate" : "Activate", Pause, () => Toggle(offer));
        var more = Action("", () => { }, "M 12,3 V 5 M 12,11 V 13 M 12,19 V 21"); more.ContextMenu = menu; more.ToolTip = "More offer actions";
        more.Click += (_, _) => { menu.PlacementTarget = more; menu.Placement = PlacementMode.Bottom; menu.IsOpen = true; };
        var actions = Horizontal(edit, delete, more);
        foreach (var button in actions.Children.OfType<Button>()) { button.Padding = new Thickness(4, 0, 4, 0); button.Margin = new Thickness(0, 0, 4, 0); }
        var row = Line(false, Text(number.ToString(), 13), cell, Text(rule.Scope.ToString(), 12, true),
            Text(applies.Length == 0 ? "Preview products" : applies, 12), conditions, dates, badge, actions);
        row.MouseEnter += (_, _) => row.Background = Paint("#F2FAEB"); row.MouseLeave += (_, _) => row.Background = Brushes.White; return row;
    }
    private bool OfferDialog(string title, FrameworkElement body, string confirm, Func<bool> save)
    {
        var area = SystemParameters.WorkArea;
        var window = new Window { Owner = Window.GetWindow(this), Title = title, Width = Math.Min(840, area.Width - 30), Height = Math.Min(740, area.Height - 30),
            MaxHeight = area.Height - 20, MinHeight = Math.Min(300, area.Height - 30), MinWidth = 340, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Paint("#FAFBFC"), FontFamily = FontFamily, UseLayoutRounding = true, ShowInTaskbar = false };
        window.Resources.MergedDictionaries.Add(OfferResources());
        var root = new DockPanel { Margin = new Thickness(20) }; var footer = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var busy = false; var accept = Action(confirm, () => { }, primary: true);
        accept.Click += (_, _) => { if (busy) return; busy = true; accept.IsEnabled = false; try { if (save()) window.DialogResult = true; } finally { busy = false; accept.IsEnabled = true; } };
        accept.MinHeight = 40; var cancel = Action("Cancel", () => window.DialogResult = false); cancel.IsCancel = true; cancel.Margin = new Thickness(10, 0, 0, 0); cancel.MinHeight = 40;
        footer.Children.Add(accept); footer.Children.Add(cancel); DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        var scroll = Scroll(body); scroll.Padding = new Thickness(0, 0, 8, 0); root.Children.Add(scroll); window.Content = root; return window.ShowDialog() == true;
    }
    private void ViewOffer(Promotion offer)
    {
        var panel = new StackPanel(); DescribeOffer(panel, offer, false);
        OfferDialog("Offer Details", panel, "Close", () => true);
    }
}
