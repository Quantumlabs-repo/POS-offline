using System.Windows;
using System.Windows.Media;

namespace YourPOS.Desktop.Shell;

/// <summary>Finds the first descendant of a type in the visual tree (view code-behind helper).</summary>
internal static class VisualTreeWalker
{
    public static T? Find<T>(DependencyObject root)
        where T : DependencyObject
    {
        ArgumentNullException.ThrowIfNull(root);
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var index = 0; index < count; index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match)
            {
                return match;
            }

            if (Find<T>(child) is { } nested)
            {
                return nested;
            }
        }

        return null;
    }
}
