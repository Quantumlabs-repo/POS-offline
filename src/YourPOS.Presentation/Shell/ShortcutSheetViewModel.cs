using CommunityToolkit.Mvvm.Input;
using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Shell;

/// <summary>A titled group of shortcuts in the F1 sheet.</summary>
public sealed record ShortcutGroup(LocalizedText Title, IReadOnlyList<ShortcutEntry> Entries);

/// <summary>The F1 keyboard-shortcut sheet (DESIGN-SYSTEM §10.1): a form-size dialog listing <see cref="ShortcutEntry"/> key-caps by group.</summary>
public sealed partial class ShortcutSheetViewModel : DialogViewModel<bool>
{
    public ShortcutSheetViewModel(IEnumerable<ShortcutEntry> entries)
        : base(LocalizedText.Of("Shortcuts.Sheet.Title"), DialogSize.Form)
    {
        ArgumentNullException.ThrowIfNull(entries);
        Groups =
        [
            .. entries
                .GroupBy(entry => entry.Group, StringComparer.Ordinal)
                .Select(group => new ShortcutGroup(LocalizedText.Of(group.Key), [.. group])),
        ];
    }

    public IReadOnlyList<ShortcutGroup> Groups { get; }

    [RelayCommand]
    private void CloseSheet() => Close(true);
}
