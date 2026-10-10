using System.ComponentModel;

namespace YourPOS.Presentation.Status;

/// <summary>
/// The status bar message region (DESIGN-SYSTEM §7.9). Rules:
/// <list type="bullet">
/// <item>Info/Success messages auto-clear after 6 s (or their own duration).</item>
/// <item>Warning/Error messages persist until dismissed or replaced by a newer message of equal or higher severity; a
/// newer message of LOWER severity is dropped while a persistent one is showing.</item>
/// <item><b>Conditions</b> are persistent states with a stable key (device warning, draft-save failure, database
/// unavailable). The region shows the latest transient message while it is active, otherwise the most severe active
/// condition (the most recently set among equals), otherwise nothing.</item>
/// </list>
/// Properties may change on any thread (timer); subscribers marshal to the UI thread.
/// </summary>
public interface IStatusMessageService : INotifyPropertyChanged
{
    /// <summary>What the message region shows now (see the type remarks), or <see langword="null"/>.</summary>
    StatusMessage? Current { get; }

    /// <summary>True when <see cref="Current"/> is an Error (the view uses an assertive live region), otherwise polite.</summary>
    bool IsAssertive { get; }

    /// <summary>Posts a transient message.</summary>
    void Post(StatusMessage message);

    /// <summary>Clears the current transient message (the user dismissed it); conditions stay.</summary>
    void Dismiss();

    /// <summary>Sets or replaces the persistent condition <paramref name="conditionKey"/>.</summary>
    void SetCondition(string conditionKey, StatusMessage message);

    /// <summary>Removes the condition; a no-op when it is not set.</summary>
    void ClearCondition(string conditionKey);
}
