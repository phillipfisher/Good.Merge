using System.Diagnostics;
using Good.Merge.App.Infrastructure;
using Good.Merge.Engine;
using Good.Merge.Rendering;
using SkiaSharp;
using SkiaSharp.Views.Maui;
using SkiaSharp.Views.Maui.Controls;

namespace Good.Merge.App.Controls;

/// <summary>Shared by the canvases: one clock, redraw while something moves, logical coordinates.</summary>
public abstract class SceneCanvas : SKCanvasView
{
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private bool _scheduled;

    protected SceneCanvas()
    {
        HorizontalOptions = LayoutOptions.Fill;
        VerticalOptions = LayoutOptions.Fill;
        AutomationProperties.SetIsInAccessibleTree(this, false);
    }

    public static double Now => Clock.Elapsed.TotalSeconds;

    /// <summary>Draws one frame. The result is the delay until the next one in seconds, or null when nothing moves.</summary>
    protected abstract double? Draw(SKCanvas canvas, double width, double height);

    protected override void OnPaintSurface(SKPaintSurfaceEventArgs e)
    {
        var canvas = e.Surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        if (Width <= 0 || Height <= 0)
        {
            return;
        }

        canvas.Save();
        canvas.Scale((float)(e.Info.Width / Width));
        var next = Draw(canvas, Width, Height);
        canvas.Restore();
        if (next is { } delay && !_scheduled)
        {
            _scheduled = true;
            Dispatcher.DispatchDelayed(TimeSpan.FromSeconds(delay), () =>
            {
                _scheduled = false;
                if (Handler is not null && IsVisible)
                {
                    InvalidateSurface();
                }
            });
        }
    }

    protected SKPoint ToLogical(SKTouchEventArgs e)
    {
        var density = CanvasSize.Width / (float)Width;
        return new SKPoint(e.Location.X / density, e.Location.Y / density);
    }
}

/// <summary>The merge board with drag and tap input. It reports what the player wants; the page decides.</summary>
public sealed class BoardCanvas : SceneCanvas
{
    private const double DragThreshold = 9;
    private readonly BoardScene _scene;
    private long? _finger;
    private SKPoint _start;
    private Placement? _pressed;

    public BoardCanvas(BoardScene scene)
    {
        _scene = scene;
        EnableTouchEvents = true;
        Touch += OnTouch;
    }

    public event Action<Cell>? Tapped;

    /// <summary>An item was picked up.</summary>
    public event Action<string>? Lifted;

    public event Action<string, Cell>? Dropped;

    public required Func<string, Cell, bool> CanDrop { get; init; }

    public void CancelDrag()
    {
        _finger = null;
        _pressed = null;
        _scene.Drag = null;
        InvalidateSurface();
    }

    protected override double? Draw(SKCanvas canvas, double width, double height) => _scene.Render(canvas, width, height, Now) ? 0.012 : null;

    private void OnTouch(object? sender, SKTouchEventArgs e)
    {
        e.Handled = true;
        if (Width <= 0 || CanvasSize.Width <= 0 || _scene.State is not { } state)
        {
            return;
        }

        var point = ToLogical(e);
        var cell = _scene.Layout.CellAt(point.X, point.Y);
        switch (e.ActionType)
        {
            case SKTouchAction.Pressed when _finger is null && e.MouseButton is SKMouseButton.Left or SKMouseButton.Unknown:
                _finger = e.Id;
                _start = point;
                _pressed = cell is null ? null : state.Board.At(cell.X, cell.Y);
                _scene.Focus = null;
                break;
            case SKTouchAction.Moved when _finger == e.Id && _pressed is { } item:
                if (_scene.Drag is null)
                {
                    if (SKPoint.Distance(point, _start) < DragThreshold || state.Board.Find(item.InstanceId) is null)
                    {
                        break;
                    }

                    Lifted?.Invoke(item.InstanceId);
                }

                _scene.Drag = new BoardDrag(item.InstanceId, point.X, point.Y, cell, cell is not null && CanDrop(item.InstanceId, cell));
                InvalidateSurface();
                break;
            case SKTouchAction.Released when _finger == e.Id:
                var drag = _scene.Drag;
                CancelDrag();
                if (drag is null)
                {
                    if (cell is not null && SKPoint.Distance(point, _start) < DragThreshold * 2)
                    {
                        Tapped?.Invoke(cell);
                    }
                }
                else if (cell is not null)
                {
                    Dropped?.Invoke(drag.InstanceId, cell);
                }

                break;
            case SKTouchAction.Cancelled or SKTouchAction.Exited when _finger == e.Id && e.ActionType == SKTouchAction.Cancelled:
                CancelDrag();
                break;
        }
    }
}

/// <summary>The isometric world with pan, zoom, picking and dragging of a decoration that is being placed.</summary>
public sealed class WorldCanvas : SceneCanvas
{
    private const double TapSlop = 10;
    private readonly WorldScene _scene;
    private readonly Dictionary<long, SKPoint> _fingers = [];
    private SKPoint _start;
    private bool _moved;
    private bool _dragsGhost;

    public WorldCanvas(WorldScene scene, bool interactive = true)
    {
        _scene = scene;
        EnableTouchEvents = interactive;
        InputTransparent = !interactive;
        if (interactive)
        {
            Touch += OnTouch;
        }
    }

    public event Action<SKPoint>? Tapped;

    /// <summary>The player moved the unconfirmed decoration to another cell.</summary>
    public event Action<Cell>? GhostMoved;

    public event Action? CameraChanged;

    protected override double? Draw(SKCanvas canvas, double width, double height)
    {
        var moving = _scene.Render(canvas, width, height, Now);

        // Clouds drift slowly, so a few frames a second are enough and save the battery.
        return moving ? 0.012 : _scene.AmbientMotion && !_scene.ReduceMotion ? 0.1 : null;
    }

    private void OnTouch(object? sender, SKTouchEventArgs e)
    {
        e.Handled = true;
        if (Width <= 0 || CanvasSize.Width <= 0)
        {
            return;
        }

        var point = ToLogical(e);
        switch (e.ActionType)
        {
            case SKTouchAction.Pressed:
                if (_fingers.Count == 0)
                {
                    _start = point;
                    _moved = false;
                    _dragsGhost = _scene.Ghost is not null && NearGhost(point);
                }

                _fingers[e.Id] = point;
                break;
            case SKTouchAction.Moved when e.InContact && _fingers.TryGetValue(e.Id, out var last):
                if (!_moved && _fingers.Count == 1 && SKPoint.Distance(point, _start) < TapSlop)
                {
                    break;
                }

                _moved = true;
                if (_fingers.Count == 1 && _dragsGhost)
                {
                    MoveGhost(point);
                }
                else if (_fingers.Count == 1)
                {
                    _scene.Camera.Pan(point.X - last.X, point.Y - last.Y);
                    CameraChanged?.Invoke();
                }
                else
                {
                    var other = _fingers.First(f => f.Key != e.Id).Value;
                    var before = SKPoint.Distance(last, other);
                    _scene.Camera.Pan((point.X - last.X) / 2, (point.Y - last.Y) / 2);
                    if (before > 1)
                    {
                        _scene.Camera.ZoomBy(SKPoint.Distance(point, other) / before, (point.X + other.X) / 2, (point.Y + other.Y) / 2);
                    }

                    CameraChanged?.Invoke();
                }

                _fingers[e.Id] = point;
                InvalidateSurface();
                break;
            case SKTouchAction.Released:
                if (_fingers.Remove(e.Id) && _fingers.Count == 0 && !_moved)
                {
                    Tapped?.Invoke(point);
                }

                break;
            case SKTouchAction.Cancelled:
                _fingers.Clear();
                break;
            case SKTouchAction.WheelChanged:
                _scene.Camera.ZoomBy(Math.Pow(1.0015, e.WheelDelta), point.X, point.Y);
                CameraChanged?.Invoke();
                InvalidateSurface();
                break;
        }
    }

    private bool NearGhost(SKPoint point)
    {
        var ghost = _scene.Ghost!;
        var (x, y) = GhostCenter(ghost);
        return Math.Pow(x - point.X, 2) + Math.Pow(y - point.Y, 2) < 70 * 70;
    }

    private (double X, double Y) GhostCenter(PlacementGhost ghost)
    {
        var size = _scene.FootprintOf(ghost.DecorationId);
        var center = _scene.Center(new CellRect(ghost.X, ghost.Y, size.Width, size.Height));
        return _scene.Camera.ToScreen(center.X, center.Y);
    }

    private void MoveGhost(SKPoint point)
    {
        var ghost = _scene.Ghost!;
        var cell = _scene.Snap(point.X, point.Y, _scene.FootprintOf(ghost.DecorationId));
        if (cell != new Cell(ghost.X, ghost.Y))
        {
            GhostMoved?.Invoke(cell);
        }
    }
}

/// <summary>Real, invisible buttons over a canvas for screen readers and switch access. Buttons are reused so focus stays.</summary>
public sealed class AccessLayer : AbsoluteLayout
{
    public void Show(IReadOnlyList<(Rect Bounds, string Description, Func<Task> Action)> targets)
    {
        ArgumentNullException.ThrowIfNull(targets);
        while (Children.Count > targets.Count)
        {
            Children.RemoveAt(Children.Count - 1);
        }

        for (var i = 0; i < targets.Count; i++)
        {
            Button button;
            if (i < Children.Count)
            {
                button = (Button)Children[i];
            }
            else
            {
                button = new Button { BackgroundColor = Colors.Transparent, BorderWidth = 0, Padding = 0 };
                Ui.OnClick(button, () => ((Func<Task>)button.CommandParameter)());
                Children.Add(button);
            }

            button.CommandParameter = targets[i].Action;
            SemanticProperties.SetDescription(button, targets[i].Description);
            SetLayoutBounds((IView)button, targets[i].Bounds);
        }
    }
}
