using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace YourPOS.Desktop.Controls;

/// <summary>
/// Vector icon from the catalog (DESIGN-SYSTEM §6). Draws a unit-frame geometry (Themes/Tokens/Icons.xaml) scaled to
/// <see cref="Size"/> and filled with the inherited <see cref="Foreground"/>; no Effect, no hit-test surface, no
/// automation peer (decorative: the owning control carries the accessible name).
/// <para>
/// Use <see cref="Kind"/> (<c>Kind="Warning" Size="16"</c> picks <c>Icon.Warning.16</c> when that drawing exists, else
/// <c>Icon.Warning</c>) or set <see cref="Data"/> directly. RTL: the icon renders LeftToRight (never mirrored) unless
/// its Kind is directional (<see cref="IconCatalog.Directional"/>) or <see cref="MirrorInRtl"/> is true; then it
/// follows the inherited flow direction.
/// </para>
/// </summary>
public sealed class Icon : FrameworkElement
{
    public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
        nameof(Data), typeof(Geometry), typeof(Icon),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(string), typeof(Icon),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnMirrorInputChanged));

    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(
        nameof(Size), typeof(double), typeof(Icon),
        new FrameworkPropertyMetadata(20d, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender),
        value => value is double size && size > 0 && !double.IsInfinity(size));

    public static readonly DependencyProperty MirrorInRtlProperty = DependencyProperty.Register(
        nameof(MirrorInRtl), typeof(bool), typeof(Icon), new PropertyMetadata(false, OnMirrorInputChanged));

    /// <summary>Inherited like text foreground, so an icon takes its control's (state) foreground.</summary>
    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(
        typeof(Icon),
        new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    private Geometry? _resolved;
    private string? _resolvedFor;

    static Icon()
    {
        FocusableProperty.OverrideMetadata(typeof(Icon), new FrameworkPropertyMetadata(false));
        IsHitTestVisibleProperty.OverrideMetadata(typeof(Icon), new UIPropertyMetadata(false));
        SnapsToDevicePixelsProperty.OverrideMetadata(typeof(Icon), new FrameworkPropertyMetadata(true));
    }

    public Icon() => UpdateFlowDirection();

    public Geometry? Data
    {
        get => (Geometry?)GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    /// <summary>Catalog name without prefix or size, e.g. <c>Barcode</c>, <c>ChevronRight</c>.</summary>
    public string? Kind
    {
        get => (string?)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public double Size
    {
        get => (double)GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    public bool MirrorInRtl
    {
        get => (bool)GetValue(MirrorInRtlProperty);
        set => SetValue(MirrorInRtlProperty, value);
    }

    public Brush? Foreground
    {
        get => (Brush?)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) => new(Size, Size);

    protected override Size ArrangeOverride(Size finalSize) => new(Size, Size);

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        var geometry = Data ?? Resolve();
        if (geometry is null)
        {
            return;
        }

        drawingContext.PushTransform(new ScaleTransform(Size, Size));
        drawingContext.DrawGeometry(Foreground, null, geometry);
        drawingContext.Pop();
    }

    private static void OnMirrorInputChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((Icon)d).UpdateFlowDirection();

    // Non-mirroring icons pin LeftToRight locally (WPF then un-mirrors them inside an RTL parent); directional icons
    // drop the local value and inherit the UI direction.
    private void UpdateFlowDirection()
    {
        if (MirrorInRtl || IconCatalog.MirrorsInRightToLeft(Kind))
        {
            ClearValue(FlowDirectionProperty);
        }
        else
        {
            FlowDirection = FlowDirection.LeftToRight;
        }
    }

    private Geometry? Resolve()
    {
        var kind = Kind;
        if (string.IsNullOrWhiteSpace(kind))
        {
            return null;
        }

        var cacheKey = kind + "|" + Size.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (_resolvedFor == cacheKey)
        {
            return _resolved;
        }

        _resolved = null;
        foreach (var key in IconCatalog.CandidateKeys(kind, Size))
        {
            if (TryFindResource(key) is Geometry geometry)
            {
                _resolved = geometry;
                break;
            }
        }

        _resolvedFor = _resolved is null ? null : cacheKey;
        return _resolved;
    }
}
