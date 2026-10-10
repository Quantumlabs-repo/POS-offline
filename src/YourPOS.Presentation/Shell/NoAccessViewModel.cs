using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Shell;

/// <summary>
/// Blocking state shown when the signed-in account may open no page (DESIGN-SYSTEM §11): "No pages are available for
/// this account." and "Ask the store owner for access." The view renders a BlockingState.
/// </summary>
public sealed class NoAccessViewModel
{
    public LocalizedText Heading { get; } = LocalizedText.Of("Shell.NoAccess.Heading");

    public LocalizedText Message { get; } = LocalizedText.Of("Shell.NoAccess.Message");
}
