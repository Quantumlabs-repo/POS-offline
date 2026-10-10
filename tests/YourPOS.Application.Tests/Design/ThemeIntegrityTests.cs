using System.Text.RegularExpressions;
using System.Xml.Linq;
using YourPOS.Application.Tests.Localization;
using YourPOS.Application.Tests.TestSupport;

namespace YourPOS.Application.Tests.Design;

/// <summary>
/// Catches on Linux the failures WPF only raises at run time (missing or late StaticResource, duplicate keys, drifting
/// swap dictionaries, missing assets), so the Windows visual review starts from a theme that loads (DESIGN-SYSTEM §14.2).
/// </summary>
public sealed partial class ThemeIntegrityTests
{
    private static readonly XNamespace Xaml = ThemeDictionary.Xaml;

    private static string Themes(params string[] segments) => Path.Combine([ThemeDictionary.ThemesDirectory, .. segments]);

    private static IReadOnlyList<string> MergeOrder() => ThemeDictionary.MergedSources(ThemeDictionary.ThemeEntry);

    [Fact]
    public void ThemeEntry_MergesEveryTokenAndControlFile_AndAppXamlMergesOnlyTheTheme()
    {
        var merged = MergeOrder().Select(path => Path.GetRelativePath(ThemeDictionary.ThemesDirectory, path).Replace('\\', '/')).ToList();
        var onDisk = Directory.EnumerateFiles(ThemeDictionary.ThemesDirectory, "*.xaml", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(ThemeDictionary.ThemesDirectory, path).Replace('\\', '/'))
            .Where(path => path != "Theme.xaml" && path is not ("Tokens/Brushes.HighContrast.xaml" or "Tokens/Typography.Arabic.xaml"))
            .ToList();

        merged.Order().ShouldBe(onDisk.Order(), "Every dictionary under Themes/ (except the two runtime swap overlays) must be merged by Theme.xaml.");

        var app = ThemeDictionary.MergedSources(RepositoryPaths.Combine("src", "YourPOS.Desktop", "App.xaml"));
        app.Select(Path.GetFullPath).ShouldBe([Path.GetFullPath(ThemeDictionary.ThemeEntry)]);
    }

    [Fact]
    public void ThemeKeys_AreUniqueAcrossTheMergedDictionaries()
    {
        var owners = new Dictionary<string, string>(StringComparer.Ordinal);
        var duplicates = new List<string>();
        foreach (var path in MergeOrder())
        {
            foreach (var key in ThemeDictionary.TopLevelKeys(path).Distinct(StringComparer.Ordinal))
            {
                if (!owners.TryAdd(key, Path.GetFileName(path)))
                {
                    duplicates.Add($"{key} in {Path.GetFileName(path)} and {owners[key]}");
                }
            }
        }

        duplicates.ShouldBeEmpty();
        TopLevelKeysAreUniqueWithinEachFile().ShouldBeEmpty();
    }

    private static List<string> TopLevelKeysAreUniqueWithinEachFile()
        => MergeOrder()
            .SelectMany(path => ThemeDictionary.TopLevelKeys(path).GroupBy(key => key, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => $"{Path.GetFileName(path)}: {g.Key}"))
            .ToList();

    [Fact]
    public void EveryResourceReference_InTheThemes_ResolvesInOrder()
    {
        // StaticResource must resolve against dictionaries merged EARLIER (or the same file); DynamicResource against any theme key.
        var all = MergeOrder().SelectMany(ThemeDictionary.TopLevelKeys).ToHashSet(StringComparer.Ordinal);
        var earlier = new HashSet<string>(StringComparer.Ordinal);
        var problems = new List<string>();

        foreach (var path in MergeOrder())
        {
            var document = XDocument.Load(path, LoadOptions.SetLineInfo);
            var own = ThemeDictionary.AllKeys(document);
            var selfMerged = ThemeDictionary.MergedSources(path).SelectMany(ThemeDictionary.TopLevelKeys).ToHashSet(StringComparer.Ordinal);
            foreach (var (kind, key, line) in ThemeDictionary.References(document))
            {
                if (kind == "StaticResource" && !earlier.Contains(key) && !own.Contains(key) && !selfMerged.Contains(key))
                {
                    problems.Add($"{Path.GetFileName(path)} line {line}: StaticResource '{key}' is not defined before this file");
                }
                else if (kind == "DynamicResource" && !all.Contains(key) && !own.Contains(key) && !IsSystemKey(key))
                {
                    problems.Add($"{Path.GetFileName(path)} line {line}: DynamicResource '{key}' is not defined in the theme");
                }
            }

            foreach (var key in ThemeDictionary.TopLevelKeys(path))
            {
                earlier.Add(key);
            }

            foreach (var key in selfMerged)
            {
                earlier.Add(key);
            }
        }

        problems.ShouldBeEmpty();
    }

    [Fact]
    public void EveryResourceReference_InTheViews_ResolvesAgainstTheTheme()
    {
        var themeKeys = MergeOrder().SelectMany(ThemeDictionary.TopLevelKeys).ToHashSet(StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (var path in RepositoryPaths.SourceFiles("src/YourPOS.Desktop", "*.xaml").Where(p => !p.Contains($"{Path.DirectorySeparatorChar}Themes{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
        {
            var document = XDocument.Load(path, LoadOptions.SetLineInfo);
            var local = ThemeDictionary.AllKeys(document);
            problems.AddRange(ThemeDictionary.References(document)
                .Where(reference => !themeKeys.Contains(reference.Key) && !local.Contains(reference.Key) && !IsSystemKey(reference.Key))
                .Select(reference => $"{RepositoryPaths.Relative(path)} line {reference.Line}: {reference.Kind} '{reference.Key}' not found"));
        }

        problems.ShouldBeEmpty();
    }

    [Fact]
    public void HighContrastBrushes_DefineExactlyTheKeysOfTheNormalBrushes()
    {
        var normal = ThemeDictionary.TopLevelKeys(Themes("Tokens", "Brushes.xaml")).ToHashSet(StringComparer.Ordinal);
        var highContrast = ThemeDictionary.TopLevelKeys(Themes("Tokens", "Brushes.HighContrast.xaml")).ToHashSet(StringComparer.Ordinal);

        highContrast.Except(normal).ShouldBeEmpty("High-contrast brushes with no normal counterpart");

        // The drop-shadow color is the one intentional gap: shadows keep their color in high contrast (they carry no meaning).
        normal.Except(highContrast).ShouldBe(["Brush.Shadow"], "Brushes missing from the high-contrast overlay");
    }

    [Fact]
    public void ColorAndBrushTokens_HaveOneBrushPerColor()
    {
        var colors = ColorTokens.Load().Keys.Select(key => key["Color.".Length..]).ToHashSet(StringComparer.Ordinal);
        var brushes = ThemeDictionary.TopLevelKeys(Themes("Tokens", "Brushes.xaml")).Select(key => key["Brush.".Length..]).ToHashSet(StringComparer.Ordinal);

        brushes.SetEquals(colors).ShouldBeTrue($"Colors without a brush: {string.Join(", ", colors.Except(brushes))}; brushes without a color: {string.Join(", ", brushes.Except(colors))}");
    }

    [Fact]
    public void ArabicTypography_OverridesOnlyKeysTheLatinTypographyDefines()
    {
        var latin = ThemeDictionary.TopLevelKeys(Themes("Tokens", "Typography.xaml")).ToHashSet(StringComparer.Ordinal);
        var arabic = ThemeDictionary.TopLevelKeys(Themes("Tokens", "Typography.Arabic.xaml")).ToList();

        arabic.ShouldNotBeEmpty();
        arabic.Where(key => !latin.Contains(key)).ShouldBeEmpty();
        arabic.ShouldAllBe(key => key.StartsWith("LineHeight.", StringComparison.Ordinal));
    }

    [Fact]
    public void LocalizationKeys_UsedInViews_ExistInTheNeutralResources()
    {
        var known = LocalizationResources.UiStrings.LoadNeutral().Keys.ToHashSet(StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (var path in RepositoryPaths.SourceFiles("src/YourPOS.Desktop", "*.xaml"))
        {
            var text = Comments().Replace(File.ReadAllText(path), string.Empty);
            problems.AddRange(TrKey().Matches(text).Select(match => match.Groups[1].Value).Where(key => !known.Contains(key)).Distinct().Select(key => $"{RepositoryPaths.Relative(path)}: {{loc:Tr {key}}}"));
        }

        problems.ShouldBeEmpty();
    }

    [Fact]
    public void Fonts_AreBundledWithTheirLicense_AndTheCompositeFontReferencesThem()
    {
        var fonts = RepositoryPaths.Combine("src", "YourPOS.Desktop", "Fonts");
        foreach (var file in new[] { "NotoSansArabicUI-Regular.ttf", "NotoSansArabicUI-SemiBold.ttf", "NotoSansArabicUI-Bold.ttf", "OFL.txt", "YourPOS.CompositeFont" })
        {
            File.Exists(Path.Combine(fonts, file)).ShouldBeTrue($"Fonts/{file} is missing (DESIGN-SYSTEM §13.2).");
        }

        new FileInfo(Path.Combine(fonts, "NotoSansArabicUI-Regular.ttf")).Length.ShouldBeGreaterThan(50_000);
        var composite = File.ReadAllText(Path.Combine(fonts, "YourPOS.CompositeFont"));
        composite.ShouldContain("Segoe UI");
        composite.ShouldContain("Noto Sans Arabic UI");
        File.ReadAllText(Path.Combine(fonts, "OFL.txt")).ShouldContain("SIL OPEN FONT LICENSE", Case.Insensitive);

        var project = File.ReadAllText(RepositoryPaths.Combine("src", "YourPOS.Desktop", "YourPOS.Desktop.csproj"));
        foreach (var font in new[] { "YourPOS.CompositeFont", "NotoSansArabicUI-Regular.ttf", "NotoSansArabicUI-SemiBold.ttf", "NotoSansArabicUI-Bold.ttf" })
        {
            project.ShouldContain($"<Resource Include=\"Fonts\\{font}\"");
        }

        File.Exists(Path.Combine(ThemeDictionary.ThemesDirectory, "Tokens", "Icons.LICENSE.txt")).ShouldBeTrue();
    }

    [Theory]
    [InlineData("SystemColors.ControlTextBrushKey")]
    [InlineData("{x:Static SystemColors.WindowBrushKey}")]
    public void SystemKeys_AreNotFlaggedAsMissing(string key) => IsSystemKey(key).ShouldBeTrue();

    [Fact]
    public void ReferenceExtraction_FindsStaticAndDynamicKeys_AndSkipsNestedMarkup()
    {
        var document = XDocument.Parse(
            "<A xmlns=\"x\" B=\"{StaticResource Foo.Bar}\" C=\"{DynamicResource ResourceKey=Baz}\" D=\"{DynamicResource {x:Static SystemColors.WindowBrushKey}}\"/>",
            LoadOptions.SetLineInfo);

        ThemeDictionary.References(document).Select(r => (r.Kind, r.Key)).ShouldBe([("StaticResource", "Foo.Bar"), ("DynamicResource", "Baz")]);
    }

    private static bool IsSystemKey(string key) => key.StartsWith("System", StringComparison.Ordinal) || key.StartsWith('{');

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex Comments();

    [GeneratedRegex(@"\{loc:Tr\s+([A-Za-z0-9_.]+)\s*\}")]
    private static partial Regex TrKey();
}
