using System;
using System.Linq;
using System.Windows;

namespace Xpos.UI;

internal static class ModernScrollbars
{
    internal static void Install()
    {
        var resources = Application.Current.Resources.MergedDictionaries;
        var source = new Uri("/Xpos.UI;component/Themes/ModernScrollbars.xaml", UriKind.Relative);
        if (resources.Any(dictionary => dictionary.Source == source))
            return;
        resources.Add(new ResourceDictionary { Source = source });
    }
}
