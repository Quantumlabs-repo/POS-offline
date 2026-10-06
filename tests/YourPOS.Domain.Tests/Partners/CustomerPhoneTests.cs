using YourPOS.Domain.Partners;

namespace YourPOS.Domain.Tests.Partners;

public sealed class CustomerPhoneTests
{
    [Fact]
    public void Create_KeepsEnteredPhone_AndStoresAsciiDigits()
    {
        var customer = Customer.Create("Rami", " ٠٣-١٢٣ ٤٥٦ ", null, null, TestData.Now);

        customer.Phone.ShouldBe("٠٣-١٢٣ ٤٥٦");
        customer.PhoneDigits.ShouldBe("03123456");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void Create_WithoutPhone_HasNoDigits(string? phone)
    {
        var customer = Customer.Create("Rami", phone, null, null, TestData.Now);

        customer.Phone.ShouldBeNull();
        customer.PhoneDigits.ShouldBeNull();
    }

    [Fact]
    public void Create_PhoneWithoutDigits_KeepsPhone_ButDigitsAreNull()
    {
        var customer = Customer.Create("Rami", "ask at counter", null, null, TestData.Now);

        customer.Phone.ShouldBe("ask at counter");
        customer.PhoneDigits.ShouldBeNull();
    }

    [Fact]
    public void UpdateContact_RecomputesDigits_AndClearsThemWithThePhone()
    {
        var customer = Customer.Create("Rami", "03 123 456", null, null, TestData.Now);

        customer.UpdateContact("+961 (71) 000-111", null, null, TestData.Now.AddMinutes(1));
        customer.PhoneDigits.ShouldBe("96171000111");

        customer.UpdateContact(null, "r@example.com", null, TestData.Now.AddMinutes(2));
        customer.Phone.ShouldBeNull();
        customer.PhoneDigits.ShouldBeNull();
    }

    [Fact]
    public void Create_PhoneAtMaxLength_IsAccepted_AndLongerIsRejected()
    {
        var atMax = Customer.Create("Rami", new string('٧', ContactLimits.PhoneMaxLength), null, null, TestData.Now);
        atMax.PhoneDigits.ShouldBe(new string('7', ContactLimits.PhoneMaxLength));

        Should.Throw<ArgumentException>(
            () => Customer.Create("Rami", new string('7', ContactLimits.PhoneMaxLength + 1), null, null, TestData.Now));
    }

    [Fact]
    public void Rename_DoesNotChangePhoneDigits()
    {
        var customer = Customer.Create("Rami", "03-123", null, null, TestData.Now);
        customer.Rename("Rami K.", TestData.Now.AddMinutes(1));
        customer.PhoneDigits.ShouldBe("03123");
    }
}
