using YourPOS.Domain.Common;

namespace YourPOS.Domain.Catalog;

/// <summary>Product category (DATABASE §3.1 <c>categories</c>): flat list, deactivated rather than deleted.</summary>
public sealed class Category
{
    public const int NameMaxLength = 100;

    private Category()
    {
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Category Create(string name, DateTimeOffset now)
    {
        Ensure.Utc(now);
        return new Category
        {
            Id = Guid.CreateVersion7(),
            Name = Ensure.Text(name, 1, NameMaxLength),
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    public void Rename(string name, DateTimeOffset now)
    {
        Name = Ensure.Text(name, 1, NameMaxLength);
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

    private void Touch(DateTimeOffset now) => UpdatedAt = Ensure.Utc(now);
}
