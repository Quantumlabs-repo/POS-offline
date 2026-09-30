using System.Reflection;
using System.Runtime.InteropServices;
using YourPOS.Application.Tests.TestSupport;

namespace YourPOS.Application.Tests.Architecture;

/// <summary>Layer rules from ARCHITECTURE §2.2, checked on the compiled assembly references.</summary>
public sealed class AssemblyDependencyTests
{
    [Fact]
    public void Domain_References_OnlyBaseClassLibrary()
    {
        var violations = References(SourceAssemblies.Domain)
            .Where(name => !IsBaseClassLibrary(name) || IsWindowsOnlyBcl(name))
            .ToList();

        violations.ShouldBeEmpty("YourPOS.Domain may reference only the BCL (no Microsoft.Extensions.*, EF, Npgsql, WPF, Serilog, Windows APIs or YourPOS assemblies).");
    }

    [Fact]
    public void Application_References_OnlyDomainAndAllowedAbstractions()
    {
        string[] allowed =
        [
            "YourPOS.Domain",
            "Microsoft.Extensions.DependencyInjection.Abstractions",
            "Microsoft.Extensions.Logging.Abstractions",
        ];

        var violations = References(SourceAssemblies.Application)
            .Where(name => !allowed.Contains(name, StringComparer.Ordinal) && !IsBaseClassLibrary(name))
            .ToList();

        violations.ShouldBeEmpty("YourPOS.Application may reference only Domain, DI/Logging abstractions and the BCL (never Infrastructure, Licensing, EF Core, Npgsql, Serilog or WPF).");
    }

    [Fact]
    public void Licensing_References_NoYourPosAssembly()
    {
        var violations = References(SourceAssemblies.Licensing).Where(IsYourPosAssembly).ToList();

        violations.ShouldBeEmpty("YourPOS.Licensing must not reference any other YourPOS assembly (D4).");
    }

    [Fact]
    public void Licensing_References_OnlyBclProtectedDataAndBouncyCastle()
    {
        string[] allowed = ["System.Security.Cryptography.ProtectedData", "BouncyCastle.Cryptography"];

        var violations = References(SourceAssemblies.Licensing)
            .Where(name => !allowed.Contains(name, StringComparer.Ordinal) && !IsBaseClassLibrary(name))
            .ToList();

        violations.ShouldBeEmpty("YourPOS.Licensing may reference only the BCL, ProtectedData and BouncyCastle.Cryptography (ARCHITECTURE §2.2).");
    }

    [Fact]
    public void Infrastructure_DoesNotReference_DesktopOrLicenseManager()
    {
        // The Desktop assembly is named "YourPOS" (AssemblyName in YourPOS.Desktop.csproj).
        string[] forbidden = ["YourPOS", "YourPOS.Desktop", "YourPOS.LicenseManager", "PresentationFramework", "PresentationCore", "WindowsBase"];

        var violations = References(SourceAssemblies.Infrastructure)
            .Where(name => forbidden.Contains(name, StringComparer.Ordinal))
            .ToList();

        violations.ShouldBeEmpty("YourPOS.Infrastructure must not reference Desktop, LicenseManager or WPF.");
    }

    [Fact]
    public void BaseClassLibraryDetection_RecognisesFrameworkAndRejectsPackages()
    {
        IsBaseClassLibrary("System.Runtime").ShouldBeTrue();
        IsBaseClassLibrary("System.Collections").ShouldBeTrue();
        IsBaseClassLibrary("Microsoft.Extensions.Logging.Abstractions").ShouldBeFalse();
        IsBaseClassLibrary("Npgsql").ShouldBeFalse();
        IsBaseClassLibrary("YourPOS.Domain").ShouldBeFalse();
    }

    private static List<string> References(Assembly assembly)
        => assembly.GetReferencedAssemblies().Select(name => name.Name!).Order(StringComparer.Ordinal).ToList();

    private static bool IsYourPosAssembly(string name)
        => name == "YourPOS" || name.StartsWith("YourPOS.", StringComparison.Ordinal);

    /// <summary>A BCL assembly ships in the Microsoft.NETCore.App shared framework the tests run on.</summary>
    private static bool IsBaseClassLibrary(string name)
        => name is "mscorlib" or "netstandard"
           || File.Exists(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), name + ".dll"));

    /// <summary>BCL assemblies that expose Windows-only APIs; Domain must not use them (CLAUDE.md §5).</summary>
    private static bool IsWindowsOnlyBcl(string name)
        => name.StartsWith("Microsoft.Win32.", StringComparison.Ordinal)
           || name.StartsWith("System.Windows", StringComparison.Ordinal)
           || name is "System.Security.Cryptography.ProtectedData" or "System.Drawing.Common" or "System.Printing";
}
