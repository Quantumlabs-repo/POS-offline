using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;

namespace YourPOS.Desktop.Controls;

/// <summary>
/// Search input (DESIGN-SYSTEM §7.4): search icon at the start edge, a Clear ghost button at the end edge while there
/// is text (both mirror with the layout), auto reading direction (the style sets <c>InputAssist.Direction=Auto</c>).
/// <see cref="DebouncedText"/> follows <c>Text</c> 200 ms after the last keystroke (immediately on Clear), so a page
/// binds its query to DebouncedText. Esc clears; Esc on an empty box raises <see cref="LeaveRequestedEvent"/> and, if
/// nobody handles it, moves focus to the next element (focus is never dropped).
/// </summary>
public sealed class SearchBox : TextBox
{
    /// <summary>Clears the text (the template's Clear button).</summary>
    public static readonly RoutedCommand ClearCommand = new(nameof(ClearCommand), typeof(SearchBox));

    public static readonly DependencyProperty DebouncedTextProperty = DependencyProperty.Register(
        nameof(DebouncedText), typeof(string), typeof(SearchBox),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnDebouncedTextChanged)
        {
            DefaultUpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged,
        });

    public static readonly DependencyProperty DebounceDelayProperty = DependencyProperty.Register(
        nameof(DebounceDelay), typeof(TimeSpan), typeof(SearchBox), new FrameworkPropertyMetadata(TimeSpan.FromMilliseconds(200)));

    public static readonly RoutedEvent LeaveRequestedEvent = EventManager.RegisterRoutedEvent(
        nameof(LeaveRequested), RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(SearchBox));

    private readonly DispatcherTimer _timer;
    private bool _syncing;

    public SearchBox()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Input, Dispatcher) { Interval = DebounceDelay };
        _timer.Tick += OnTimerTick;
        CommandBindings.Add(new CommandBinding(ClearCommand, (_, _) => Clear(), (_, e) => e.CanExecute = !string.IsNullOrEmpty(Text)));
        Unloaded += (_, _) => _timer.Stop();
    }

    public event RoutedEventHandler LeaveRequested
    {
        add => AddHandler(LeaveRequestedEvent, value);
        remove => RemoveHandler(LeaveRequestedEvent, value);
    }

    public string DebouncedText
    {
        get => (string)GetValue(DebouncedTextProperty);
        set => SetValue(DebouncedTextProperty, value);
    }

    public TimeSpan DebounceDelay
    {
        get => (TimeSpan)GetValue(DebounceDelayProperty);
        set => SetValue(DebounceDelayProperty, value);
    }

    /// <summary>Clears the text and publishes the empty query at once; focus stays in the box.</summary>
    public new void Clear()
    {
        _timer.Stop();
        SetCurrentValue(TextProperty, string.Empty);
        Publish();
        Focus();
    }

    protected override void OnTextChanged(TextChangedEventArgs e)
    {
        base.OnTextChanged(e);
        if (_syncing)
        {
            return;
        }

        _timer.Stop();
        _timer.Interval = DebounceDelay;
        _timer.Start();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Key == Key.Escape)
        {
            if (!string.IsNullOrEmpty(Text))
            {
                Clear();
                e.Handled = true;
                return;
            }

            var leave = new RoutedEventArgs(LeaveRequestedEvent, this);
            RaiseEvent(leave);
            if (!leave.Handled)
            {
                MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
            }

            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter)
        {
            // Enter publishes the query immediately (e.g. a scanned barcode followed by the Enter suffix).
            _timer.Stop();
            Publish();
        }

        base.OnKeyDown(e);
    }

    private static void OnDebouncedTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        // A ViewModel resetting the query (e.g. "Clear filters") updates the visible text too.
        var box = (SearchBox)d;
        if (box._syncing || string.Equals(box.Text, (string?)e.NewValue, StringComparison.Ordinal))
        {
            return;
        }

        box._syncing = true;
        try
        {
            box.SetCurrentValue(TextProperty, (string?)e.NewValue ?? string.Empty);
        }
        finally
        {
            box._syncing = false;
        }
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        _timer.Stop();
        Publish();
    }

    private void Publish()
    {
        _syncing = true;
        try
        {
            SetCurrentValue(DebouncedTextProperty, Text ?? string.Empty);
        }
        finally
        {
            _syncing = false;
        }
    }
}
