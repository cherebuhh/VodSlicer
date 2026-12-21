using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace VodSlicer.Controls;

/// <summary>
/// A compact two-handle range bar (seconds). Values are whole seconds; dragging raises <see cref="RangeChanged"/>.
/// </summary>
public sealed partial class TrimBar : UserControl
{
    private const double Inset = 10;
    private const double HandleSize = 20;

    private double _max = 1;
    private double _start;
    private double _end = 1;
    private bool _dragging;
    private bool _dragStart;
    private uint _pointerId;

    /// <summary>Raised while the user drags a handle (and once on release).</summary>
    public event EventHandler? RangeChanged;

    /// <summary>Raised when the drag finishes, so callers can refresh heavier UI.</summary>
    public event EventHandler? DragCompleted;

    public TrimBar()
    {
        InitializeComponent();
    }

    public double Maximum => _max;

    public double Start => _start;

    public double End => _end;

    public bool IsDragging => _dragging;

    public void SetRange(double maximum, double start, double end)
    {
        _max = Math.Max(1, maximum);
        _start = Math.Clamp(start, 0, _max);
        _end = Math.Clamp(end, _start, _max);
        UpdateVisuals();
    }

    private double UsableWidth => Math.Max(1, RootGrid.ActualWidth - Inset * 2);

    private double XOf(double seconds) => Inset + UsableWidth * (seconds / _max);

    private double SecondsFromX(double x)
    {
        var fraction = Math.Clamp((x - Inset) / UsableWidth, 0, 1);
        return Math.Round(fraction * _max);
    }

    private void UpdateVisuals()
    {
        if (RootGrid.ActualWidth <= Inset * 2) return;

        var xs = XOf(_start);
        var xe = XOf(_end);

        Fill.Margin = new Thickness(xs, 0, 0, 0);
        Fill.Width = Math.Max(0, xe - xs);
        StartHandle.Margin = new Thickness(xs - HandleSize / 2, 0, 0, 0);
        EndHandle.Margin = new Thickness(xe - HandleSize / 2, 0, 0, 0);
    }

    private void MoveHandleTo(double x)
    {
        if (_max <= 1) return;

        var value = SecondsFromX(x);
        if (_dragStart)
        {
            var limit = Math.Max(0, _end - 1);
            _start = Math.Clamp(value, 0, limit);
        }
        else
        {
            var limit = Math.Min(_max, _start + 1);
            _end = Math.Clamp(value, limit, _max);
        }

        UpdateVisuals();
        RangeChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => UpdateVisuals();

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (_max <= 1) return;

        var point = e.GetCurrentPoint(RootGrid);
        if (!point.Properties.IsLeftButtonPressed) return;

        var x = point.Position.X;
        _dragStart = Math.Abs(x - XOf(_start)) <= Math.Abs(x - XOf(_end));
        _dragging = true;
        _pointerId = e.Pointer.PointerId;
        RootGrid.CapturePointer(e.Pointer);

        MoveHandleTo(x);
        e.Handled = true;
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_dragging || e.Pointer.PointerId != _pointerId) return;

        MoveHandleTo(e.GetCurrentPoint(RootGrid).Position.X);
        e.Handled = true;
    }

    private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_dragging || e.Pointer.PointerId != _pointerId) return;

        _dragging = false;
        RootGrid.ReleasePointerCapture(e.Pointer);
        RangeChanged?.Invoke(this, EventArgs.Empty);
        DragCompleted?.Invoke(this, EventArgs.Empty);
        e.Handled = true;
    }

    private void OnPointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        if (!_dragging) return;

        _dragging = false;
        RangeChanged?.Invoke(this, EventArgs.Empty);
        DragCompleted?.Invoke(this, EventArgs.Empty);
    }
}
