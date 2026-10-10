using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Dialogs;

/// <summary>Whether a confirmation guards a destructive or financial action (safe option is the default) or is a plain choice.</summary>
public enum ConfirmKind
{
    Normal,
    Destructive,
}

/// <summary>
/// A confirmation (DESIGN-SYSTEM §7.8). Title phrased as the action ("Cancel this sale?"), message states the
/// consequence with specifics, the confirm label names the action ("Cancel sale") and the cancel label names the
/// alternative ("Keep sale").
/// </summary>
public sealed record ConfirmRequest(
    LocalizedText Title,
    LocalizedText Message,
    LocalizedText ConfirmLabel,
    LocalizedText CancelLabel,
    ConfirmKind Kind = ConfirmKind.Normal);

/// <summary>Field direction of a prompt input (DESIGN-SYSTEM §13.8): names are Auto, codes are Ltr.</summary>
public enum PromptInputDirection
{
    Auto,
    Ltr,
}

/// <summary>A single-line input dialog. <see cref="Validate"/> returns an error text, or <see langword="null"/> when the value is acceptable.</summary>
public sealed record PromptRequest(
    LocalizedText Title,
    LocalizedText Label,
    LocalizedText ConfirmLabel,
    LocalizedText CancelLabel,
    string InitialValue = "",
    int MaxLength = 200,
    PromptInputDirection Direction = PromptInputDirection.Auto,
    Func<string, LocalizedText?>? Validate = null);
