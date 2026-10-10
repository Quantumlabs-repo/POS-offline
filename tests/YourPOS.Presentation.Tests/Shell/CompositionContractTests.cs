using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using YourPOS.Application.Abstractions;
using YourPOS.Application.Abstractions.Hardware;
using YourPOS.Application.Abstractions.Licensing;
using YourPOS.Application.Messaging;
using YourPOS.Application.Security;
using YourPOS.Presentation.Gallery;
using YourPOS.Presentation.Localization;
using YourPOS.Presentation.Navigation;
using YourPOS.Presentation.Shell;
using YourPOS.Presentation.Threading;

namespace YourPOS.Presentation.Tests.Shell;

/// <summary>
/// The composition contract between Presentation and Desktop (p3-contracts-shell.md): <c>AddPresentation()</c> plus the
/// services only the desktop can supply must be enough to construct every shell ViewModel. Catches a missing registration
/// on Linux, where the WPF composition root cannot run.
/// </summary>
public sealed class CompositionContractTests
{
    /// <summary>What the Desktop composition root (and Application/Infrastructure) must register for Presentation.</summary>
    private static readonly Type[] SuppliedByTheHost =
    [
        typeof(IUiThread),
        typeof(IAppLifetime),
        typeof(ILocalizationService),
        typeof(IDispatcher),
        typeof(ILicenseState),
        typeof(IHardwareProfile),
        typeof(UserSessionContext),
        typeof(ICurrentUser),
        typeof(IServiceProvider),
    ];

    /// <summary>Hooks a later phase or Desktop may add; absent is fine.</summary>
    private static readonly Type[] Optional = [typeof(IMaintenanceLauncher)];

    [Fact]
    public void AddPresentation_RegistersEverythingTheShellNeeds()
    {
        var services = new ServiceCollection().AddPresentation();
        var registered = services.Select(d => d.ServiceType).ToHashSet();

        var missing = new List<string>();
        foreach (var descriptor in services)
        {
            var type = descriptor.ImplementationType ?? (descriptor.ImplementationInstance is null && descriptor.ImplementationFactory is null ? descriptor.ServiceType : null);
            if (type is null || type.IsAbstract)
            {
                continue;
            }

            Check(type, registered, missing);
        }

        Check(typeof(ComponentGalleryViewModel), registered, missing);

        missing.ShouldBeEmpty();
    }

    [Fact]
    public void AddPresentation_RegistersTheHookDefaults_SoLaterPhasesReplaceThem()
    {
        var registered = new ServiceCollection().AddPresentation().Select(d => d.ServiceType).ToHashSet();

        registered.ShouldContain(typeof(IShiftStatusProvider));
        registered.ShouldContain(typeof(IBackupStatusProvider));
        registered.ShouldContain(typeof(ILanguagePreferenceStore));
        registered.ShouldContain(typeof(IInputLanguageMonitor));
        registered.ShouldNotContain(typeof(IMaintenanceLauncher));
        registered.ShouldNotContain(typeof(IAppLifetime));
    }

    [Fact]
    public void AddNavigationDestination_RegistersTheViewModelAndItsDestination()
    {
        var services = new ServiceCollection()
            .AddNavigationDestination<CounterPageForRegistration>("products", "Nav.Products", "Box", "products.view", NavigationGroup.Operations, 10);

        services.ShouldContain(d => d.ServiceType == typeof(CounterPageForRegistration) && d.Lifetime == ServiceLifetime.Transient);
        var destination = (NavigationDestination)services.Single(d => d.ServiceType == typeof(NavigationDestination)).ImplementationInstance!;
        destination.Id.ShouldBe("products");
        destination.ViewModelType.ShouldBe(typeof(CounterPageForRegistration));
        destination.Mode.ShouldBe(ShellMode.BackOffice);
    }

    private static void Check(Type type, HashSet<Type> registered, List<string> missing)
    {
        var constructor = type.GetConstructors().OrderByDescending(c => c.GetParameters().Length).FirstOrDefault();
        if (constructor is null)
        {
            return;
        }

        foreach (var parameter in constructor.GetParameters())
        {
            var dependency = parameter.ParameterType;
            var known = registered.Contains(dependency)
                || SuppliedByTheHost.Contains(dependency)
                || Optional.Contains(dependency)
                || dependency == typeof(TimeProvider)
                || (dependency.IsGenericType && dependency.GetGenericTypeDefinition() == typeof(ILogger<>))
                || (dependency.IsGenericType && dependency.GetGenericTypeDefinition() == typeof(IEnumerable<>))
                || parameter.HasDefaultValue;
            if (!known)
            {
                missing.Add($"{type.Name} needs {dependency.Name}");
            }
        }
    }

    private sealed class CounterPageForRegistration;
}
