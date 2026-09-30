using YourPOS.Application.Tests.TestSupport;

namespace YourPOS.Application.Tests.Localization;

/// <summary>A neutral (English) resource file and its Arabic counterpart (ARCHITECTURE §11.6).</summary>
internal sealed record ResourcePair(string NeutralPath, string ArabicPath)
{
    public string Label => RepositoryPaths.Relative(NeutralPath);

    public IReadOnlyDictionary<string, string> LoadNeutral() => Load(NeutralPath);

    public IReadOnlyDictionary<string, string> LoadArabic() => Load(ArabicPath);

    private static IReadOnlyDictionary<string, string> Load(string path)
    {
        File.Exists(path).ShouldBeTrue(
            $"Resource file '{RepositoryPaths.Relative(path)}' is missing. Every UI string lives in Strings.resx (en) and Strings.ar.resx (ARCHITECTURE §11.6).");
        return ResxFile.LoadStrings(path);
    }
}

internal static class LocalizationResources
{
    /// <summary>The Desktop UI strings. Required from Phase 1 on.</summary>
    public static ResourcePair UiStrings { get; } = new(
        RepositoryPaths.Combine("src", "YourPOS.Desktop", "Resources", "Strings.resx"),
        RepositoryPaths.Combine("src", "YourPOS.Desktop", "Resources", "Strings.ar.resx"));

    /// <summary>The UI strings plus every ReceiptStrings.resx found under src/ (Infrastructure receipt renderer, Phase 13).</summary>
    public static IReadOnlyList<ResourcePair> AllPairs()
        => RepositoryPaths.SourceFiles("src", "ReceiptStrings.resx")
            .Select(path => new ResourcePair(path, Path.Combine(Path.GetDirectoryName(path)!, "ReceiptStrings.ar.resx")))
            .Prepend(UiStrings)
            .ToList();
}
