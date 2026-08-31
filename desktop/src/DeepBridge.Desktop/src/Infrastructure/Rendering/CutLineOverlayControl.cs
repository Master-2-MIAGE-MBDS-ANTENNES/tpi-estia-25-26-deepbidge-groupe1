using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Rendering;

namespace DeepBridge.Desktop.Infrastructure.Rendering;

public sealed class CutLineCompletedEventArgs(Point start, Point end) : EventArgs
{
    public Point Start { get; } = start;
    public Point End { get; } = end;
}

public class CutLineOverlayControl : Control, ICustomHitTest
{
    public static readonly StyledProperty<double> ImageAspectRatioProperty =
        AvaloniaProperty.Register<CutLineOverlayControl, double>(nameof(ImageAspectRatio), 1.0);

    public static readonly StyledProperty<bool> IsLineVisibleProperty =
        AvaloniaProperty.Register<CutLineOverlayControl, bool>(nameof(IsLineVisible), true);

    public static readonly StyledProperty<bool> IsInteractionEnabledProperty =
        AvaloniaProperty.Register<CutLineOverlayControl, bool>(nameof(IsInteractionEnabled));

    public double ImageAspectRatio
    {
        get => GetValue(ImageAspectRatioProperty);
        set => SetValue(ImageAspectRatioProperty, value);
    }

    public bool IsLineVisible
    {
        get => GetValue(IsLineVisibleProperty);
        set => SetValue(IsLineVisibleProperty, value);
    }

    public bool IsInteractionEnabled
    {
        get => GetValue(IsInteractionEnabledProperty);
        set => SetValue(IsInteractionEnabledProperty, value);
    }

    // Le contrôle ne possède aucune géométrie de fond avant le premier tracé. Sans test de
    // collision explicite, Avalonia peut transmettre l’appui à l’image située dessous.
    public bool HitTest(Point point) => IsInteractionEnabled;

    public event EventHandler<CutLineCompletedEventArgs>? LineCompleted;

    private Point? _start;
    private Point? _end;
    private bool _dragging;

    public CutLineOverlayControl()
    {
        PointerPressed += OnPointerPressed;
        PointerMoved += OnPointerMoved;
        PointerReleased += OnPointerReleased;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if ((_dragging || IsInteractionEnabled || IsLineVisible)
            && _start is { } start && _end is { } end)
        {
            context.DrawLine(new Pen(Brushes.Cyan, 3), start, end);
            context.DrawEllipse(Brushes.Cyan, null, start, 4, 4);
            context.DrawEllipse(Brushes.Cyan, null, end, 4, 4);
        }
    }

    public void Clear()
    {
        _start = _end = null;
        InvalidateVisual();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsLineVisibleProperty
            || change.Property == IsInteractionEnabledProperty
            || change.Property == ImageAspectRatioProperty)
        {
            InvalidateVisual();
        }
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var point = ClampToImage(e.GetPosition(this));
        if (point is null)
        {
            return;
        }

        _start = _end = point;
        _dragging = true;
        e.Pointer.Capture(this);
        InvalidateVisual();
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }

        _end = ClampToImage(e.GetPosition(this)) ?? _end;
        InvalidateVisual();
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_dragging || _start is not { } start || _end is not { } end)
        {
            return;
        }

        _dragging = false;
        e.Pointer.Capture(null);
        if (Math.Pow(end.X - start.X, 2) + Math.Pow(end.Y - start.Y, 2) < 25)
        {
            _start = _end = null;
            InvalidateVisual();
            return;
        }

        Rect image = ImageRect();
        var normalizedStart = new Point((start.X - image.X) / image.Width, (start.Y - image.Y) / image.Height);
        var normalizedEnd = new Point((end.X - image.X) / image.Width, (end.Y - image.Y) / image.Height);
        LineCompleted?.Invoke(this, new CutLineCompletedEventArgs(normalizedStart, normalizedEnd));
    }

    private Point? ClampToImage(Point point)
    {
        Rect image = ImageRect();
        if (!image.Contains(point) && !_dragging)
        {
            return null;
        }

        return new Point(
            Math.Clamp(point.X, image.Left, image.Right),
            Math.Clamp(point.Y, image.Top, image.Bottom));
    }

    private Rect ImageRect()
    {
        double controlAspect = Bounds.Width / Math.Max(1, Bounds.Height);
        double imageAspect = Math.Max(0.0001, ImageAspectRatio);
        if (controlAspect > imageAspect)
        {
            double width = Bounds.Height * imageAspect;
            return new Rect((Bounds.Width - width) / 2, 0, width, Bounds.Height);
        }

        double height = Bounds.Width / imageAspect;
        return new Rect(0, (Bounds.Height - height) / 2, Bounds.Width, height);
    }
}
