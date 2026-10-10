using System.Xml.Linq;
using YourPOS.Application.Tests.TestSupport;

namespace YourPOS.Application.Tests.Architecture;

/// <summary>
/// csproj-level rules (ARCHITECTURE §2.2). These cover the net10.0-windows projects, which cannot be loaded on Linux,
/// and catch forbidden references even when no code uses them yet.
/// </summary>
public sealed class ProjectFileTests
{
    [Fact]
    public void Desktop_ProjectReferences_OnlyApplicationPresentationAndInfrastructure()
        => ProjectReferences("src/YourPOS.Desktop/YourPOS.Desktop.csproj")
            .ShouldBe(["YourPOS.Application", "YourPOS.Presentation", "YourPOS.Infrastructure"], ignoreOrder: true);

    [Fact]
    public void Presentation_ProjectReferences_OnlyApplication()
        => ProjectReferences("src/YourPOS.Presentation/YourPOS.Presentation.csproj")
            .ShouldBe(["YourPOS.Application"]);

    [Fact]
    public void Presentation_Project_ReferencesOnlyMvvmAndAbstractionPackages()
        => Items(Load("src/YourPOS.Presentation/YourPOS.Presentation.csproj"), "PackageReference").ShouldBe(
            [
                "CommunityToolkit.Mvvm",
                "Microsoft.Extensions.DependencyInjection.Abstractions",
                "Microsoft.Extensions.Logging.Abstractions",
            ],
            ignoreOrder: true,
            customMessage: "YourPOS.Presentation may use only CommunityToolkit.Mvvm and the DI/Logging abstractions (ARCHITECTURE §2.2).");

    [Fact]
    public void Presentation_Project_IsNotAWindowsProject()
    {
        var project = Load("src/YourPOS.Presentation/YourPOS.Presentation.csproj");

        Items(project, "FrameworkReference").ShouldBeEmpty("Presentation must not reference a framework such as WindowsDesktop.");
        project.Descendants().Where(e => e.Name.LocalName is "UseWPF" or "UseWindowsForms").ShouldBeEmpty();
        project.Descendants().Single(e => e.Name.LocalName == "TargetFramework").Value.ShouldBe("net10.0");
    }

    [Fact]
    public void LicenseManager_ProjectReferences_OnlyLicensing()
        => ProjectReferences("tools/YourPOS.LicenseManager/YourPOS.LicenseManager.csproj")
            .ShouldBe(["YourPOS.Licensing"]);

    [Fact]
    public void Domain_Project_HasNoPackageOrProjectReferences()
    {
        var project = Load("src/YourPOS.Domain/YourPOS.Domain.csproj");

        Items(project, "PackageReference").ShouldBeEmpty("YourPOS.Domain references the BCL only.");
        Items(project, "ProjectReference").ShouldBeEmpty("YourPOS.Domain references no other project.");
    }

    [Fact]
    public void Application_Project_ReferencesOnlyDomainAndAbstractionPackages()
    {
        var project = Load("src/YourPOS.Application/YourPOS.Application.csproj");

        ProjectReferences("src/YourPOS.Application/YourPOS.Application.csproj").ShouldBe(["YourPOS.Domain"]);
        Items(project, "PackageReference").ShouldBe(
            ["Microsoft.Extensions.DependencyInjection.Abstractions", "Microsoft.Extensions.Logging.Abstractions"],
            ignoreOrder: true);
    }

    [Fact]
    public void Licensing_Project_ReferencesNoOtherProject()
        => ProjectReferences("src/YourPOS.Licensing/YourPOS.Licensing.csproj").ShouldBeEmpty("D4");

    [Fact]
    public void Infrastructure_Project_DoesNotReferenceDesktopPresentationOrLicenseManager()
    {
        var references = ProjectReferences("src/YourPOS.Infrastructure/YourPOS.Infrastructure.csproj");

        references.ShouldNotContain("YourPOS.Desktop");
        references.ShouldNotContain("YourPOS.LicenseManager");
        references.ShouldNotContain("YourPOS.Presentation");
    }

    private static XDocument Load(string relativePath)
    {
        var path = RepositoryPaths.Combine(relativePath);
        File.Exists(path).ShouldBeTrue($"Project file '{relativePath}' is missing.");
        return XDocument.Load(path);
    }

    private static List<string> Items(XDocument project, string itemName)
        => project.Descendants()
            .Where(element => element.Name.LocalName == itemName)
            .Select(element => (string?)element.Attribute("Include"))
            .OfType<string>()
            .ToList();

    private static List<string> ProjectReferences(string relativePath)
        => Items(Load(relativePath), "ProjectReference")
            .Select(include => Path.GetFileNameWithoutExtension(include.Replace('\\', '/')))
            .ToList();
}
