using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace YourPOS.Infrastructure.Tests.TestSupport;

internal sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
{
    public static TestHostEnvironment Development => new(Environments.Development);

    public static TestHostEnvironment Production => new(Environments.Production);

    public string EnvironmentName { get; set; } = environmentName;

    public string ApplicationName { get; set; } = "YourPOS.Tests";

    public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}
