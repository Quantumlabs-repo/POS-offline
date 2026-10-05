using YourPOS.Domain.Common;

namespace YourPOS.Domain.Expenses;

/// <summary>Expense category (DATABASE §3.7 <c>expense_categories</c>): deactivated rather than deleted.</summary>
public sealed class ExpenseCategory
{
    public const int NameMaxLength = 100;

    private ExpenseCategory()
    {
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static ExpenseCategory Create(string name, DateTimeOffset now)
    {
        Ensure.Utc(now);
        return new ExpenseCategory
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
