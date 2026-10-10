using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace YourPOS.Desktop.Shell;

/// <summary>Opens a button's context menu as a drop-down (shared by the top bar and the Register header).</summary>
internal static class UserMenu
{
    public static void Open(Button owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (owner.ContextMenu is not { } menu)
        {
            return;
        }

        menu.PlacementTarget = owner;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }
}
