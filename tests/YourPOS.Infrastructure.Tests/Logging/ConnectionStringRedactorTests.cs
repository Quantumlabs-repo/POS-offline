using YourPOS.Infrastructure.Logging;

namespace YourPOS.Infrastructure.Tests.Logging;

public sealed class ConnectionStringRedactorTests
{
    [Fact]
    public void Removes_the_password_and_keeps_the_target()
    {
        var redacted = ConnectionStringRedactor.Redact("Host=localhost;Port=5433;Database=yourpos;Username=yourpos_app;Password=s3cr3t!");

        redacted.ShouldNotContain("s3cr3t!");
        redacted.ShouldNotContain("Password", Case.Insensitive);
        redacted.ShouldContain("Port=5433");
        redacted.ShouldContain("Username=yourpos_app");
    }

    [Fact]
    public void Removes_the_client_certificate_password_too()
    {
        var redacted = ConnectionStringRedactor.Redact("Host=localhost;Username=yourpos_app;SSL Password=cert-s3cr3t;Password=s3cr3t!");

        redacted.ShouldNotContain("s3cr3t");
        redacted.ShouldContain("Host=localhost");
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("this is not;=a connection string=x=y;Password", "***")]
    public void Handles_empty_and_invalid_input(string? input, string expected)
        => ConnectionStringRedactor.Redact(input).ShouldBe(expected);
}
