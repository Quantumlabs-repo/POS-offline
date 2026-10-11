using CommunityToolkit.Mvvm.ComponentModel;
using YourPOS.Application.Common;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Catalog;

/// <summary>
/// The paging state of a server-paged grid (DESIGN-SYSTEM §7.6: "Showing 1-50 of 4,312" with Previous and Next). Pages are
/// 1-based; the page ViewModel owns the Previous/Next commands and reloads.
/// </summary>
public sealed partial class PagerState : ObservableObject
{
    public PagerState(int pageSize = Paging.DefaultPageSize)
    {
        PageSize = pageSize;
    }

    public int PageSize { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanPrevious), nameof(CanNext), nameof(Summary), nameof(IsPaged))]
    private int _page = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanNext), nameof(Summary), nameof(IsPaged))]
    private int _totalCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary))]
    private int _shown;

    public bool CanPrevious => Page > 1;

    public bool CanNext => (long)Page * PageSize < TotalCount;

    /// <summary>More than one page exists (the pager is only worth showing then).</summary>
    public bool IsPaged => TotalCount > PageSize;

    /// <summary>"Showing {from}-{to} of {total}".</summary>
    public LocalizedText Summary => LocalizedText.Of("Paging.Summary").WithArgs(
        ("from", Shown == 0 ? 0 : ((Page - 1) * PageSize) + 1),
        ("to", ((Page - 1) * PageSize) + Shown),
        ("total", TotalCount));

    public void Update<T>(PagedResult<T> result)
    {
        ArgumentNullException.ThrowIfNull(result);
        Page = result.Page;
        TotalCount = result.TotalCount;
        Shown = result.Items.Count;
    }

    public void Reset()
    {
        Page = 1;
        TotalCount = 0;
        Shown = 0;
    }
}

internal static class LocalizedTextArguments
{
    public static LocalizedText WithArgs(this LocalizedText text, params (string Name, object Value)[] args)
        => text with { Args = args.ToDictionary(pair => pair.Name, pair => pair.Value, StringComparer.Ordinal) };
}
