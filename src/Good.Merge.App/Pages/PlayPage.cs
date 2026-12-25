using Good.Merge.App.Controls;
using Good.Merge.App.Infrastructure;
using Good.Merge.App.Services;
using Good.Merge.Client;
using Good.Merge.Engine;
using Good.Merge.Rendering;
using Microsoft.Maui.Controls.Shapes;

namespace Good.Merge.App.Pages;

/// <summary>
/// The game: merge board and world, one at a time or side by side. Both show the same session. This file holds the layout and
/// the board; the other parts hold the world with decorating, and the sheets.
/// </summary>
public sealed partial class PlayPage : AppPage
{
    private readonly ContentView _headerHost = new();
    private readonly ContentView _boardTools = new();
    private readonly ContentView _boardNotice = new();
    private readonly ContentView _boardPanel = new();
    private readonly ContentView _worldTools = new();
    private readonly ContentView _worldPanel = new();
    private readonly ContentView _tabs = new();
    private readonly AccessLayer _boardAccess = new();
    private readonly AccessLayer _worldAccess = new();
    private ZoneSession _session;
    private BoardScene _board;
    private WorldScene _world;
    private BoardCanvas? _boardCanvas;
    private WorldCanvas? _worldCanvas;
    private Label? _worldHint;
    private View? _boardPane;
    private View? _worldPane;
    private ScreenShape _shape = ScreenShape.Portrait;
    private (ScreenShape, bool, bool) _fit;
    private IDispatcherTimer? _readerWatch;
    private PlayView _view;
    private SplitPreference _split;
    private string? _selected;
    private string? _dropped;
    private bool _tutorialShown;

    public PlayPage(ZoneSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
        _board = null!;
        _world = null!;
        Attach(session);
    }

    private enum ScreenShape
    {
        Portrait,

        /// <summary>Low and wide, for example a phone on its side: controls sit next to the canvas.</summary>
        Side,

        /// <summary>Room for the board and the world together.</summary>
        Wide,
    }

    private ZoneEngine Engine => _session.Engine;

    private ZoneContent Zone => _session.Zone;

    private ZoneState State => _session.State;

    private bool ShowsBoth => _shape == ScreenShape.Wide && _split == SplitPreference.Split && !_decorating;

    private bool ShowsBoard => !_decorating && (ShowsBoth || (_shape == ScreenShape.Wide ? _split == SplitPreference.MaximizeMerge : _view == PlayView.Merge));

    private bool ShowsWorld => ShowsBoth || !ShowsBoard;

    /// <summary>Upright phones without room for a tip and the item panel. The board comes first there.</summary>
    private bool IsSmall => _shape == ScreenShape.Portrait && Height is > 0 and < 740;

    private bool IsTiny => IsSmall && Height < 640;

    /// <summary>Alternatives to dragging for players who cannot or do not want to drag.</summary>
    private static bool TapToMerge => Host.Settings.TapToMerge || PlatformAccess.NeedsButtons;

    public override bool HandleKey(AppKey key)
    {
        if (HasSheet)
        {
            return base.HandleKey(key);
        }

        switch (key)
        {
            case AppKey.Back when _world.Ghost is not null:
                CancelPlacement();
                return true;
            case AppKey.Left or AppKey.Right or AppKey.Up or AppKey.Down:
                Step(key switch { AppKey.Left => (-1, 0), AppKey.Right => (1, 0), AppKey.Up => (0, -1), _ => (0, 1) });
                return true;
            case AppKey.Activate when _world.Ghost is not null:
                _ = ConfirmPlacementAsync();
                return true;
            case AppKey.Activate when ShowsBoard && _board.Focus is { } cell:
                _ = ActAsync(cell, tapToMerge: true);
                return true;
            case AppKey.Generate when ShowsBoard && SelectedPlacement() is { IsGenerator: true } generator:
                _ = GenerateAsync(generator.InstanceId);
                return true;
            case AppKey.Flip when _world.Ghost is not null:
                FlipGhost();
                return true;
            case AppKey.ZoomIn or AppKey.ZoomOut when ShowsWorld && _worldCanvas is { } canvas:
                _world.Camera.ZoomBy(key == AppKey.ZoomIn ? 1.25 : 0.8, canvas.Width / 2, canvas.Height / 2);
                CameraMoved();
                return true;
            case AppKey.ResetCamera when ShowsWorld:
                ResetCamera();
                return true;
            case AppKey.SwitchView when !_decorating:
                Show(ShowsBoard && !ShowsBoth ? PlayView.World : PlayView.Merge);
                return true;
            default:
                return base.HandleKey(key);
        }
    }

    protected override View Build()
    {
        foreach (var host in new[] { _headerHost, _boardTools, _boardNotice, _boardPanel, _worldTools, _worldPanel, _tabs })
        {
            Detach(host);
        }

        Detach(_boardAccess);
        Detach(_worldAccess);
        _board.Palette = _world.Palette = Theme.Palette;
        _boardCanvas = new BoardCanvas(_board) { CanDrop = (id, cell) => Engine.CheckDrop(State, id, cell.X, cell.Y) == ActionFailure.None };
        _boardCanvas.Tapped += cell => _ = ActAsync(cell, TapToMerge);
        _boardCanvas.Lifted += Lift;
        _boardCanvas.Dropped += (id, cell) => _ = DropAsync(id, cell);
        _boardCanvas.SizeChanged += (_, _) => UpdateAccess();
        _worldCanvas = new WorldCanvas(_world);
        _worldCanvas.Tapped += point => _ = TapWorldAsync(point);
        _worldCanvas.GhostMoved += MoveGhost;
        _worldCanvas.CameraChanged += UpdateAccess;
        _worldCanvas.SizeChanged += (_, _) => Dispatcher.Dispatch(UpdateAccess);

        var compact = Height is > 0 and < 740;
        var gap = IsTiny ? 5 : compact ? 6 : 10;
        var boardArea = new Grid { Children = { _boardCanvas, _boardAccess } };
        var worldArea = WorldArea();
        View content;
        if (_shape == ScreenShape.Side)
        {
            foreach (var host in new[] { _boardTools, _worldTools, _boardNotice, _boardPanel, _worldPanel })
            {
                host.Margin = 0;
            }

            var controls = Ui.Column(gap, _boardTools, _worldTools, _boardNotice, _boardPanel, _worldPanel);
            var side = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)], RowSpacing = gap };
            side.Add(_headerHost);
            side.Add(new ScrollView { Content = controls }, 0, 1);
            side.Add(_tabs, 0, 2);
            var grid = new Grid { ColumnDefinitions = [new(GridLength.Star), new(new GridLength(Math.Clamp(Width * 0.42, 290, 420)))], ColumnSpacing = 12, Padding = new Thickness(12, 8) };
            grid.Add(boardArea);
            grid.Add(worldArea);
            grid.Add(side, 1);
            _boardPane = boardArea;
            _worldPane = worldArea;
            content = grid;
        }
        else
        {
            _boardPane = Pane(_boardTools, boardArea, gap, _boardNotice, _boardPanel);
            _worldPane = Pane(_worldTools, worldArea, gap, _worldPanel);
            var panes = new Grid { ColumnSpacing = 16 };
            if (ShowsBoth)
            {
                panes.ColumnDefinitions = [new(new GridLength(9, GridUnitType.Star)), new(new GridLength(10, GridUnitType.Star))];
                panes.Add(_boardPane, 0);
                panes.Add(_worldPane, 1);
            }
            else
            {
                panes.Add(_boardPane);
                panes.Add(_worldPane);
            }

            var grid = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)], RowSpacing = gap, Padding = compact ? new Thickness(12, 6, 12, 8) : new Thickness(16, 12) };
            grid.Add(_headerHost);
            grid.Add(panes, 0, 1);
            grid.Add(_tabs, 0, 2);
            content = grid;
        }

        UpdateAll();
        return content;
    }

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        if (width <= 0 || height <= 0)
        {
            return;
        }

        var shape = width >= 900 && height >= 600 ? ScreenShape.Wide : width > height ? ScreenShape.Side : ScreenShape.Portrait;
        var fit = (shape, height < 640, height < 740);
        if (fit != _fit)
        {
            // Leaving the split view keeps what the player last looked at.
            _fit = fit;
            _shape = shape;
            Rebuild();
        }
    }

    protected override void OnAppearing()
    {
        if (Host.Zone != _session)
        {
            // The progress was reset or another zone was opened in the settings.
            if (Host.Zone is null)
            {
                Dispatcher.Dispatch(() => _ = Nav.HomeAsync());
                return;
            }

            Attach(Host.Zone);
        }

        _board.Images = _world.Images = Host.Images;
        ApplySettings();
        base.OnAppearing();
        UpdateAll();
        WatchScreenReader();
        _session.Changed += OnChanged;
        _session.SaveProblemChanged += OnSaveProblem;
        Host.Leaving += SaveView;
        if (_session.HasSaveProblem)
        {
            _ = ShowSaveProblemAsync();
        }
        else if (_session.Condition == SaveCondition.RecoveredFromBackup && !_recoveryShown)
        {
            _recoveryShown = true;
            Toast(S.RecoveredFromBackup);
        }

        _ = PreloadAsync();
    }

    /// <summary>A screen reader can start at any moment, and the platforms announce that in different ways or not at all.</summary>
    private void WatchScreenReader()
    {
        _readerWatch?.Stop();
        var active = PlatformAccess.NeedsButtons;
        _readerWatch = Dispatcher.CreateTimer();
        _readerWatch.Interval = TimeSpan.FromSeconds(2);
        _readerWatch.Tick += (_, _) =>
        {
            if (PlatformAccess.NeedsButtons != active)
            {
                active = !active;
                UpdateAll();
            }
        };
        _readerWatch.Start();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _readerWatch?.Stop();
        _boardCanvas?.CancelDrag();
        _session.Changed -= OnChanged;
        _session.SaveProblemChanged -= OnSaveProblem;
        Host.Leaving -= SaveView;
        SaveView();
    }

    protected override async Task OnBackAsync()
    {
        if (_decorating)
        {
            await LeaveDecorateAsync();
            return;
        }

        if (_session.HasSaveProblem && !await _session.RetryAsync())
        {
            await ShowSaveProblemAsync();
            return;
        }

        await Nav.PopAsync();
    }

    private static void Detach(View view)
    {
        if (view.Parent is Layout parent)
        {
            parent.Remove(view);
        }
    }

    private static Grid Pane(View tools, View canvas, double gap, params ReadOnlySpan<View> below)
    {
        // Margins instead of row spacing: hidden rows must not leave a gap.
        var grid = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star)] };
        tools.Margin = new Thickness(0, 0, 0, gap);
        grid.Add(tools);
        grid.Add(canvas, 0, 1);
        foreach (var view in below)
        {
            view.Margin = new Thickness(0, gap, 0, 0);
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            grid.Add(view, 0, grid.RowDefinitions.Count - 1);
        }

        return grid;
    }

    private string Name(ItemDef item) => Zone.Text(item.NameKey, Host.Locale);

    private string Name(DecorationDef decoration) => Zone.Text(decoration.NameKey, Host.Locale);

    private string Name(ProjectDef project) => Zone.Text(project.NameKey, Host.Locale);

    private string Name(GeneratorDef generator) => Zone.Text(generator.NameKey, Host.Locale);

    private Placement? SelectedPlacement() => _selected is null ? null : State.Board.Find(_selected);

    private void Attach(ZoneSession session)
    {
        _session = session;
        var view = Host.Player.View.Current.Zone(session.Zone.ZoneId);
        _view = view.View;
        _split = view.Split;
        _selected = view.Selected is { } id && session.State.Board.Find(id) is not null ? id : null;
        _board = new BoardScene(session.Zone) { State = session.State };
        _world = new WorldScene(session.Zone) { State = session.State };
        if (view is { CameraX: { } x, CameraY: { } y, CameraZoom: { } zoom })
        {
            // Applied to the real size on the first frame.
            _world.Camera.Restore(x, y, zoom);
        }
    }

    private void ApplySettings()
    {
        var settings = Host.Settings;
        _board.ShowTiers = settings.TierNumbers;
        _board.ShowIndicators = settings.ExtraIndicators;
        _board.ReduceMotion = _world.ReduceMotion = Host.ReduceMotion;
        _world.AmbientMotion = settings.AmbientAnimations;
    }

    /// <summary>Decodes the art of the world ahead of its first use, so that switching to it is instant.</summary>
    private async Task PreloadAsync()
    {
        if (Host.Images is { } images)
        {
            await Task.Run(() => images.Preload(Zone.Decorations.Select(d => d.AssetId)));
        }
    }

    private void SaveView()
    {
        var camera = _world.Camera;
        var view = new ZoneView(Zone.ZoneId)
        {
            View = _view,
            Split = _split,
            Selected = _selected,
            CameraX = camera.IsFitted ? null : camera.X,
            CameraY = camera.IsFitted ? null : camera.Y,
            CameraZoom = camera.IsFitted ? null : camera.Zoom,
        };
        if (Host.Zone == _session)
        {
            Host.Player.View.Update(v => v.With(view));
        }
    }

    private void Show(PlayView view)
    {
        _view = view;
        if (_shape == ScreenShape.Wide && !ShowsBoth)
        {
            _split = view == PlayView.Merge ? SplitPreference.MaximizeMerge : SplitPreference.MaximizeWorld;
        }

        SaveView();
        UpdateAll();
    }

    private void ShowSplit(SplitPreference split)
    {
        _split = split;
        _view = split switch { SplitPreference.MaximizeMerge => PlayView.Merge, SplitPreference.MaximizeWorld => PlayView.World, _ => _view };
        SaveView();
        Rebuild();
    }

    private void UpdateAll()
    {
        _board.State = _world.State = State;
        _board.Images = _world.Images = Host.Images;
        _boardPane?.IsVisible = ShowsBoard;
        _worldPane?.IsVisible = ShowsWorld;
        _boardTools.IsVisible = ShowsBoard;
        _worldTools.IsVisible = ShowsWorld && !_decorating;
        UpdateHeader();
        UpdateTools();
        UpdateTabs();
        UpdateBoard();
        UpdateWorld();
    }

    private void UpdateHeader()
    {
        if (_decorating)
        {
            _headerHost.Content = PageHeader(S.Decorate, Zone.Text(Zone.Zone.NameKey, Host.Locale), Ui.Soft(S.Done, LeaveDecorateAsync));
            return;
        }

        var done = Engine.CompletedMainProjects(State);
        var gear = Ui.IconButton(Icons.Gear, S.Settings, ShowQuickSettingsAsync);
        View trailing = gear;
        if (_shape == ScreenShape.Wide)
        {
            trailing = new HorizontalStackLayout { Spacing = 8, Children = { Ui.IconButton(Icons.Split, S.SplitView, () => SplitAsync(SplitPreference.Split)), gear } };
        }

        _headerHost.Content = PageHeader(Zone.Text(Zone.Zone.NameKey, Host.Locale), string.Format(S.Culture, S.ProjectsComplete, done, Zone.Zone.CompletionProjectIds.Count), trailing);
    }

    private Grid PageHeader(string title, string subtitle, View trailing)
    {
        var header = Header(title, subtitle, trailing);
        header.Padding = 0;
        return header;
    }

    private void UpdateTools()
    {
        var ready = Engine.HasDeliverable(State);
        Grid Projects() => Ui.IconTextButton(null, S.Projects, () => ShowProjectsAsync(0), dot: ready, description: ready ? S.A11yProjectsReady : S.Projects);
        _boardTools.Content = Ui.Split(Projects(), Ui.IconTextButton(null, S.Collection, ShowCollectionAsync), Ui.IconTextButton(null, S.Storage, ShowStorageAsync));
        _worldTools.Content = Ui.Split(Projects(), Ui.IconTextButton(null, S.Themes, () => Nav.PushAsync(new ThemesPage(Zone.ZoneId))), Ui.IconTextButton(null, S.Decorate, EnterDecorateAsync));
    }

    private void UpdateTabs()
    {
        _tabs.IsVisible = !_decorating;
        if (_decorating)
        {
            return;
        }

        _tabs.Content = _shape == ScreenShape.Wide
            ? Ui.Split(
                Tab(null, S.MaximizeMerge, _split == SplitPreference.MaximizeMerge, () => SplitAsync(SplitPreference.MaximizeMerge)),
                Tab(null, S.SplitView, _split == SplitPreference.Split, () => SplitAsync(SplitPreference.Split)),
                Tab(null, S.MaximizeWorld, _split == SplitPreference.MaximizeWorld, () => SplitAsync(SplitPreference.MaximizeWorld)))
            : Ui.Split(
                Tab(Icons.Squares, S.Merge, _view == PlayView.Merge, () => ShowAsync(PlayView.Merge)),
                Tab(Icons.World, S.World, _view == PlayView.World, () => ShowAsync(PlayView.World)));

        static Grid Tab(string? icon, string text, bool on, Func<Task> action) =>
            Ui.IconTextButton(icon, text, action, primary: on, soft: !on, description: on ? string.Format(S.Culture, S.A11ySelected, text) : text);
    }

    private Task SplitAsync(SplitPreference split)
    {
        ShowSplit(split);
        return Task.CompletedTask;
    }

    private Task ShowAsync(PlayView view)
    {
        Show(view);
        return Task.CompletedTask;
    }

    private void UpdateBoard()
    {
        if (_selected is not null && State.Board.Find(_selected) is null)
        {
            _selected = null;
        }

        _board.Selected = _selected;
        _board.Hints = Host.Settings.MergeHints && _selected is not null ? [.. Engine.MergeTargets(State, _selected)] : [];
        var full = State.Board.FirstFree() is null;
        var tip = full ? null : TutorialCard();
        _boardNotice.Content = full ? FullNote() : tip;
        _boardNotice.IsVisible = ShowsBoard && _boardNotice.Content is not null;
        _boardPanel.IsVisible = ShowsBoard && !(IsSmall && tip is not null);
        _boardPanel.Content = Panel();
        _boardCanvas?.InvalidateSurface();
        UpdateAccess();
    }

    private Border FullNote()
    {
        var canStore = State.Storage.Free > 0;
        return Ui.Note(Engine.HasMerge(State) ? canStore ? S.BoardFullMergeStore : S.BoardFullMerge : canStore ? S.BoardFullStore : S.BoardFullRecycle, gold: true);
    }

    private Border Panel()
    {
        if (SelectedPlacement() is not { } placement)
        {
            var empty = Ui.Column(2, Ui.Heading(S.NothingSelected), Ui.Text(TapToMerge ? S.NothingSelectedTap : S.NothingSelectedDrag, 13.5, secondary: true));
            empty.VerticalOptions = LayoutOptions.Center;
            return new Border { StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 16 }, Padding = IsTiny ? 10 : 14, MinimumHeightRequest = IsTiny ? 88 : 118, Content = empty }
                .Themed(BackgroundColorProperty, Theme.Surface).Themed(Border.StrokeProperty, Theme.Outline);
        }

        View buttons;
        string name;
        string detail;
        string asset;
        if (placement.IsGenerator)
        {
            var generator = Zone.GeneratorsById[placement.GeneratorId!];
            (name, detail, asset) = (Name(generator), S.GeneratorUnlimited, generator.AssetId);
            buttons = Ui.Split(
                Host.Settings.OutputPreview ? Ui.Soft(S.Outputs, () => ShowOutputsAsync(generator)) : null,
                Ui.Primary(S.Generate, () => GenerateAsync(placement.InstanceId), State.Board.FirstFree() is not null));
        }
        else
        {
            var item = Zone.ItemsById[placement.ItemId!];
            (name, detail, asset) = (Name(item), string.Format(S.Culture, S.TierOnBoard, item.Tier, State.Board.Placements.Count(p => p.ItemId == item.Id)), item.AssetId);
            buttons = Ui.Split(
                Ui.Outline(S.Details, () => ShowDetailsAsync(item)),
                Ui.Outline(S.Store, () => RunAsync((e, s) => e.Store(s, placement.InstanceId)), State.Storage.Free > 0),
                Zone.Board.AllowRecycling ? Ui.Outline(S.Recycle, () => RecycleAsync(placement.InstanceId, item), item.Recyclable) : null);
        }

        if (IsTiny)
        {
            return Ui.Card(Ui.Column(4, Ui.Text($"{name} · {detail}", 13, bold: true), buttons), 8);
        }

        return Ui.Card(Ui.Column(8, Ui.Line(new ArtView(asset, 40), Ui.Column(0, Ui.Heading(name), Ui.Text(detail, 13.5, secondary: true))), buttons), 10);
    }

    private void Select(string? instanceId)
    {
        _selected = instanceId;
        UpdateBoard();
    }

    private void Lift(string instanceId)
    {
        Host.Feedback.Play(SoundKind.Pick);
        Select(instanceId);
    }

    /// <summary>A tap or key press on a cell: selects, generates, or finishes a merge or move that was started by a tap.</summary>
    private async Task ActAsync(Cell cell, bool tapToMerge)
    {
        var target = State.Board.At(cell.X, cell.Y);
        if (tapToMerge && SelectedPlacement() is { } selected && selected.InstanceId != target?.InstanceId
            && Engine.CheckDrop(State, selected.InstanceId, cell.X, cell.Y) == ActionFailure.None
            && (target is null || selected.ItemId is not null))
        {
            await DropAsync(selected.InstanceId, cell);
            return;
        }

        if (target is { IsGenerator: true })
        {
            Select(target.InstanceId);
            await GenerateAsync(target.InstanceId);
            return;
        }

        if (target is not null)
        {
            Host.Feedback.Play(SoundKind.Pick);
        }

        // With tap-to-merge a second tap puts the item down again.
        Select(tapToMerge && target?.InstanceId == _selected ? null : target?.InstanceId);
    }

    private Task GenerateAsync(string generatorInstanceId) => RunAsync((e, s) => e.Generate(s, generatorInstanceId));

    private async Task DropAsync(string instanceId, Cell cell)
    {
        if (State.Board.Find(instanceId) is not { } placement || (placement.X == cell.X && placement.Y == cell.Y))
        {
            return;
        }

        var failure = Engine.CheckDrop(State, instanceId, cell.X, cell.Y);
        if (failure != ActionFailure.None)
        {
            _board.Refuse(instanceId, SceneCanvas.Now);
            _boardCanvas?.InvalidateSurface();
            Explain(failure);
            return;
        }

        _dropped = instanceId;
        await RunAsync((e, s) => e.Drop(s, instanceId, cell.X, cell.Y));
        _dropped = null;
    }

    private async Task RecycleAsync(string instanceId, ItemDef item)
    {
        if (Host.Settings.ConfirmRecycling)
        {
            var content = Ui.Line(new ArtView(item.AssetId, 72), Ui.Column(2, Ui.Heading(Name(item)), Ui.Text(string.Format(S.Culture, S.Tier, item.Tier), secondary: true)));
            if (!await AskAsync(string.Format(S.Culture, S.RecycleTitle, Name(item)), S.RecycleText, S.KeepItem, S.Recycle, danger: true, content))
            {
                return;
            }
        }

        await RunAsync((e, s) => e.Recycle(s, instanceId));
    }

    /// <summary>Runs one saved action and explains why when it is not possible.</summary>
    private async Task<ActionResult?> RunAsync(Func<ZoneEngine, ZoneState, ActionResult> action)
    {
        var result = await _session.RunAsync(action);
        if (result is null)
        {
            await ShowSaveProblemAsync();
            return null;
        }

        if (!result.Success)
        {
            Explain(result.Failure);
            return null;
        }

        return result;
    }

    private void Explain(ActionFailure failure)
    {
        Host.Feedback.Play(SoundKind.Invalid);
        var message = failure switch
        {
            ActionFailure.BoardFull => S.FailBoardFull,
            ActionFailure.NoRecipe or ActionFailure.CellOccupied => S.FailNoRecipe,
            ActionFailure.InvalidCell => S.FailInvalidCell,
            ActionFailure.StorageFull => S.FailStorageFull,
            ActionFailure.StorageLocked => S.FailStorageLocked,
            ActionFailure.NothingToDeliver or ActionFailure.MissingItems => S.FailMissingItems,
            ActionFailure.OutsideArea => S.FailOutsideArea,
            ActionFailure.Occupied => S.FailOccupied,
            ActionFailure.TooMany => S.FailTooMany,
            ActionFailure.InvalidLayout => S.FailInvalidLayout,
            ActionFailure.InvalidName => S.FailInvalidName,
            ActionFailure.Unchanged => null,
            _ => S.FailOther,
        };
        if (message is not null)
        {
            Toast(message);
        }
    }

    private void OnChanged(object? sender, StateChangedEventArgs e)
    {
        var events = e.Result.Events;
        _board.State = _world.State = State;
        _board.PlayRemovals(events, e.Before, SceneCanvas.Now);
        _board.Play(events, SceneCanvas.Now, _dropped);
        PlaySound(events, e.Before);
        if (events.OfType<ItemsMerged>().FirstOrDefault() is { } merged)
        {
            _selected = merged.Result.InstanceId;
        }

        foreach (var style in events.OfType<StyleCompleted>())
        {
            _world.Appear(style.ProjectId, SceneCanvas.Now);
        }

        Announce(events);
        UpdateHeader();
        UpdateTools();
        UpdateBoard();
        UpdateWorld();
        RefreshSheets();
        AdvanceTutorial(events);
    }

    private static void PlaySound(IReadOnlyList<GameEvent> events, ZoneState before)
    {
        SoundKind? sound = null;
        foreach (var e in events)
        {
            sound = e switch
            {
                StyleCompleted or OrderCompleted or DecorationBuilt or ZoneCompleted => SoundKind.Complete,
                ItemDiscovered when sound is not SoundKind.Complete && before.Stat(Statistics.ItemsGenerated) > 0 => SoundKind.Discover,
                ItemsMerged when sound is null => SoundKind.Merge,
                ItemGenerated when sound is null => SoundKind.Generate,
                ItemMoved when sound is null => SoundKind.Move,
                ItemRemoved { Reason: RemovalReason.Delivered } when sound is null => SoundKind.Deliver,
                ItemRemoved { Reason: RemovalReason.Recycled } when sound is null => SoundKind.Recycle,
                ItemRemoved when sound is null => SoundKind.Move,
                _ => sound,
            };
        }

        if (sound is { } kind)
        {
            Host.Feedback.Play(kind);
        }
    }

    /// <summary>At most one short message per action, the most important one.</summary>
    private void Announce(IReadOnlyList<GameEvent> events)
    {
        if (events.OfType<ChallengeCompleted>().FirstOrDefault() is { } challenge)
        {
            Toast(string.Format(S.Culture, S.ToastChallenge, Zone.Text(Zone.ChallengesById[challenge.ChallengeId].NameKey, Host.Locale)));
        }
        else if (events.OfType<OrderCompleted>().FirstOrDefault() is { } order)
        {
            Toast(string.Format(S.Culture, S.ToastOrder, order.Points));
        }
        else if (events.OfType<ItemDiscovered>().LastOrDefault() is { } discovery && events.Any(e => e is ItemsMerged or ItemGenerated))
        {
            Toast(string.Format(S.Culture, S.ToastDiscovered, Name(Zone.ItemsById[discovery.ItemId])));
        }
        else if (PlatformAccess.NeedsButtons && events.OfType<ItemsMerged>().FirstOrDefault() is { } merged)
        {
            SemanticScreenReader.Default.Announce(string.Format(S.Culture, S.A11yMerged, Name(Zone.ItemsById[merged.Result.ItemId!])));
        }
    }

    private void OnSaveProblem(object? sender, EventArgs e) => UpdateAll();

    private async Task ShowSaveProblemAsync()
    {
        while (_session.HasSaveProblem)
        {
            if (!await AskAsync(S.SaveFailedTitle, S.SaveFailedText, S.StayHere, S.RetrySave))
            {
                return;
            }

            if (await _session.RetryAsync())
            {
                Toast(S.SaveRecovered);
                UpdateAll();
            }
        }
    }

    /// <summary>Arrow keys move the decoration being placed, the board cursor, or the camera.</summary>
    private void Step((int X, int Y) by)
    {
        if (_world.Ghost is { } ghost)
        {
            var size = _world.FootprintOf(ghost.DecorationId);
            MoveGhost(new Cell(Math.Clamp(ghost.X + by.X, 0, Zone.Layout.Width - size.Width), Math.Clamp(ghost.Y + by.Y, 0, Zone.Layout.Height - size.Height)));
        }
        else if (ShowsBoard)
        {
            var start = _board.Focus ?? (SelectedPlacement() is { } p ? new Cell(p.X, p.Y) : null);
            _board.Focus = start is null ? new Cell(0, 0) : new Cell(Math.Clamp(start.X + by.X, 0, State.Board.Width - 1), Math.Clamp(start.Y + by.Y, 0, State.Board.Height - 1));
            _boardCanvas?.InvalidateSurface();
        }
        else
        {
            _world.Camera.Pan(-by.X * 60, -by.Y * 60);
            CameraMoved();
        }
    }

    /// <summary>Places a real button on every cell and world object while assistive technology is active.</summary>
    private void UpdateAccess()
    {
        var active = PlatformAccess.NeedsButtons;
        _boardAccess.IsVisible = _worldAccess.IsVisible = active;
        if (!active)
        {
            return;
        }

        if (ShowsBoard && _boardCanvas is { Width: > 0 } canvas)
        {
            var layout = BoardLayout.Fit(canvas.Width, canvas.Height, State.Board.Width, State.Board.Height);
            var cells = new List<(Rect, string, Func<Task>)>();
            for (var y = 0; y < State.Board.Height; y++)
            {
                for (var x = 0; x < State.Board.Width; x++)
                {
                    var cell = new Cell(x, y);
                    var r = layout.CellRect(x, y);
                    cells.Add((new Rect(r.Left, r.Top, r.Width, r.Height), Describe(cell), () => ActAsync(cell, tapToMerge: true)));
                }
            }

            _boardAccess.Show(cells);
        }

        if (ShowsWorld && _worldCanvas is { Width: > 0 })
        {
            _worldAccess.Show([.. _world.Targets().Where(t => !_decorating || t.Hit.Kind == WorldHitKind.Decoration)
                .Select(t => (new Rect(t.Center.X - 24, t.Center.Y - 24, 48, 48), Describe(t.Hit), (Func<Task>)(() => OpenAsync(t.Hit))))]);
        }
    }

    private string Describe(Cell cell)
    {
        var place = string.Format(S.Culture, S.A11yCell, cell.Y + 1, cell.X + 1);
        if (!State.Board.IsOpen(cell.X, cell.Y))
        {
            return $"{S.A11yBlocked}, {place}";
        }

        if (State.Board.At(cell.X, cell.Y) is not { } placement)
        {
            return $"{S.A11yEmpty}, {place}";
        }

        var text = placement.IsGenerator
            ? $"{Name(Zone.GeneratorsById[placement.GeneratorId!])}, {S.GeneratorUnlimited}, {place}"
            : $"{Name(Zone.ItemsById[placement.ItemId!])}, {string.Format(S.Culture, S.Tier, Zone.ItemsById[placement.ItemId!].Tier)}, {place}";
        return placement.InstanceId == _selected ? string.Format(S.Culture, S.A11ySelected, text) : _board.Hints.Contains(placement.InstanceId) ? $"{text}, {S.A11yCanMerge}" : text;
    }

    private string Describe(WorldHit hit) => hit.Kind switch
    {
        WorldHitKind.Site => string.Format(S.Culture, S.A11ySite, Name(Zone.ProjectsById[hit.Id])),
        WorldHitKind.Structure => Name(Zone.DecorationsById[State.World.FixedSlots[Zone.ProjectsById[hit.Id].SlotId]]),
        _ => Name(Zone.DecorationsById[State.OwnedDecorations.First(o => o.InstanceId == hit.Id).DecorationId]),
    };
}
