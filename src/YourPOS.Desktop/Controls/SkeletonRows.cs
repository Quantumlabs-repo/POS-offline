using System.Windows;
using System.Windows.Controls;

namespace YourPOS.Desktop.Controls;

/// <summary>
/// Skeleton loading rows for a grid body (DESIGN-SYSTEM §7.6, §11): <see cref="RowCount"/> (default 8) rows, each a
/// divider-separated line holding a few Surface.Panel bars (<c>Skeleton.Bar</c>). It is purely decorative (no
/// automation peer content, not hit-testable); the owning page decides WHEN to show it (only after 300 ms of loading,
/// to avoid a flash) and exposes the loading state to assistive technology through its own status text.
/// Template: Themes/Controls/DataGrid.xaml.
/// </summary>
public sealed class SkeletonRows : Control
{
    public static readonly DependencyProperty RowCountProperty = DependencyProperty.Register(
        nameof(RowCount), typeof(int), typeof(SkeletonRows),
        new FrameworkPropertyMetadata(8, (d, _) => ((SkeletonRows)d).Rebuild()),
        value => value is int count && count is >= 1 and <= 50);

    public static readonly DependencyProperty ColumnWeightsProperty = DependencyProperty.Register(
        nameof(ColumnWeights), typeof(string), typeof(SkeletonRows),
        new FrameworkPropertyMetadata("3*,*,*,*", (d, _) => ((SkeletonRows)d).Rebuild()));

    private Panel? _rows;

    static SkeletonRows() => FocusableProperty.OverrideMetadata(typeof(SkeletonRows), new FrameworkPropertyMetadata(false));

    /// <summary>Number of skeleton rows (1 to 50).</summary>
    public int RowCount
    {
        get => (int)GetValue(RowCountProperty);
        set => SetValue(RowCountProperty, value);
    }

    /// <summary>Comma-separated GridLength list describing the bar columns (default "3*,*,*,*": one wide name column).</summary>
    public string ColumnWeights
    {
        get => (string)GetValue(ColumnWeightsProperty);
        set => SetValue(ColumnWeightsProperty, value);
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _rows = GetTemplateChild("PART_Rows") as Panel;
        Rebuild();
    }

    private void Rebuild()
    {
        if (_rows is null)
        {
            return;
        }

        _rows.Children.Clear();
        var converter = new GridLengthConverter();
        var lengths = ColumnWeights
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(text => converter.ConvertFromInvariantString(text) is GridLength length ? length : new GridLength(1, GridUnitType.Star))
            .ToList();
        if (lengths.Count == 0)
        {
            lengths.Add(new GridLength(1, GridUnitType.Star));
        }

        var barStyle = TryFindResource("Skeleton.Bar") as Style;
        var dividerBrush = TryFindResource("Brush.Border.Subtle") as System.Windows.Media.Brush;
        var rowHeight = TryFindResource("Size.Row.Regular") as double? ?? 40d;
        for (var row = 0; row < RowCount; row++)
        {
            var grid = new Grid { Height = rowHeight };
            foreach (var length in lengths)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = length });
            }

            for (var column = 0; column < lengths.Count; column++)
            {
                var bar = new Border { Style = barStyle, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(bar, column);
                grid.Children.Add(bar);
            }

            _rows.Children.Add(new Border
            {
                BorderBrush = dividerBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Child = grid,
            });
        }
    }
}
