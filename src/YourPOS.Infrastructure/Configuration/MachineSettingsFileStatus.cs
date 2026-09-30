namespace YourPOS.Infrastructure.Configuration;

/// <summary>
/// Whether <c>config\appsettings.machine.json</c> could be parsed on its last (re)load (U15). The machine file holds
/// optional-capability settings and is user-editable, so a syntax error must not stop the POS: the load error is
/// swallowed, every machine section falls back to its defaults, and this status lets <c>HardwareProfile</c> report
/// <c>SettingsFileUnreadable</c> (warning shown) instead of silently treating the devices as disabled.
/// Written by the configuration provider (load and file-watcher threads), read by consumers.
/// </summary>
public sealed class MachineSettingsFileStatus
{
    private volatile string? _unreadablePath;

    /// <summary>
    /// True when the last load attempt failed and the file still exists. A file deleted after a failed load is
    /// "missing", which is valid (defaults), so the status clears without a successful parse.
    /// </summary>
    public bool IsUnreadable => _unreadablePath is { } path && File.Exists(path);

    internal void MarkReadable() => _unreadablePath = null;

    internal void MarkUnreadable(string path) => _unreadablePath = path;
}
