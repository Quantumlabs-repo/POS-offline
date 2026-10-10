using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace YourPOS.Desktop.Shell;

/// <summary>
/// View code-behind for the shell: only F6 region cycling (rail, page, status bar; DESIGN-SYSTEM §10.3 rule 4). Focus work is a
/// view concern; [Win] verification.
/// </summary>
public partial class ShellView : UserControl
{
    public ShellView() => InitializeComponent();

    /// <summary>Moves keyboard focus to the next (or previous) region that can take it.</summary>
    public void CycleRegion(bool backwards)
    {
        var regions = new List<Func<bool>> { FocusRail, FocusPage, FocusStatusBar };
        var current = CurrentRegion();
        for (var step = 1; step <= regions.Count; step++)
        {
            var index = ((current + (backwards ? -step : step)) % regions.Count + regions.Count) % regions.Count;
            if (regions[index]())
            {
                return;
            }
        }
    }

    private int CurrentRegion()
    {
        if (Keyboard.FocusedElement is not DependencyObject focused)
        {
            return -1;
        }

        if (Rail.IsAncestorOf(focused))
        {
            return 0;
        }

        return ContentRegion.IsAncestorOf(focused) ? 1 : 2;
    }

    private bool FocusRail()
    {
        if (Rail.Visibility != Visibility.Visible || Rail.Items.Count == 0)
        {
            return false;
        }

        var item = Rail.SelectedItem ?? Rail.Items[0];
        if (Rail.ItemContainerGenerator.ContainerFromItem(item) is ListBoxItem container)
        {
            return container.Focus();
        }

        return Rail.Focus();
    }

    private bool FocusPage() => ContentRegion.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));

    private bool FocusStatusBar()
    {
        var bar = VisualTreeWalker.Find<StatusBarView>(this);
        return bar is not null && bar.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }
}
