using System.Diagnostics;
using System.Text.RegularExpressions;
using YourPOS.Application.Abstractions.Identity;
using YourPOS.Infrastructure.Security;

namespace YourPOS.Infrastructure.Tests.Security;

public sealed partial class Pbkdf2PasswordHasherTests
{
    // Fast hasher for behavioural tests; the 600k cost is exercised only where it is the point of the test.
    private const int FastIterations = 1_000;

    // Independent vectors computed with Python hashlib.pbkdf2_hmac('sha256', utf8(NFC(pw)), bytes(range(n)), 1000, len).
    private const string CorrectHorseVector =
        "$pbkdf2-sha256$v=1$i=1000$AAECAwQFBgcICQoLDA0ODw$AhaeZ02AwPxykuhhDI8XvhQN8GKvmqM+qF6qvs/98I0";
    private const string CafeCremeVector =
        "$pbkdf2-sha256$v=1$i=1000$AAECAwQFBgcICQoLDA0ODw$YTBoA59WhKvSbwHJm9789iXPLPTFFRCSXp4WtToaseE";
    private const string ShortSaltAndHashVector =
        "$pbkdf2-sha256$v=1$i=1000$AAECAwQFBgc$grF+Fmxp5+tZR7OxR+GoZkhj35Y";

    private const string ValidSalt = "AAECAwQFBgcICQoLDA0ODw";
    private const string ValidHash = "AhaeZ02AwPxykuhhDI8XvhQN8GKvmqM+qF6qvs/98I0";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly Pbkdf2PasswordHasher _fast = new(FastIterations);

    [GeneratedRegex(@"^\$pbkdf2-sha256\$v=1\$i=(?<i>[1-9][0-9]*)\$(?<salt>[A-Za-z0-9+/]{22})\$(?<hash>[A-Za-z0-9+/]{43})$")]
    private static partial Regex FormatPattern();

    [Fact]
    public async Task Hash_has_the_documented_format_and_verifies()
    {
        var encoded = await _fast.HashAsync("correct horse battery", Ct);

        var match = FormatPattern().Match(encoded);
        match.Success.ShouldBeTrue(encoded);
        match.Groups["i"].Value.ShouldBe("1000");
        Convert.FromBase64String(match.Groups["salt"].Value + "==").Length.ShouldBe(Pbkdf2PasswordHasher.SaltSize);
        Convert.FromBase64String(match.Groups["hash"].Value + "=").Length.ShouldBe(Pbkdf2PasswordHasher.HashSize);
        encoded.Split('$')[^2..].ShouldAllBe(part => !part.Contains('='));

        (await _fast.VerifyAsync("correct horse battery", encoded, Ct)).ShouldBe(PasswordVerificationResult.Succeeded);
    }

    [Fact]
    public async Task Wrong_password_fails()
    {
        var encoded = await _fast.HashAsync("correct horse battery", Ct);

        (await _fast.VerifyAsync("correct horse batterY", encoded, Ct)).ShouldBe(PasswordVerificationResult.Failed);
        (await _fast.VerifyAsync(string.Empty, encoded, Ct)).ShouldBe(PasswordVerificationResult.Failed);
    }

    [Fact]
    public async Task Verifies_hashes_produced_by_an_independent_pbkdf2_implementation()
    {
        (await _fast.VerifyAsync("correct horse battery", CorrectHorseVector, Ct)).ShouldBe(PasswordVerificationResult.Succeeded);
        (await _fast.VerifyAsync("correct horse battery!", CorrectHorseVector, Ct)).ShouldBe(PasswordVerificationResult.Failed);
    }

    [Fact]
    public async Task Composed_and_decomposed_input_are_equivalent()
    {
        const string composed = "Café crème";
        const string decomposed = "Café crème";
        composed.ShouldNotBe(decomposed);

        (await _fast.VerifyAsync(composed, CafeCremeVector, Ct)).ShouldBe(PasswordVerificationResult.Succeeded);
        (await _fast.VerifyAsync(decomposed, CafeCremeVector, Ct)).ShouldBe(PasswordVerificationResult.Succeeded);

        var fromDecomposed = await _fast.HashAsync(decomposed, Ct);
        (await _fast.VerifyAsync(composed, fromDecomposed, Ct)).ShouldBe(PasswordVerificationResult.Succeeded);
    }

    [Fact]
    public async Task Every_hash_gets_a_fresh_salt()
    {
        var hashes = new List<string>();
        for (var i = 0; i < 5; i++)
        {
            hashes.Add(await _fast.HashAsync("same password", Ct));
        }

        hashes.Select(h => h.Split('$')[4]).Distinct().Count().ShouldBe(5);
        hashes.Distinct().Count().ShouldBe(5);
    }

    [Fact]
    public async Task Fewer_iterations_than_the_target_need_a_rehash()
    {
        var older = await new Pbkdf2PasswordHasher(500).HashAsync("correct horse battery", Ct);

        (await _fast.VerifyAsync("correct horse battery", older, Ct)).ShouldBe(PasswordVerificationResult.SucceededRehashNeeded);
        (await _fast.VerifyAsync("wrong horse battery", older, Ct)).ShouldBe(PasswordVerificationResult.Failed);
    }

    [Fact]
    public async Task More_iterations_than_the_target_do_not_need_a_rehash()
    {
        var stronger = await new Pbkdf2PasswordHasher(2_000).HashAsync("correct horse battery", Ct);

        (await _fast.VerifyAsync("correct horse battery", stronger, Ct)).ShouldBe(PasswordVerificationResult.Succeeded);
    }

    [Fact]
    public async Task Different_salt_or_hash_length_needs_a_rehash()
    {
        (await _fast.VerifyAsync("correct horse battery", ShortSaltAndHashVector, Ct))
            .ShouldBe(PasswordVerificationResult.SucceededRehashNeeded);
        (await _fast.VerifyAsync("correct horse battery!", ShortSaltAndHashVector, Ct))
            .ShouldBe(PasswordVerificationResult.Failed);
    }

    public static TheoryData<string?> UnsupportedHashes => new()
    {
        null!,
        string.Empty,
        "garbage",
        "correct horse battery",
        "$argon2id$v=19$m=65536,t=3,p=4$c2FsdHNhbHQ$aGFzaGhhc2g",
        $"$pbkdf2-sha512$v=1$i=1000${ValidSalt}${ValidHash}",
        $"$PBKDF2-SHA256$v=1$i=1000${ValidSalt}${ValidHash}",
        $"$pbkdf2-sha256$v=2$i=1000${ValidSalt}${ValidHash}",
        $"$pbkdf2-sha256$v=0$i=1000${ValidSalt}${ValidHash}",
        $"$pbkdf2-sha256$i=1000${ValidSalt}${ValidHash}",
        $"$pbkdf2-sha256$v=1$i=0${ValidSalt}${ValidHash}",
        $"$pbkdf2-sha256$v=1$i=-1000${ValidSalt}${ValidHash}",
        $"$pbkdf2-sha256$v=1$i=+1000${ValidSalt}${ValidHash}",
        $"$pbkdf2-sha256$v=1$i=01000${ValidSalt}${ValidHash}",
        $"$pbkdf2-sha256$v=1$i=10000001${ValidSalt}${ValidHash}",
        $"$pbkdf2-sha256$v=1$i=2147483648${ValidSalt}${ValidHash}",
        $"$pbkdf2-sha256$v=1$i=abc${ValidSalt}${ValidHash}",
        $"$pbkdf2-sha256$v=1$i=${ValidSalt}${ValidHash}",
        $"$pbkdf2-sha256$v=1$i=1000${ValidSalt}",
        $"$pbkdf2-sha256$v=1$i=1000${ValidSalt}${ValidHash}$",
        $"$pbkdf2-sha256$v=1$i=1000${ValidSalt}${ValidHash}$extra",
        $"$pbkdf2-sha256$v=1$i=1000$${ValidHash}",
        $"$pbkdf2-sha256$v=1$i=1000${ValidSalt}$",
        $"$pbkdf2-sha256$v=1$i=1000${ValidSalt}==${ValidHash}",
        $"$pbkdf2-sha256$v=1$i=1000${ValidSalt}${ValidHash}=",
        $"$pbkdf2-sha256$v=1$i=1000$AAEC-wQFBgcICQoLDA0ODw${ValidHash}",
        $"$pbkdf2-sha256$v=1$i=1000$AAECAwQFBgcICQoLDA0OD_${ValidHash}",
        $"$pbkdf2-sha256$v=1$i=1000$AAECAwQFBgcICQoLDA0ODx${ValidHash}", // non-canonical trailing bits
        $"$pbkdf2-sha256$v=1$i=1000$AAECA${ValidHash}", // impossible Base64 length
        $"$pbkdf2-sha256$v=1$i=1000$AAAAAA${ValidHash}", // 4-byte salt: too short
        $"$pbkdf2-sha256$v=1$i=1000${ValidSalt}$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", // 65-byte hash
        $"$pbkdf2-sha256$v=1$i=1000${ValidSalt}$AAAAAAAAAAAAAAAAAAAA", // 15-byte hash: too short
        $" $pbkdf2-sha256$v=1$i=1000${ValidSalt}${ValidHash}",
        $"$pbkdf2-sha256$v=1$i=1000${ValidSalt}${ValidHash} ",
        $"$pbkdf2-sha256$v=1$i=1000${ValidSalt}${ValidHash}\n",
        $"$pbkdf2-sha256$v=1$i=1000${ValidSalt}$AhaeZ02AwPxykuhhDI8XvhQN8GKvmqM+qF6qvs/98I٠",
    };

    [Theory]
    [MemberData(nameof(UnsupportedHashes))]
    public async Task Malformed_or_unknown_stored_hashes_are_unsupported_and_never_throw(string? stored)
        => (await _fast.VerifyAsync("correct horse battery", stored!, Ct)).ShouldBe(PasswordVerificationResult.UnsupportedFormat);

    [Fact]
    public async Task Null_secret_is_a_programming_error()
    {
        await Should.ThrowAsync<ArgumentNullException>(() => _fast.HashAsync(null!, Ct));
        await Should.ThrowAsync<ArgumentNullException>(() => _fast.VerifyAsync(null!, CorrectHorseVector, Ct));
        await Should.ThrowAsync<ArgumentNullException>(() => _fast.PerformDummyVerificationAsync(null!, Ct));
    }

    [Fact]
    public async Task A_cancelled_token_cancels_before_the_work_starts()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => _fast.HashAsync("correct horse battery", cts.Token));
        await Should.ThrowAsync<OperationCanceledException>(() => _fast.VerifyAsync("correct horse battery", CorrectHorseVector, cts.Token));
        await Should.ThrowAsync<OperationCanceledException>(() => _fast.PerformDummyVerificationAsync("x", cts.Token));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(10_000_001)]
    public void Internal_constructor_rejects_absurd_iteration_targets(int iterations)
        => Should.Throw<ArgumentOutOfRangeException>(() => new Pbkdf2PasswordHasher(iterations));

    [Fact]
    public async Task Public_constructor_uses_600000_iterations()
    {
        var hasher = new Pbkdf2PasswordHasher();
        hasher.Iterations.ShouldBe(600_000);

        var encoded = await hasher.HashAsync("correct horse battery", Ct);

        var match = FormatPattern().Match(encoded);
        match.Success.ShouldBeTrue(encoded);
        match.Groups["i"].Value.ShouldBe("600000");
        Pbkdf2PasswordHasher.TryParse(encoded, out var iterations, out _, out _).ShouldBeTrue();
        iterations.ShouldBe(Pbkdf2PasswordHasher.DefaultIterations);
    }

    [Fact]
    public void Precomputed_dummy_hash_is_well_formed_at_the_current_cost()
    {
        Pbkdf2PasswordHasher.TryParse(Pbkdf2PasswordHasher.PrecomputedDummyHash, out var iterations, out var salt, out var hash).ShouldBeTrue();
        iterations.ShouldBe(Pbkdf2PasswordHasher.DefaultIterations);
        salt.Length.ShouldBe(Pbkdf2PasswordHasher.SaltSize);
        hash.Length.ShouldBe(Pbkdf2PasswordHasher.HashSize);
    }

    [Fact]
    public async Task Dummy_verification_costs_about_as_much_as_a_real_one()
    {
        var hasher = new Pbkdf2PasswordHasher();
        var encoded = await hasher.HashAsync("correct horse battery", Ct);

        // Warm up JIT and the thread pool, then take the fastest of a few runs to reduce scheduler noise.
        await hasher.VerifyAsync("warm up", encoded, Ct);
        await hasher.PerformDummyVerificationAsync("warm up", Ct);

        var real = TimeSpan.MaxValue;
        var dummy = TimeSpan.MaxValue;
        for (var run = 0; run < 3; run++)
        {
            var stopwatch = Stopwatch.StartNew();
            (await hasher.VerifyAsync("wrong password", encoded, Ct)).ShouldBe(PasswordVerificationResult.Failed);
            real = Min(real, stopwatch.Elapsed);

            stopwatch.Restart();
            await hasher.PerformDummyVerificationAsync("wrong password", Ct);
            dummy = Min(dummy, stopwatch.Elapsed);
        }

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"600k PBKDF2-SHA256 verification: real {real.TotalMilliseconds:F0} ms, dummy {dummy.TotalMilliseconds:F0} ms");
        var ratio = dummy.TotalMilliseconds / real.TotalMilliseconds;
        ratio.ShouldBeInRange(0.5, 2.0);
    }

    [Fact]
    public async Task Dummy_verification_uses_the_configured_cost_for_other_iteration_targets()
    {
        // A non-default hasher builds its own dummy hash lazily at its own cost; it must simply complete.
        await _fast.PerformDummyVerificationAsync("anything", Ct);
        await _fast.PerformDummyVerificationAsync("anything else", Ct);
    }

    [Fact]
    public void Source_uses_constant_time_comparison_and_the_platform_pbkdf2()
    {
        var source = File.ReadAllText(SourcePath("src", "YourPOS.Infrastructure", "Security", "Pbkdf2PasswordHasher.cs"));

        source.ShouldContain("CryptographicOperations.FixedTimeEquals(");
        source.ShouldContain("Rfc2898DeriveBytes.Pbkdf2(");
        source.ShouldContain("HashAlgorithmName.SHA256");
        source.ShouldContain("RandomNumberGenerator.Fill(");
        source.ShouldContain("CryptographicOperations.ZeroMemory(");
        source.ShouldNotContain("SequenceEqual");
        source.ShouldNotContain("new Random(");
    }

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;

    private static string SourcePath(params string[] segments)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "YourPOS.sln")))
            {
                return Path.Combine([directory.FullName, .. segments]);
            }
        }

        throw new InvalidOperationException("Could not find YourPOS.sln above the test output directory.");
    }
}
