using CommunityToolkit.Mvvm.ComponentModel;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Navigation;

/// <summary>One rail entry (DESIGN-SYSTEM §7.13). The rail template reads <see cref="IconKind"/> and <see cref="StartsGroup"/>; the label is <see cref="Label"/>.</summary>
public sealed partial class NavigationItemViewModel(NavigationDestination destination, bool startsGroup) : ObservableObject
{
    public NavigationDestination Destination { get; } = destination;

    public LocalizedText Label { get; } = LocalizedText.Of(destination.LabelKey);

    public string IconKind { get; } = destination.IconKind;

    /// <summary>True for the first visible item of a group other than the first: the rail draws a 1 px divider above it.</summary>
    public bool StartsGroup { get; } = startsGroup;

    /// <summary>Optional badge text such as "1 open sale" (Phase 7). Null hides it.</summary>
    [ObservableProperty]
    private LocalizedText? _badge;
}
