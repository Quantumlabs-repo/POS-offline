using YourPOS.Application.Identity;
using YourPOS.Application.Identity.Policies;

namespace YourPOS.Application.Tests.Identity.Policies;

public sealed class PasswordPolicyTests
{
    private const string Emoji = "\U0001F600"; // one rune, two UTF-16 code units

    [Fact]
    public void Limits_match_the_documented_policy()
    {
        PasswordPolicy.MinimumLength.ShouldBe(8);
        PasswordPolicy.MaximumLength.ShouldBe(128);
        PasswordPolicy.ProductName.ShouldBe("yourpos");
    }

    [Theory]
    [InlineData("Zq7#Lm2", 7)]
    [InlineData("Zq7#Lm2!", 8)]
    public void Ascii_length_boundaries(string password, int length)
    {
        password.Length.ShouldBe(length);
        var violations = PasswordPolicy.Check(password, null, null);

        if (length < PasswordPolicy.MinimumLength)
        {
            violations.ShouldBe([IdentityErrorCodes.PasswordTooShort]);
        }
        else
        {
            violations.ShouldBeEmpty();
        }
    }

    [Fact]
    public void Length_128_is_accepted_and_129_rejected()
    {
        var max = RandomLike(128);
        PasswordPolicy.Check(max, null, null).ShouldBeEmpty();
        PasswordPolicy.Check(max + "x", null, null).ShouldBe([IdentityErrorCodes.PasswordTooLong]);
    }

    [Fact]
    public void Length_is_counted_in_runes_not_utf16_code_units()
    {
        var seven = string.Concat(Enumerable.Repeat(Emoji, 7));
        seven.Length.ShouldBe(14);
        PasswordPolicy.Check(seven, null, null).ShouldBe([IdentityErrorCodes.PasswordTooShort]);

        PasswordPolicy.Check(string.Concat(Enumerable.Repeat(Emoji, 8)), null, null).ShouldBeEmpty();

        var max = string.Concat(Enumerable.Repeat(Emoji, 128));
        max.Length.ShouldBe(256);
        PasswordPolicy.Check(max, null, null).ShouldBeEmpty();
        PasswordPolicy.Check(max + Emoji, null, null).ShouldBe([IdentityErrorCodes.PasswordTooLong]);
    }

    [Fact]
    public void Length_is_counted_after_nfc_normalization()
    {
        // 8 code points decomposed ("e" + combining acute), 7 after NFC.
        const string decomposed = "Blé-Rt5x";
        decomposed.EnumerateRunes().Count().ShouldBe(9);
        const string decomposedSeven = "Blé-Rt5";
        decomposedSeven.EnumerateRunes().Count().ShouldBe(8);

        PasswordPolicy.Check(decomposedSeven, null, null).ShouldBe([IdentityErrorCodes.PasswordTooShort]);
        PasswordPolicy.Check(decomposed, null, null).ShouldBeEmpty();
    }

    [Fact]
    public void Normalize_returns_nfc()
    {
        PasswordPolicy.Normalize("Café").ShouldBe("Café");
        Should.Throw<ArgumentNullException>(() => PasswordPolicy.Normalize(null!));
        Should.Throw<ArgumentNullException>(() => PasswordPolicy.Check(null!, null, null));
    }

    [Theory]
    [InlineData("password1")]
    [InlineData("PASSWORD1")]
    [InlineData("Password1")]
    [InlineData("iloveyou")]
    [InlineData("ILoveYou")]
    [InlineData("qwertyuiop")]
    [InlineData("12345678")]
    public void Common_passwords_are_rejected_case_insensitively(string password)
    {
        PasswordPolicy.IsBlocklisted(password).ShouldBeTrue();
        PasswordPolicy.Check(password, null, null).ShouldBe([IdentityErrorCodes.PasswordTooCommon]);
    }

    [Fact]
    public void Uncommon_passwords_are_not_blocklisted()
    {
        PasswordPolicy.IsBlocklisted("Zq7#Lm2!").ShouldBeFalse();
        PasswordPolicy.IsBlocklisted("correct horse battery staple 42").ShouldBeFalse();
    }

    [Fact]
    public void Blocklist_holds_about_ten_thousand_entries()
        => PasswordPolicy.BlocklistCount.ShouldBeGreaterThanOrEqualTo(9_000);

    [Theory]
    [InlineData("maria", "Maria-Secret-9")]
    [InlineData("Maria", "xxMARIAxx77")]
    [InlineData("  maria ", "secret-maria-77")]
    public void Password_containing_the_username_is_rejected(string username, string password)
        => PasswordPolicy.Check(password, username, null).ShouldBe([IdentityErrorCodes.PasswordContainsUsername]);

    [Fact]
    public void Username_containment_compares_nfc_forms()
        => PasswordPolicy.Check("my-josé-secret", "José", null)
            .ShouldBe([IdentityErrorCodes.PasswordContainsUsername]);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Missing_username_is_ignored(string? username)
        => PasswordPolicy.Check("Zq7#Lm2!", username, null).ShouldBeEmpty();

    [Theory]
    [InlineData("Bakery", "MyBakery2024!")]
    [InlineData("Corner Shop", "the corner shop 77")]
    [InlineData("Café Rio", "CAFÉ RIO best")]
    public void Password_containing_the_store_name_is_rejected(string storeName, string password)
        => PasswordPolicy.Check(password, null, storeName).ShouldBe([IdentityErrorCodes.PasswordContainsStoreName]);

    [Theory]
    [InlineData("Abc", "abcdefgh12x")]
    [InlineData("Q7", "Q7Q7-Zm4!xx")]
    [InlineData(" Abc ", "zzabcz-Lm2!")]
    public void Store_names_shorter_than_four_characters_are_ignored(string storeName, string password)
        => PasswordPolicy.Check(password, null, storeName).ShouldBeEmpty();

    [Fact]
    public void Four_character_store_name_is_checked()
        => PasswordPolicy.Check("my-ABCD-store-9", null, "abcd").ShouldBe([IdentityErrorCodes.PasswordContainsStoreName]);

    [Theory]
    [InlineData("YourPOS-rocks!")]
    [InlineData("my yourpos 2026")]
    [InlineData("xxYOURPOSxx")]
    public void Password_containing_the_product_name_is_rejected(string password)
        => PasswordPolicy.Check(password, null, null).ShouldBe([IdentityErrorCodes.PasswordContainsProductName]);

    [Fact]
    public void Several_violations_are_all_reported()
    {
        var violations = PasswordPolicy.Check("bob", "bob", null);
        violations.ShouldContain(IdentityErrorCodes.PasswordTooShort);
        violations.ShouldContain(IdentityErrorCodes.PasswordContainsUsername);

        PasswordPolicy.Check("maria-bakery-yourpos", "maria", "Bakery").ShouldBe(
            [IdentityErrorCodes.PasswordContainsUsername, IdentityErrorCodes.PasswordContainsStoreName, IdentityErrorCodes.PasswordContainsProductName],
            ignoreOrder: true);
    }

    [Fact]
    public void Any_characters_are_allowed_without_composition_rules()
    {
        PasswordPolicy.Check("all lowercase words here", null, null).ShouldBeEmpty();
        PasswordPolicy.Check("كلمة سر طويلة", null, null).ShouldBeEmpty();
    }

    private static string RandomLike(int length)
    {
        const string pool = "Zq7#Lm2!Kx9$Wv4%";
        return string.Concat(Enumerable.Range(0, length).Select(i => pool[(i * 7 + i / 16) % pool.Length]));
    }
}
