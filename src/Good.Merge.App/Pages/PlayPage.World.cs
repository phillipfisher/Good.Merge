using Good.Merge.App.Controls;
using Good.Merge.App.Infrastructure;
using Good.Merge.App.Services;
using Good.Merge.Client;
using Good.Merge.Engine;
using Good.Merge.Rendering;
using Microsoft.Maui.Controls.Shapes;
using SkiaSharp;

namespace Good.Merge.App.Pages;

/// <summary>The world pane and Decorate mode.</summary>
public sealed partial class PlayPage
{
    private bool _decorating;
    private bool _recoveryShown;
    private int _drawerFilter;

    private Border WorldArea()
    {
        _worldHint = Ui.Text(string.Empty, 13, secondary: true);
        var hint = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            Padding = new Thickness(10, 7),
            Margin = new Thickness(10),
            HorizontalOptions = LayoutOptions.Start,
            VerticalOptions = LayoutOptions.End,
            InputTransparent = true,
            Content = _worldHint,
        }.Themed(BackgroundColorProperty, Theme.Surface);
        var reset = Ui.IconButton(Icons.Home, S.ResetCamera, () =>
        {
            ResetCamera();
            return Task.CompletedTask;
        });
        reset.HorizontalOptions = LayoutOptions.End;
        reset.VerticalOptions = LayoutOptions.Start;
        reset.Margin = new Thickness(10);
        return new Border
        {
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 22 },
            Content = new Grid { Children = { _worldCanvas!, _worldAccess, hint, reset } },
        }.Themed(BackgroundColorProperty, Theme.World).Themed(Border.StrokeProperty, Theme.Outline);
    }

    private void UpdateWorld()
    {
        _world.ShowAreas = _decorating;
        _world.ShowSites = !_decorating;
        if (_decorating && _world.Selected is { } id && State.World.Placed.All(p => p.InstanceId != id))
        {
            _world.Selected = null;
        }

        View? panel = null;
        var hint = DeviceInfo.Current.Idiom == DeviceIdiom.Desktop ? S.WorldHintDesktop : S.WorldHintTouch;
        if (_decorating)
        {
            if (_world.Ghost is { } ghost)
            {
                var failure = Engine.CheckPlacement(State, ghost.InstanceId, ghost.X, ghost.Y, ghost.MirrorX);
                hint = failure == ActionFailure.None ? S.PlacementHintValid : S.PlacementHintInvalid;
                panel = PlacementPanel(ghost, failure);
            }
            else if (_world.Selected is { } selected)
            {
                hint = S.DecorateHint;
                panel = SelectedPanel(selected);
            }
            else
            {
                hint = S.DecorateHint;
                panel = Drawer();
            }
        }
        else if (ShowsBoth)
        {
            panel = Ui.Split(Ui.Outline(S.MaximizeWorld, () => SplitAsync(SplitPreference.MaximizeWorld)), Ui.Primary(S.Decorate, EnterDecorateAsync));
        }

        _worldPanel.Content = panel;
        _worldPanel.IsVisible = ShowsWorld && panel is not null;
        _worldHint?.Text = hint;
        ((View?)_worldHint?.Parent)?.IsVisible = !(IsTiny && _decorating);
        _worldCanvas?.InvalidateSurface();
        UpdateAccess();
    }

    private void CameraMoved()
    {
        _worldCanvas?.InvalidateSurface();
        UpdateAccess();
    }

    private void ResetCamera()
    {
        _world.Camera.Reset();
        CameraMoved();
    }

    private Task TapWorldAsync(SKPoint point)
    {
        if (_world.Ghost is { } ghost)
        {
            MoveGhost(_world.Snap(point.X, point.Y, _world.FootprintOf(ghost.DecorationId)));
            return Task.CompletedTask;
        }

        return OpenAsync(_world.Pick(point.X, point.Y, decorationsOnly: _decorating));
    }

    private async Task OpenAsync(WorldHit hit)
    {
        if (_decorating)
        {
            _world.Selected = hit.Kind == WorldHitKind.Decoration ? hit.Id : null;
            if (hit.Kind == WorldHitKind.Decoration)
            {
                Host.Feedback.Play(SoundKind.Pick);
            }

            UpdateWorld();
            return;
        }

        switch (hit.Kind)
        {
            case WorldHitKind.Site:
                await ShowStylesAsync(Zone.ProjectsById[hit.Id]);
                break;
            case WorldHitKind.Structure:
                _world.Selected = hit.Id;
                _worldCanvas?.InvalidateSurface();
                await ShowStructureAsync(Zone.ProjectsById[hit.Id]);
                _world.Selected = null;
                _worldCanvas?.InvalidateSurface();
                break;
            case WorldHitKind.Decoration:
                Toast(S.DecorationTapHint);
                break;
        }
    }

    private Task EnterDecorateAsync()
    {
        _decorating = true;
        _view = PlayView.World;
        _world.Selected = null;
        Rebuild();
        return Task.CompletedTask;
    }

    private async Task LeaveDecorateAsync()
    {
        if (_world.Ghost is not null)
        {
            if (!await AskAsync(S.DiscardTitle, S.DiscardText, S.KeepEditing, S.DiscardPreview))
            {
                return;
            }

            _world.Ghost = null;
        }

        _decorating = false;
        _world.Selected = null;
        Rebuild();
    }

    private Border Drawer()
    {
        var header = Ui.Line(null, Ui.Heading(S.Decorations), Ui.Soft(S.Layouts, ShowLayoutsAsync));
        var tabs = Ui.Segments([S.FilterAll, S.FilterOwned, S.FilterBuildable], _drawerFilter, i =>
        {
            _drawerFilter = i;
            UpdateWorld();
        });
        var tiles = new List<View>();
        foreach (var decoration in Zone.Decorations.Where(d => d.IsMovable))
        {
            var free = FreeInstances(decoration.Id);
            var available = Engine.IsDecorationAvailable(State, decoration);
            var buildable = available && Engine.Requirements(State, decoration.Requirements).All(r => r.IsCovered);
            if ((_drawerFilter == 1 && free.Count == 0) || (_drawerFilter == 2 && !buildable))
            {
                continue;
            }

            var status = free.Count > 0 ? string.Format(S.Culture, S.OwnedCount, free.Count) : available ? S.Build : S.Locked;
            var tile = Ui.Card(Ui.Column(2, new ArtView(decoration.AssetId, 54), Ui.Text(Name(decoration), 12.5, bold: true, align: TextAlignment.Center), Ui.Text(status, 12, secondary: true, align: TextAlignment.Center)), 8, 13);
            tiles.Add(Ui.Tappable(tile, $"{Name(decoration)}, {status}", () => free.Count > 0 ? OwnedAsync(decoration, free) : ShowBuildAsync(decoration), 13));
        }

        View body = tiles.Count == 0
            ? Ui.Text(_drawerFilter == 1 ? S.NoOwnedDecorations : S.NoBuildableDecorations, 14, secondary: true, align: TextAlignment.Center)
            : Ui.Tiles(tiles, Width > 700 || _shape == ScreenShape.Side ? (_shape == ScreenShape.Side ? 3 : 8) : 3);
        var scroll = _shape == ScreenShape.Side ? body : new ScrollView { Content = body, HeightRequest = Math.Clamp(Height * 0.25, 118, 240) };
        return Ui.Card(Ui.Column(8, header, tabs, scroll), 10);
    }

    private List<string> FreeInstances(string decorationId)
    {
        var placed = State.World.Placed.Select(p => p.InstanceId).ToHashSet();
        return [.. State.OwnedDecorations.Where(o => o.DecorationId == decorationId && !placed.Contains(o.InstanceId)).Select(o => o.InstanceId)];
    }

    /// <summary>Owned decorations can be placed at once; another one can be built from the same tile.</summary>
    private async Task OwnedAsync(DecorationDef decoration, List<string> free)
    {
        if (!Engine.IsDecorationAvailable(State, decoration) || !Engine.Requirements(State, decoration.Requirements).All(r => r.IsCovered))
        {
            StartPlacing(free[0], decoration, null);
            return;
        }

        var choice = await ShowAsync(new Sheet(Name(decoration), _ => Ui.Line(new ArtView(decoration.AssetId, 80), Ui.Text(string.Format(S.Culture, S.OwnedCount, free.Count), secondary: true)), s => Ui.Split(Ui.Outline(S.BuildAnother, () => s.CloseAsync("build")), Ui.Primary(S.Place, () => s.CloseAsync("place")))));
        if (choice == "place")
        {
            StartPlacing(free[0], decoration, null);
        }
        else if (choice == "build")
        {
            await ShowBuildAsync(decoration);
        }
    }

    private void StartPlacing(string instanceId, DecorationDef decoration, PlacedDecoration? current)
    {
        var size = decoration.Footprint!;
        Cell start;
        if (current is not null)
        {
            start = new Cell(current.X, current.Y);
        }
        else
        {
            // The free spot closest to what the player is looking at.
            var middle = _worldCanvas is { Width: > 0 } canvas ? _world.Snap(canvas.Width / 2, canvas.Height / 2, size) : new Cell(0, 0);
            start = Enumerable.Range(0, Zone.Layout.Width).SelectMany(x => Enumerable.Range(0, Zone.Layout.Height).Select(y => new Cell(x, y)))
                .OrderBy(c => Math.Pow(c.X - middle.X, 2) + Math.Pow(c.Y - middle.Y, 2))
                .FirstOrDefault(c => Engine.CheckPlacement(State, instanceId, c.X, c.Y) == ActionFailure.None) ?? middle;
        }

        _world.Ghost = new PlacementGhost(instanceId, decoration.Id, start.X, start.Y, current?.MirrorX ?? false, true);
        MoveGhost(start);
        _world.Camera.Reveal(_world.Center(new CellRect(start.X, start.Y, size.Width, size.Height)));
        Host.Feedback.Play(SoundKind.Pick);
        CameraMoved();
    }

    private void MoveGhost(Cell cell)
    {
        if (_world.Ghost is { } ghost)
        {
            _world.Ghost = ghost with { X = cell.X, Y = cell.Y, IsValid = Engine.CheckPlacement(State, ghost.InstanceId, cell.X, cell.Y, ghost.MirrorX) == ActionFailure.None };
            UpdateWorld();
        }
    }

    private void FlipGhost()
    {
        if (_world.Ghost is { } ghost && Zone.DecorationsById[ghost.DecorationId].AllowMirror)
        {
            _world.Ghost = ghost with { MirrorX = !ghost.MirrorX };
            UpdateWorld();
        }
    }

    private void CancelPlacement()
    {
        _world.Ghost = null;
        UpdateWorld();
    }

    private async Task ConfirmPlacementAsync()
    {
        if (_world.Ghost is not { IsValid: true } ghost)
        {
            Host.Feedback.Play(SoundKind.Invalid);
            return;
        }

        if (await RunAsync((e, s) => e.Place(s, ghost.InstanceId, ghost.X, ghost.Y, ghost.MirrorX)) is not null)
        {
            _world.Ghost = null;
            _world.Selected = null;
            Host.Feedback.Play(SoundKind.Place);
            SemanticScreenReader.Default.Announce(S.A11yPlaced);
            UpdateWorld();
        }
    }

    private Border PlacementPanel(PlacementGhost ghost, ActionFailure failure)
    {
        var decoration = Zone.DecorationsById[ghost.DecorationId];
        var status = failure switch
        {
            ActionFailure.None => S.PlacementFits,
            ActionFailure.Occupied => S.PlacementOccupied,
            _ => S.PlacementOutside,
        };
        var note = Ui.Line(new IconView(failure == ActionFailure.None ? Icons.Check : Icons.Close, 18).Themed(IconView.ColorProperty, failure == ActionFailure.None ? Theme.Accent : Theme.DangerText), Ui.Text(status, 14, bold: true), null, 8);
        note.Padding = new Thickness(10, 8);
        var box = Ui.Card(note, 0, 12).Themed(BackgroundColorProperty, Theme.Soft);
        SemanticProperties.SetDescription(box, status);
        View? arrows = null;
        if (PlatformAccess.NeedsButtons || Host.Settings.TapToMerge)
        {
            arrows = Ui.Split(Arrow(S.MoveLeft, -1, 0), Arrow(S.MoveUp, 0, -1), Arrow(S.MoveDown, 0, 1), Arrow(S.MoveRight, 1, 0));
        }

        return Ui.Card(Ui.Column(
            8,
            Ui.Line(new ArtView(decoration.AssetId, 46), Ui.Column(0, Ui.Heading(Name(decoration)), Ui.Text(S.PlacementText, 13.5, secondary: true))),
            box,
            arrows,
            Ui.Split(
                decoration.AllowMirror ? Ui.Outline(S.Flip, () =>
                {
                    FlipGhost();
                    return Task.CompletedTask;
                }) : null,
                Ui.Outline(S.Cancel, () =>
                {
                    CancelPlacement();
                    return Task.CompletedTask;
                }),
                Ui.Primary(S.Confirm, ConfirmPlacementAsync, failure == ActionFailure.None))), 10);

        Button Arrow(string text, int x, int y) => Ui.Outline(text, () =>
        {
            Step((x, y));
            return Task.CompletedTask;
        });
    }

    private Border SelectedPanel(string instanceId)
    {
        var decoration = Zone.DecorationsById[State.OwnedDecorations.First(o => o.InstanceId == instanceId).DecorationId];
        return Ui.Card(Ui.Column(
            8,
            Ui.Line(new ArtView(decoration.AssetId, 46), Ui.Column(0, Ui.Heading(Name(decoration)), Ui.Text(S.PlacedDecoration, 13.5, secondary: true))),
            Ui.Split(
                Ui.Primary(S.Move, () =>
                {
                    StartPlacing(instanceId, decoration, State.World.Placed.First(p => p.InstanceId == instanceId));
                    return Task.CompletedTask;
                }),
                Ui.Soft(S.Store, () => PutAwayAsync(instanceId, decoration)),
                Ui.Outline(S.Close, () =>
                {
                    _world.Selected = null;
                    UpdateWorld();
                    return Task.CompletedTask;
                }))), 10);
    }

    private async Task PutAwayAsync(string instanceId, DecorationDef decoration)
    {
        var content = Ui.Line(new ArtView(decoration.AssetId, 72), Ui.Heading(Name(decoration)));
        if (await AskAsync(string.Format(S.Culture, S.StoreTitle, Name(decoration)), S.StoreText, S.KeepPlaced, S.Store, content: content)
            && await RunAsync((e, s) => e.PutAway(s, instanceId)) is not null)
        {
            _world.Selected = null;
            Host.Feedback.Play(SoundKind.Move);
            UpdateWorld();
        }
    }
}
