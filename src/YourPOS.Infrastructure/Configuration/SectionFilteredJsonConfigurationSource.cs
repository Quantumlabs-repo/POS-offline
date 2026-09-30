using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;

namespace YourPOS.Infrastructure.Configuration;

/// <summary>
/// A JSON file source that keeps only the listed top-level sections and drops every other key (on load and on
/// reload). The ProgramData files carry different NTFS ACLs (SECURITY.md §10): Users may modify
/// <c>appsettings.machine.json</c> but only read <c>connection.json</c>, so the machine file must not be able to
/// override the database target (or anything else outside its documented sections).
/// </summary>
internal sealed class SectionFilteredJsonConfigurationSource : JsonConfigurationSource
{
    public required IReadOnlyCollection<string> AllowedSections { get; init; }

    /// <summary>
    /// When set, a file that cannot be parsed never throws (U15): the error is recorded here, the file contributes no
    /// keys (defaults apply) and the caller logs and surfaces it. When null, a parse error fails the load as usual.
    /// </summary>
    public MachineSettingsFileStatus? TolerateParseErrors { get; init; }

    public override IConfigurationProvider Build(IConfigurationBuilder builder)
    {
        EnsureDefaults(builder);
        if (TolerateParseErrors is { } status)
        {
            OnLoadException = context =>
            {
                var file = Path is null ? null : FileProvider?.GetFileInfo(Path).PhysicalPath;
                status.MarkUnreadable(file ?? Path ?? string.Empty);
                context.Ignore = true;
            };
        }

        return new Provider(this);
    }

    private sealed class Provider(SectionFilteredJsonConfigurationSource source) : JsonConfigurationProvider(source)
    {
        private readonly IReadOnlyCollection<string> _allowed = source.AllowedSections;
        private readonly MachineSettingsFileStatus? _status = source.TolerateParseErrors;
        private readonly string _path = source.Path is { } p && source.FileProvider?.GetFileInfo(p).PhysicalPath is { } physical
            ? physical
            : source.Path ?? string.Empty;

        /// <summary>
        /// The file is opened outside the part that <c>OnLoadException</c> covers, so a file that exists but cannot be
        /// opened (locked by an antivirus scan or an editor, broken ACL) is tolerated here too (U15).
        /// </summary>
        public override void Load()
        {
            if (_status is null)
            {
                base.Load();
                return;
            }

            try
            {
                base.Load();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Data = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
                _status.MarkUnreadable(_path);
            }
        }

        public override void Load(Stream stream)
        {
            base.Load(stream);
            _status?.MarkReadable();
            foreach (var key in Data.Keys.Where(k => !IsAllowed(k)).ToList())
            {
                Data.Remove(key);
            }
        }

        private bool IsAllowed(string key)
        {
            var separator = key.IndexOf(ConfigurationPath.KeyDelimiter, StringComparison.Ordinal);
            var section = separator < 0 ? key : key[..separator];
            return _allowed.Contains(section, StringComparer.OrdinalIgnoreCase);
        }
    }
}
