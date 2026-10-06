using YourPOS.Domain.Common;
using YourPOS.Domain.Search;

namespace YourPOS.Domain.Partners;

/// <summary>
/// A customer (DATABASE §3.3 <c>customers</c>). Names are not unique; customers are deactivated, never deleted.
/// <see cref="SearchName"/> always equals <see cref="SearchTextNormalizer.Normalize"/> of <see cref="Name"/>, and
/// <see cref="PhoneDigits"/> always equals <see cref="PhoneDigitsNormalizer.Normalize"/> of <see cref="Phone"/> (D17).
/// </summary>
public sealed class Customer
{
    private Customer()
    {
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string SearchName { get; private set; } = string.Empty;

    /// <summary>The phone exactly as entered (trimmed); shown to users.</summary>
    public string? Phone { get; private set; }

    /// <summary>ASCII digits of <see cref="Phone"/> for indexed prefix search; null when the phone is absent or has no digits.</summary>
    public string? PhoneDigits { get; private set; }

    public string? Email { get; private set; }

    public string? Notes { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Customer Create(string name, string? phone, string? email, string? notes, DateTimeOffset now)
    {
        Ensure.Utc(now);
        var entity = new Customer
        {
            Id = Guid.CreateVersion7(),
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now,
        };
        entity.SetName(name);
        entity.SetContact(phone, email, notes);
        return entity;
    }

    public void Rename(string name, DateTimeOffset now)
    {
        SetName(name);
        Touch(now);
    }

    /// <summary>Replaces phone, email and notes (blank becomes null).</summary>
    public void UpdateContact(string? phone, string? email, string? notes, DateTimeOffset now)
    {
        SetContact(phone, email, notes);
        Touch(now);
    }

    public void Deactivate(DateTimeOffset now)
    {
        IsActive = false;
        Touch(now);
    }

    public void Activate(DateTimeOffset now)
    {
        IsActive = true;
        Touch(now);
    }

    private void SetName(string name)
    {
        Name = Ensure.Text(name, 1, ContactLimits.NameMaxLength);
        SearchName = SearchTextNormalizer.Normalize(Name);
    }

    private void SetContact(string? phone, string? email, string? notes)
    {
        Phone = Ensure.OptionalText(phone, ContactLimits.PhoneMaxLength);
        PhoneDigits = PhoneDigitsNormalizer.Normalize(Phone);
        Email = Ensure.OptionalText(email, ContactLimits.EmailMaxLength);
        Notes = Ensure.OptionalText(notes, ContactLimits.NotesMaxLength);
    }

    private void Touch(DateTimeOffset now) => UpdatedAt = Ensure.Utc(now);
}
