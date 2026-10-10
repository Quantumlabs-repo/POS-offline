using System.Text.RegularExpressions;
using YourPOS.Application.Identity.Policies;

namespace YourPOS.Application.Tests.Identity.Policies;

public sealed partial class OwnerRecoveryCodeTests
{
    [GeneratedRegex("^[0-9A-HJKMNP-TV-Z]{5}(-[0-9A-HJKMNP-TV-Z]{5}){3}$")]
    private static partial Regex DisplayFormat();

    [Fact]
    public void Alphabet_is_crockford_base32()
    {
        OwnerRecoveryCode.Alphabet.Length.ShouldBe(32);
        OwnerRecoveryCode.Alphabet.Distinct().Count().ShouldBe(32);
        OwnerRecoveryCode.Alphabet.ShouldNotContain('I');
        OwnerRecoveryCode.Alphabet.ShouldNotContain('L');
        OwnerRecoveryCode.Alphabet.ShouldNotContain('O');
        OwnerRecoveryCode.Alphabet.ShouldNotContain('U');
    }

    [Fact]
    public void Generated_codes_have_the_grouped_display_format()
    {
        for (var i = 0; i < 200; i++)
        {
            var code = OwnerRecoveryCode.Generate();
            code.Length.ShouldBe(23);
            DisplayFormat().IsMatch(code).ShouldBeTrue(code);
        }
    }

    [Fact]
    public void Generated_codes_are_unique_and_use_the_whole_alphabet()
    {
        var codes = Enumerable.Range(0, 2_000).Select(_ => OwnerRecoveryCode.Generate()).ToList();

        codes.Distinct(StringComparer.Ordinal).Count().ShouldBe(codes.Count);
        var used = codes.SelectMany(code => code.Replace("-", string.Empty, StringComparison.Ordinal)).ToHashSet();
        used.Count.ShouldBe(32);
    }

    [Fact]
    public void Generated_code_normalizes_to_its_canonical_form_and_formats_back()
    {
        var code = OwnerRecoveryCode.Generate();

        var canonical = OwnerRecoveryCode.Normalize(code);

        canonical.ShouldBe(code.Replace("-", string.Empty, StringComparison.Ordinal));
        OwnerRecoveryCode.Format(canonical!).ShouldBe(code);
    }

    [Theory]
    [InlineData("ABCDE-FGHJK-MNPQR-STVWX")]
    [InlineData("abcde-fghjk-mnpqr-stvwx")]
    [InlineData("ABCDEFGHJKMNPQRSTVWX")]
    [InlineData("abcde fghjk mnpqr stvwx")]
    [InlineData("  ABCDE\tFGHJK\nMNPQR - STVWX  ")]
    [InlineData("A-B-C-D-E-F-G-H-J-K-M-N-P-Q-R-S-T-V-W-X")]
    [InlineData("aBcDe-FgHjK-mNpQr-StVwX")]
    public void Normalize_ignores_case_hyphens_and_whitespace(string input)
        => OwnerRecoveryCode.Normalize(input).ShouldBe("ABCDEFGHJKMNPQRSTVWX");

    [Theory]
    [InlineData("IIIII-LLLLL-OOOOO-00000", "11111111110000000000")]
    [InlineData("iiiii-lllll-ooooo-11111", "11111111110000011111")]
    [InlineData("0O0O0-1I1L1-iLoOl-ABCDE", "000001111111001ABCDE")]
    public void Normalize_maps_crockford_aliases(string input, string expected)
        => OwnerRecoveryCode.Normalize(input).ShouldBe(expected);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("-----")]
    [InlineData("ABCDE-FGHJK-MNPQR-STVW")] // 19
    [InlineData("ABCDE-FGHJK-MNPQR-STVWXY")] // 21
    [InlineData("ABCDE-FGHJK-MNPQR-STVWXYZABCDEF")]
    [InlineData("ABCDE-FGHJK-MNPQR-STVWU")] // U is not Crockford
    [InlineData("ABCDE-FGHJK-MNPQR-STVW*")]
    [InlineData("ABCDE_FGHJK_MNPQR_STVWX")]
    [InlineData("ABCDE.FGHJK.MNPQR.STVWX")]
    [InlineData("ABCDE-FGHJK-MNPQR-STVWÉ")]
    [InlineData("ABCDE-FGHJK-MNPQR-STVWＡ")] // full-width A
    [InlineData("ABCDE-FGHJK-MNPQR-STVW١")] // Arabic-Indic digit one
    public void Normalize_rejects_malformed_codes(string? input)
        => OwnerRecoveryCode.Normalize(input).ShouldBeNull();

    [Fact]
    public void Format_groups_twenty_characters()
        => OwnerRecoveryCode.Format("0123456789ABCDEFGHJK").ShouldBe("01234-56789-ABCDE-FGHJK");

    [Theory]
    [InlineData("")]
    [InlineData("0123456789ABCDEFGHJ")]
    [InlineData("0123456789ABCDEFGHJKM")]
    public void Format_rejects_wrong_lengths(string canonical)
        => Should.Throw<ArgumentException>(() => OwnerRecoveryCode.Format(canonical));

    [Fact]
    public void Format_rejects_null()
        => Should.Throw<ArgumentNullException>(() => OwnerRecoveryCode.Format(null!));
}
