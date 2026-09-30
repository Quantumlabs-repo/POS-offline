using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using YourPOS.Application.Abstractions.Licensing;
using YourPOS.Infrastructure.Configuration;
using YourPOS.Infrastructure.Licensing;
using YourPOS.Infrastructure.Tests.Configuration;
using YourPOS.Infrastructure.Tests.TestSupport;

namespace YourPOS.Infrastructure.Tests.Licensing;

public sealed class LicenseRegistrationTests
{
    [Fact]
    public void Development_uses_the_always_full_stub()
    {
        using var provider = ServiceFactory.Build(ServiceFactory.Config(), TestHostEnvironment.Development);

        var state = provider.GetRequiredService<ILicenseState>();

        state.ShouldBeOfType<DevelopmentLicenseState>();
        state.Current.Mode.ShouldBe(LicenseMode.Full);
        state.Current.IsRestricted.ShouldBeFalse();
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void Outside_development_the_stub_is_never_registered(string environment)
    {
        var services = new ServiceCollection();
        services.AddInfrastructure(ServiceFactory.Config(), new TestHostEnvironment(environment));

        services.ShouldNotContain(d => d.ImplementationType == typeof(DevelopmentLicenseState));
        using var provider = services.AddLogging().BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        provider.GetRequiredService<ILicenseState>().ShouldBeOfType<MissingLicenseAdapterGuard>();
        Should.Throw<InvalidOperationException>(() => provider.GetRequiredService<ILicenseState>().Current);
    }

    [Fact]
    public async Task Production_host_refuses_to_start_without_the_license_adapter()
    {
        using var host = OptionsValidationTests.NewHostBuilder(Environments.Production, []).Build();

        var ex = await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));

        ex.OptionsType.ShouldBe(typeof(LicenseOptions));
        ex.Failures.Select(OptionsFailure.KeyOf).ShouldContain(LicenseOptions.SectionName);
    }
}
