using System.Windows;
using Xpos.UI.Controls;
using Xpos.UI.Models;
namespace Xpos.UI.Views;
public sealed partial class OffersView
{
    private void EditOffer(Promotion? existing, bool duplicate = false)
    {
        if (existing != null && PreviewOffers.Any(p => p.Id == existing.Id)) { ViewOffer(existing); return; }
        try
        {
            var editor = new OfferEditor(this, existing, duplicate);
            if (editor.ShowDialog() == true) Refresh();
        }
        catch (Exception error) { Ui.Notice("The offer form could not be opened. " + error.Message); }
    }
}
