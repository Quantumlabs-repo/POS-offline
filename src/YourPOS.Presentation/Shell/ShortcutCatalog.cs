using YourPOS.Application.Abstractions.Hardware;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Shell;

/// <summary>
/// One keyboard shortcut for the F1 sheet (DESIGN-SYSTEM §10.1). <paramref name="Keys"/> is the untranslated key name
/// ("Ctrl+B", "F12"), always shown LTR as key-caps. <paramref name="Group"/> is a resource key for the sheet section.
/// <paramref name="RequiresDevice"/> hides the entry while that optional device is not usable (F7/F11 only for an
/// enabled receipt printer / cash drawer, DESIGN-SYSTEM §10.1).
/// </summary>
public sealed record ShortcutEntry(string Group, string Keys, LocalizedText Description, HardwareDevice? RequiresDevice = null);

/// <summary>The shortcuts that work on this PC, in registration order (DESIGN-SYSTEM §10.1 "Lists only what works on this PC").</summary>
public interface IShortcutCatalog
{
    IReadOnlyList<ShortcutEntry> Current { get; }
}

/// <summary>Catalog over the <see cref="ShortcutEntry"/> instances registered in DI, filtered by the hardware profile.</summary>
public sealed class ShortcutCatalog(IEnumerable<ShortcutEntry> entries, IHardwareProfile hardware) : IShortcutCatalog
{
    private readonly IReadOnlyList<ShortcutEntry> _entries = [.. entries];

    public IReadOnlyList<ShortcutEntry> Current => [.. _entries.Where(IsAvailable)];

    private bool IsAvailable(ShortcutEntry entry) => entry.RequiresDevice switch
    {
        HardwareDevice.ReceiptPrinter => hardware.ReceiptPrinter.IsReady,
        HardwareDevice.CashDrawer => hardware.CashDrawer.IsReady,
        _ => true,
    };

    /// <summary>The global shortcuts the Phase 3 shell implements (DESIGN-SYSTEM §10.1); later phases register their own.</summary>
    public static IReadOnlyList<ShortcutEntry> GlobalEntries { get; } =
    [
        new("Shortcuts.Group.Global", "F1", LocalizedText.Of("Shortcuts.Shell.Help")),
        new("Shortcuts.Group.Global", "Ctrl+R", LocalizedText.Of("Shortcuts.Shell.Register")),
        new("Shortcuts.Group.Global", "Ctrl+B", LocalizedText.Of("Shortcuts.Shell.BackOffice")),
        new("Shortcuts.Group.Global", "Ctrl+L", LocalizedText.Of("Shortcuts.Shell.Lock")),
        new("Shortcuts.Group.Global", "Ctrl+1–9", LocalizedText.Of("Shortcuts.Shell.RailItem")),
        new("Shortcuts.Group.Global", "Esc", LocalizedText.Of("Shortcuts.Shell.Close")),
    ];
}
