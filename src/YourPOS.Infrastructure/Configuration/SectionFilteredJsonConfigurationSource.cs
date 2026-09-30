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

    public override IConfigurationProvider Build(IConfigurationBuilder builder)
    {
        EnsureDefaults(builder);
        return new Provider(this);
    }

    private sealed class Provider(SectionFilteredJsonConfigurationSource source) : JsonConfigurationProvider(source)
    {
        private readonly IReadOnlyCollection<string> _allowed = source.AllowedSections;

        public override void Load(Stream stream)
        {
            base.Load(stream);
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
