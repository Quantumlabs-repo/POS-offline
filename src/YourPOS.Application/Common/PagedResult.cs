namespace YourPOS.Application.Common;

/// <summary>One page of a list query. <see cref="Page"/> is 1-based; <see cref="TotalCount"/> counts all matching rows.</summary>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize)
{
    public int PageCount => PageSize <= 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}

/// <summary>Paging limits shared by list queries.</summary>
public static class Paging
{
    public const int MaxPageSize = 200;
    public const int DefaultPageSize = 50;
}

public enum SortDirection
{
    Ascending,
    Descending,
}
