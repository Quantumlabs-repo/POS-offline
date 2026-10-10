using System.Reflection;

namespace YourPOS.Application.Tests.TestSupport;

/// <summary>The production (src/) assemblies that the test project can load. Desktop and LicenseManager are
/// net10.0-windows and are checked by file scanning instead.</summary>
internal static class SourceAssemblies
{
    public static Assembly Domain => typeof(YourPOS.Domain.AssemblyMarker).Assembly;

    public static Assembly Application => typeof(YourPOS.Application.AssemblyMarker).Assembly;

    public static Assembly Infrastructure => typeof(YourPOS.Infrastructure.AssemblyMarker).Assembly;

    public static Assembly Licensing => typeof(YourPOS.Licensing.AssemblyMarker).Assembly;

    /// <summary>net10.0 and WPF-free (ARCHITECTURE §2.2), so it is loaded like the inner layers.</summary>
    public static Assembly Presentation => typeof(YourPOS.Presentation.AssemblyMarker).Assembly;

    /// <summary>Assemblies that may declare commands, queries and handlers.</summary>
    public static IReadOnlyList<Assembly> UseCaseAssemblies => [Domain, Application, Infrastructure];

    public static IReadOnlyList<Type> LoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.Where(type => type is not null).Cast<Type>().ToList();
        }
    }
}
