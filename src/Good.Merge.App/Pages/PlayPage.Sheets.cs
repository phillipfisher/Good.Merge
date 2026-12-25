using System.Globalization;
using Good.Merge.App.Controls;
using Good.Merge.App.Infrastructure;
using Good.Merge.App.Services;
using Good.Merge.Client;
using Good.Merge.Engine;
using Good.Merge.Rendering;
using SkiaSharp;

namespace Good.Merge.App.Pages;

/// <summary>The sheets above the game. All of them read the current state when they are refreshed after an action.</summary>
public sealed partial class PlayPage
{
    // ---- Projects ----
    private async Task ShowProjectsAsync(int tab)
    {
        var chosen = tab;
        await ShowAsync(new Sheet(
            S.Projects,
            sheet => Ui.Column(
                12,
                Ui.Segments([S.Construction, S.Orders, S.Mastery], chosen, i =>
                {
                    chosen = i;
                    sheet.Refresh();
                }),
                chosen switch { 0 => ConstructionTab(), 1 => OrdersTab(), _ => MasteryTab() }),
            sheet => Ui.Primary(S.Done, () => sheet.CloseAsync())));
    }

    private VerticalStackLayout ConstructionTab()
    {
        var column = Ui.Column(10);
        var open = Zone.Projects.Where(p => State.UnlockedProjects.Contains(p.Id) && !State.CompletedProjects.Contains(p.Id)).ToList();
        foreach (var project in open)
        {
            var active = State.ActiveConstruction?.ProjectId == project.Id ? State.ActiveConstruction.DecorationId : null;
            var ready = active is null ? project.Decorations.Any(CanDeliver) : CanDeliver(active);
            var shown = Zone.DecorationsById[active ?? project.Decorations[0]];
            column.Add(Ui.Card(Ui.Column(
                10,
                Ui.Line(
                    new ArtView(shown.AssetId, 76),
                    Ui.Column(4, Ui.Heading(Name(project)), Ui.Text(active is null ? S.ChooseStyleText : Name(shown), 14, secondary: true), ready ? Chip(S.ReadyToDeliver, ChipStyle.Gold) : null)),
                active is null
                    ? Ui.Primary(S.ChooseStyle, () => ShowStylesAsync(project))
                    : Ui.Split(Ui.Outline(S.ChangeStyle, () => ShowStylesAsync(project)), Ui.Primary(S.ViewRequirements, () => ShowRequirementsAsync(shown))))));
        }

        if (open.Count == 0)
        {
            column.Add(Ui.Note(Engine.IsZoneComplete(State) ? S.AllProjectsDone : S.NoOpenProjects));
        }

        var locked = Zone.Projects.Where(p => !State.UnlockedProjects.Contains(p.Id)).ToList();
        if (locked.Count > 0)
        {
            column.Add(Ui.Heading(S.LaterProjects, 15));
            column.Add(Ui.Rows([.. locked.Select(p => Ui.Row(Icons.Lock, Name(p), string.Format(S.Culture, S.AfterProjects, string.Join(", ", p.Prerequisites.Where(id => !State.CompletedProjects.Contains(id)).Select(id => Name(Zone.ProjectsById[id]))))))]));
        }

        var completed = Zone.Projects.Where(p => State.CompletedProjects.Contains(p.Id)).ToList();
        if (completed.Count > 0)
        {
            column.Add(Ui.Heading(S.CompletedProjects, 15));
            column.Add(Ui.Rows([.. completed.Select(p =>
            {
                var current = Zone.DecorationsById[State.World.FixedSlots[p.SlotId]];
                var line = Ui.Line(new ArtView(current.AssetId, 48), Ui.Column(1, Ui.Text(Name(current), bold: true), Ui.Text(string.Format(S.Culture, S.StylesOwned, p.Decorations.Count(State.OwnedPermanentStyles.Contains), p.Decorations.Count), 13, secondary: true)), p.RenovationAllowed ? Ui.Text(S.Renovate, 14, bold: true).Themed(Label.TextColorProperty, Theme.Accent) : null);
                line.Padding = new Thickness(12, 8);
                return p.RenovationAllowed ? Ui.Tappable(line, $"{Name(current)}, {S.Renovate}", () => ShowStylesAsync(p), 12) : line;
            })]));
        }

        return column;
    }

    private VerticalStackLayout OrdersTab()
    {
        var column = Ui.Column(10);
        if (State.ActiveOrder is not { } active)
        {
            column.Add(Ui.Empty(Icons.Star, S.NoOrdersTitle, S.NoOrdersText));
            return column;
        }

        var order = Zone.OrdersById[active.OrderId];
        var needs = Engine.Requirements(State, order.Requirements);
        var points = order.RewardIds.SelectMany(id => Zone.RewardsById[id].Actions).Where(a => a.Type == "awardPoints").Sum(a => a.Quantity);
        column.Add(Ui.Card(Ui.Column(
            10,
            Ui.Column(2, Ui.Heading(Zone.Text(order.NameKey, Host.Locale)), Ui.Text(order.Repeatable ? S.OrderRepeatable : S.OrderOnce, 13.5, secondary: true)),
            RequirementRows(needs),
            points > 0 ? Ui.Line(null, Ui.Text(S.Reward, bold: true), Chip(string.Format(S.Culture, S.LifetimePoints, points), ChipStyle.Gold)) : null,
            Ui.Split(
                Ui.Outline(S.SkipOrder, () => RunAsync((e, s) => e.SkipOrder(s))),
                Ui.Primary(S.DeliverOrder, () => RunAsync((e, s) => e.DeliverOrder(s)), needs.All(n => n.IsCovered))))));
        column.Add(Ui.Note(S.OrdersOptional));
        var stats = string.Format(S.Culture, S.OrderStats, State.Stat(Statistics.OrdersCompleted), State.Stat(Statistics.PointsEarned));
        column.Add(Ui.Text(stats, 13.5, secondary: true, align: TextAlignment.Center));
        return column;
    }

    private VerticalStackLayout MasteryTab()
    {
        var rows = Zone.Challenges.Select(c =>
        {
            var target = c.Condition.Target;
            var done = State.CompletedChallenges.Contains(c.Id);
            var progress = done ? target : Math.Min(target, ZoneEngine.ChallengeProgress(State, c));
            var text = string.Format(S.Culture, done ? S.ChallengeDone : S.ChallengeProgress, progress, target);
            var row = Ui.Column(4, Ui.Text(Zone.Text(c.NameKey, Host.Locale), 14.5, bold: true), Ui.Progress(progress, target, text));
            row.Padding = new Thickness(12, 9);
            return (View)row;
        }).ToArray();
        return Ui.Column(10, Ui.Line(null, Ui.Heading(S.MasteryChallenges, 16), Ui.Chip($"{State.CompletedChallenges.Count} / {Zone.Challenges.Count}")), Ui.Rows(rows), Ui.Text(S.MasteryText, 13.5, secondary: true));
    }

    // ---- Construction ----
    private bool CanDeliver(string styleId) =>
        Engine.StatusOf(State, styleId) is StyleStatus.NotBuilt or StyleStatus.InProgress && Engine.StyleRequirements(State, styleId).Any(r => !r.IsComplete && r.Available > 0);

    private async Task ShowStylesAsync(ProjectDef project)
    {
        var built = State.CompletedProjects.Contains(project.Id);
        var chosen = project.Decorations.FirstOrDefault(d => State.ActiveConstruction?.DecorationId == d)
            ?? (built ? State.World.FixedSlots[project.SlotId] : project.Decorations[0]);
        await ShowAsync(new Sheet(
            built ? S.RenovateTitle : Name(project),
            sheet => Ui.Column(
                10,
                Ui.Text(built ? S.RenovateText : S.ChooseStyleHint, 14, secondary: true),
                Ui.Column(8, [.. project.Decorations.Select(id => StyleCard(Zone.DecorationsById[id], id == chosen, () =>
                {
                    chosen = id;
                    sheet.Refresh();
                    return Task.CompletedTask;
                }))])),
            sheet =>
            {
                var style = Zone.DecorationsById[chosen];
                var action = Engine.StatusOf(State, chosen) switch
                {
                    StyleStatus.Current => Ui.Primary(S.CurrentStyle, () => Task.CompletedTask, enabled: false),
                    StyleStatus.Owned => Ui.Primary(S.UseStyle, () => ApplyStyleAsync(style)),
                    StyleStatus.Locked => Ui.Primary(S.Locked, () => Task.CompletedTask, enabled: false),
                    _ => Ui.Primary(S.ViewRequirements, () => ShowRequirementsAsync(style)),
                };
                return Ui.Split(Ui.Outline(S.Close, () => sheet.CloseAsync()), action);
            }));
    }

    private Grid StyleCard(DecorationDef style, bool chosen, Func<Task> choose)
    {
        var status = Engine.StatusOf(State, style.Id);
        var label = status switch
        {
            StyleStatus.Current => S.StatusCurrent,
            StyleStatus.Owned => S.StatusOwned,
            StyleStatus.InProgress => S.StatusInProgress,
            StyleStatus.Locked => S.Locked,
            _ => S.StatusNotBuilt,
        };
        var needs = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, Direction = Microsoft.Maui.Layouts.FlexDirection.Row };
        if (status is not (StyleStatus.Current or StyleStatus.Owned))
        {
            foreach (var need in Engine.StyleRequirements(State, style.Id))
            {
                var chip = Ui.Chip($"{NameOf(need.Requirement)} {need.Delivered}/{need.Requirement.Quantity}", ChipStyle.Plain);
                needs.Add(new ContentView { Content = chip, Padding = new Thickness(0, 4, 4, 0) });
            }
        }

        var card = Ui.Card(Ui.Line(new ArtView(style.AssetId, 84), Ui.Column(3, Ui.Heading(Name(style), 16), Chip(label, status is StyleStatus.InProgress ? ChipStyle.Gold : ChipStyle.Soft), needs)), 10);
        if (chosen)
        {
            card.StrokeThickness = 3;
            card.Themed(Microsoft.Maui.Controls.Border.StrokeProperty, Theme.Accent);
        }

        var text = $"{Name(style)}, {label}";
        return Ui.Tappable(card, chosen ? string.Format(S.Culture, S.A11ySelected, text) : text, choose);
    }

    private async Task ApplyStyleAsync(DecorationDef style)
    {
        if (await RunAsync((e, s) => e.ApplyStyle(s, style.Id)) is null)
        {
            return;
        }

        CloseSheets();
        Host.Feedback.Play(SoundKind.Place);
        ShowInWorld(Zone.ProjectByStyle[style.Id]);
        Toast(string.Format(S.Culture, S.StyleApplied, Name(style)));
    }

    private async Task ShowRequirementsAsync(DecorationDef style)
    {
        if (State.ActiveConstruction?.DecorationId != style.Id && await RunAsync((e, s) => e.SelectConstruction(s, style.Id)) is null)
        {
            return;
        }

        await ShowAsync(new Sheet(
            Name(style),
            _ =>
            {
                var needs = Engine.StyleRequirements(State, style.Id);
                var ready = Ready(needs);
                var renovation = State.CompletedProjects.Contains(Zone.ProjectByStyle[style.Id].Id);
                return Ui.Column(
                    12,
                    Ui.Card(Ui.Line(new ArtView(style.AssetId, 84), Ui.Column(6, Ui.Heading(Name(Zone.ProjectByStyle[style.Id])), Ui.Progress(needs.Sum(n => n.Delivered), needs.Sum(n => n.Requirement.Quantity)), Ui.Text(string.Format(S.Culture, S.DeliveredProgress, needs.Sum(n => n.Delivered), needs.Sum(n => n.Requirement.Quantity)), 13.5, secondary: true)))),
                    Ui.Heading(S.RequiredItems, 16),
                    Ui.Card(RequirementRows(needs), 12),
                    Ui.Note(ready == 0 ? S.NothingReady : ready == 1 ? S.OneItemReady : string.Format(S.Culture, S.ItemsReady, ready), gold: ready > 0),
                    renovation ? Ui.Text(S.RenovationKeeps, 13.5, secondary: true) : null);
            },
            sheet => Ui.Split(Ui.Outline(S.Close, () => sheet.CloseAsync()), Ui.Primary(S.DeliverItems, () => DeliverAsync(style), Ready(Engine.StyleRequirements(State, style.Id)) > 0))));

        static int Ready(IReadOnlyList<RequirementStatus> needs) => needs.Sum(n => Math.Min(n.Available, n.Requirement.Quantity - n.Delivered));
    }

    private async Task DeliverAsync(DecorationDef style)
    {
        var result = await RunAsync((e, s) => e.Deliver(s, style.Id));
        if (result?.Events.OfType<StyleCompleted>().FirstOrDefault() is null)
        {
            return;
        }

        CloseSheets();
        ShowInWorld(Zone.ProjectByStyle[style.Id]);
        var completed = result.Events.OfType<ProjectCompleted>().FirstOrDefault();
        var finished = result.Events.OfType<ZoneCompleted>().Any();
        if (!Host.Settings.Celebrations)
        {
            Toast(finished ? S.ZoneCompleteTitle : string.Format(S.Culture, S.StyleBuilt, Name(style)));
            return;
        }

        await ShowAsync(new Sheet(completed is null ? S.RenovationComplete : S.ProjectComplete, _ => Festive(Ui.Column(
            12,
            new ArtView(style.AssetId, 190),
            Ui.Heading(string.Format(S.Culture, S.StyleBuilt, Name(style)), 21, TextAlignment.Center),
            completed is null ? null : Center(Ui.Chip(ProgressText(), ChipStyle.Gold)),
            completed is null ? null : UnlockCard(completed))), s => Ui.Primary(S.Continue, () => s.CloseAsync())));
        if (finished)
        {
            await ShowZoneCompleteAsync();
        }
    }

    private async Task ShowZoneCompleteAsync()
    {
        var scene = new WorldScene(Zone) { State = State, Images = Host.Images, Palette = Theme.Palette, ShowSites = false, ReduceMotion = true };
        var result = await ShowAsync(new Sheet(S.ZoneCompleteTitle, _ => Festive(Ui.Column(
            12,
            new WorldCanvas(scene, interactive: false) { HeightRequest = 210 },
            Ui.Heading(string.Format(S.Culture, S.ZoneCompleteHeading, Zone.Text(Zone.Zone.NameKey, Host.Locale)), 21, TextAlignment.Center),
            Center(Ui.Chip(ProgressText(), ChipStyle.Gold)),
            Ui.Text(S.ZoneCompleteText, secondary: true))), s => Ui.Split(Ui.Outline(S.ExploreZones, () => s.CloseAsync("zones")), Ui.Primary(S.KeepPlaying, () => s.CloseAsync()))));
        if (result is not null)
        {
            await Nav.PushAsync(new ZonesPage());
        }
    }

    private string ProgressText() => string.Format(S.Culture, S.ProjectsComplete, Engine.CompletedMainProjects(State), Zone.Zone.CompletionProjectIds.Count);

    private Border UnlockCard(ProjectCompleted completed)
    {
        var rows = new List<View?>();
        foreach (var reward in completed.Rewards)
        {
            if (Describe(reward) is var (asset, text))
            {
                rows.Add(Row(asset is null ? new IconView(Icons.Star, 28) : new ArtView(asset, 40), text, null));
            }
        }

        if (Engine.NextProject(State) is { } next)
        {
            rows.Add(Row(new ArtView(Zone.DecorationsById[next.Decorations[0]].AssetId, 40), Name(next), S.NextProject));
        }

        if (rows.Count == 0)
        {
            rows.Add(Row(new IconView(Icons.Star, 28), S.AllProjectsDone, null));
        }

        return Ui.Rows([.. rows]);

        static View Row(View picture, string text, string? above)
        {
            var line = Ui.Line(picture, Ui.Column(0, above is null ? null : Ui.Text(above, 13, secondary: true), Ui.Text(text, bold: true)));
            line.Padding = new Thickness(12, 8);
            return line;
        }
    }

    /// <summary>A reward in words, or null for rewards that show themselves, such as the next project.</summary>
    private (string? Asset, string Text)? Describe(RewardAction reward) => reward.Type switch
    {
        "unlockGenerator" => (Zone.GeneratorsById[reward.GeneratorId!].AssetId, string.Format(S.Culture, S.RewardNew, Name(Zone.GeneratorsById[reward.GeneratorId!]))),
        "unlockDecoration" => (Zone.DecorationsById[reward.DecorationId!].AssetId, string.Format(S.Culture, S.RewardNew, Name(Zone.DecorationsById[reward.DecorationId!]))),
        "unlockRecipe" => (Zone.ItemsById[Zone.RecipesById[reward.RecipeId!].Outputs[0].ItemId].AssetId, string.Format(S.Culture, S.RewardRecipe, Name(Zone.ItemsById[Zone.RecipesById[reward.RecipeId!].Outputs[0].ItemId]))),
        "grantItem" => (Zone.ItemsById[reward.ItemId!].AssetId, $"{Name(Zone.ItemsById[reward.ItemId!])} × {reward.Quantity}"),
        "grantDecoration" => (Zone.DecorationsById[reward.DecorationId!].AssetId, Name(Zone.DecorationsById[reward.DecorationId!])),
        "addStorageSlots" => (null, string.Format(S.Culture, S.RewardStorage, reward.Quantity)),
        "awardPoints" => (null, string.Format(S.Culture, S.LifetimePoints, reward.Quantity)),
        "expandBoard" or "unblockCells" => (null, S.RewardBoard),
        _ => null,
    };

    private void ShowInWorld(ProjectDef project)
    {
        if (!ShowsBoth)
        {
            Show(PlayView.World);
        }

        _world.Camera.Reveal(_world.Center(Zone.SlotsById[project.SlotId].Rect));
        CameraMoved();
    }

    private async Task ShowStructureAsync(ProjectDef project)
    {
        await ShowAsync(new Sheet(
            string.Empty,
            _ =>
            {
                var style = Zone.DecorationsById[State.World.FixedSlots[project.SlotId]];
                return Ui.Column(12, new ArtView(style.AssetId, 170), Center(Ui.Chip(S.StatusCurrent)),
                    Ui.Text(string.Format(S.Culture, S.StylesOwned, project.Decorations.Count(State.OwnedPermanentStyles.Contains), project.Decorations.Count), secondary: true, align: TextAlignment.Center));
            },
            s => Ui.Split(Ui.Outline(S.Close, () => s.CloseAsync()), project.RenovationAllowed ? Ui.Primary(S.Renovate, () => ShowStylesAsync(project)) : null))
        {
            Refreshing = s => s.Title = Name(Zone.DecorationsById[State.World.FixedSlots[project.SlotId]]),
        });
    }

    private VerticalStackLayout RequirementRows(IReadOnlyList<RequirementStatus> needs)
    {
        var column = Ui.Column(8);
        foreach (var need in needs)
        {
            var example = Zone.Matching(need.Requirement).OrderByDescending(i => State.DiscoveredItems.Contains(i.Id)).First();
            var left = Math.Max(0, need.Requirement.Quantity - need.Delivered);
            var status = need.IsComplete ? S.RequirementDone : string.Format(S.Culture, S.RequirementStatus, Math.Min(need.Available, left), need.Delivered);
            column.Add(Ui.Line(
                new ArtView(example.AssetId, 44),
                Ui.Column(0, Ui.Text(NameOf(need.Requirement), bold: true), Ui.Text(status, 13, secondary: true)),
                need.IsComplete ? new IconView(Icons.CheckCircle, 24) : Ui.Text($"{need.Delivered}/{need.Requirement.Quantity}", bold: true)));
        }

        return column;
    }

    /// <summary>An item's name, or "Any …" for a group. Zones may name a group with the text "tag.(id)".</summary>
    private string NameOf(Requirement requirement)
    {
        if (requirement.ItemId is { } id)
        {
            return Name(Zone.ItemsById[id]);
        }

        var key = "tag." + requirement.Tag;
        var text = Zone.Text(key, Host.Locale);
        return text != key ? text : string.Format(S.Culture, S.AnyOf, requirement.Tag!.Replace('-', ' '));
    }

    // ---- Items ----
    private Task ShowOutputsAsync(GeneratorDef generator) => ShowAsync(new Sheet(
        Name(generator),
        _ => Ui.Column(
            12,
            Ui.Card(Ui.Line(new ArtView(generator.AssetId, 76), Ui.Column(2, Ui.Heading(S.UnlimitedGenerator), Ui.Text(S.UnlimitedGeneratorText, 14, secondary: true)))),
            Ui.Heading(S.PossibleOutputs, 16),
            Ui.Rows([.. generator.Outputs.Select(o =>
            {
                var item = Zone.ItemsById[o.ItemId];
                var line = Ui.Line(new ArtView(item.AssetId, 44), Ui.Text(Name(item), bold: true), Ui.Chip(Percent(o.Weight, generator.Outputs)));
                line.Padding = new Thickness(12, 6);
                return line;
            })])),
        s => Ui.Primary(S.Done, () => s.CloseAsync())));

    private Task ShowDetailsAsync(ItemDef item) => ShowAsync(new Sheet(
        Name(item),
        _ =>
        {
            var column = Ui.Column(12, Ui.Card(Ui.Line(new ArtView(item.AssetId, 84), Ui.Column(2, Ui.Heading(Name(item)), Ui.Text($"{string.Format(S.Culture, S.Tier, item.Tier)} · {CategoryName(item.Category)}", 14, secondary: true)))));
            var sources = new List<View?>();
            foreach (var generator in Zone.Generators.Where(g => State.UnlockedGenerators.Contains(g.Id) && g.Outputs.Any(o => o.ItemId == item.Id)))
            {
                sources.Add(Source(generator.AssetId, string.Format(S.Culture, S.MadeByGenerator, Name(generator))));
            }

            foreach (var recipe in Engine.RecipesProducing(State, item.Id))
            {
                sources.Add(Source(Zone.Matching(recipe.Inputs[0]).First().AssetId, Merge(recipe)));
            }

            if (sources.Count > 0)
            {
                column.Add(Ui.Heading(S.HowToMake, 16));
                column.Add(Ui.Rows([.. sources]));
            }

            foreach (var recipe in Engine.RecipesUsing(State, item.Id))
            {
                column.Add(Ui.Heading(Merge(recipe), 16));
                column.Add(Outcomes(recipe));
                if (recipe.RandomProtection is { } protection && recipe.Outputs.Count > 1)
                {
                    column.Add(Ui.Text(string.Format(S.Culture, S.GuaranteeText, protection.GuaranteeAfterMisses), 13.5, secondary: true));
                }
            }

            return column;
        },
        s => Ui.Primary(S.Done, () => s.CloseAsync())));

    /// <summary>What one merge can become. When the player needs one of several outcomes, it can be chosen as the guaranteed one.</summary>
    private Grid Outcomes(RecipeDef recipe)
    {
        var candidates = Engine.FocusCandidates(State);
        return Ui.Tiles([.. recipe.Outputs.Select(o =>
        {
            var item = Zone.ItemsById[o.ItemId];
            var focused = State.FocusTargetItemId == item.Id && recipe.Outputs.Count > 1;
            var eligible = recipe.Outputs.Count > 1 && candidates.Contains(item.Id);
            var card = Ui.Card(Ui.Column(2, new ArtView(item.AssetId, 56), Ui.Text(Name(item), 13, bold: true, align: TextAlignment.Center), Ui.Text(Percent(o.Weight, recipe.Outputs), 13, secondary: true, align: TextAlignment.Center),
                focused ? Center(Ui.Chip(S.Focused, ChipStyle.Gold)) : eligible ? Ui.Text(S.TapToFocus, 12, secondary: true, align: TextAlignment.Center) : null), 8, 13);
            return eligible && !focused
                ? (View)Ui.Tappable(card, $"{Name(item)}, {Percent(o.Weight, recipe.Outputs)}, {S.TapToFocus}", () => RunAsync((e, s) => e.SetFocusTarget(s, item.Id)), 13)
                : card;
        })], Math.Clamp(recipe.Outputs.Count, 2, 3));
    }

    private static Grid Source(string assetId, string text)
    {
        var line = Ui.Line(new ArtView(assetId, 44), Ui.Text(text, bold: true));
        line.Padding = new Thickness(12, 8);
        return line;
    }

    private string Merge(RecipeDef recipe) => recipe.Inputs.Count == 1
        ? string.Format(S.Culture, S.MergeSame, NameOf(recipe.Inputs[0]))
        : string.Format(S.Culture, S.MergeTwo, NameOf(recipe.Inputs[0]), NameOf(recipe.Inputs[1]));

    private static string Percent(int weight, IReadOnlyList<WeightedOutput> all) => (weight / (double)all.Sum(o => o.Weight)).ToString("P0", S.Culture ?? CultureInfo.CurrentUICulture);

    private string CategoryName(string category)
    {
        var key = "category." + category;
        var text = Zone.Text(key, Host.Locale);
        return text != key ? text : char.ToUpper(category[0], CultureInfo.CurrentCulture) + category[1..].Replace('-', ' ');
    }

    private Task ShowCollectionAsync()
    {
        var categories = Zone.Items.Where(i => i.Discoverable).Select(i => i.Category).Distinct().ToList();
        var chosen = SelectedPlacement()?.ItemId is { } id ? Math.Max(0, categories.IndexOf(Zone.ItemsById[id].Category)) : 0;
        return ShowAsync(new Sheet(
            S.Collection,
            sheet =>
            {
                var items = Zone.Items.Where(i => i.Discoverable && i.Category == categories[chosen]).OrderBy(i => i.Tier).ToList();
                var next = Engine.NextOutcomes(State);
                var tiles = items.Select(item =>
                {
                    var known = State.DiscoveredItems.Contains(item.Id);
                    if (!known && !next.Contains(item.Id))
                    {
                        var hidden = Ui.Card(Ui.Column(6, Ui.Text("?", 34, bold: true, secondary: true, align: TextAlignment.Center), Ui.Text(S.Undiscovered, 13, bold: true, align: TextAlignment.Center)), 8, 13);
                        hidden.MinimumHeightRequest = 112;
                        return hidden;
                    }

                    var status = known ? string.Format(S.Culture, S.Tier, item.Tier) : S.NextOutcome;
                    var card = Ui.Card(Ui.Column(2, new ArtView(item.AssetId, 60) { Opacity = known ? 1 : 0.55 }, Ui.Text(Name(item), 13, bold: true, align: TextAlignment.Center), Ui.Text(status, 12.5, secondary: true, align: TextAlignment.Center)), 8, 13);
                    return known ? (View)Ui.Tappable(card, $"{Name(item)}, {status}", () => ShowDetailsAsync(item), 13) : card;
                }).ToList();
                return Ui.Column(
                    10,
                    Ui.Line(null, Ui.Heading(CategoryName(categories[chosen]), 16), Ui.Chip(string.Format(S.Culture, S.DiscoveredCount, items.Count(i => State.DiscoveredItems.Contains(i.Id)), items.Count))),
                    categories.Count < 2 ? null : Ui.Segments([.. categories.Select(CategoryName)], chosen, i =>
                    {
                        chosen = i;
                        sheet.Refresh();
                    }),
                    Ui.Tiles(tiles, 3));
            },
            s => Ui.Primary(S.Done, () => s.CloseAsync())));
    }

    private async Task ShowStorageAsync()
    {
        if (State.Storage.Capacity == 0 && State.Storage.Items.Count == 0)
        {
            // The first project whose rewards include storage, wherever a zone puts it.
            var source = Zone.Projects.FirstOrDefault(p => p.FirstCompletionRewards.Any(r => Zone.RewardsById[r].Actions.Any(a => a.Type == "addStorageSlots")));
            var text = source is null ? S.StorageLockedPlain : string.Format(S.Culture, S.StorageLockedText, Name(source));
            if (await ShowAsync(new Sheet(S.Storage, _ => Ui.Empty(Icons.Lock, S.StorageLockedTitle, text), s => Ui.Primary(S.ViewProjects, () => s.CloseAsync("projects")))) is not null)
            {
                await ShowProjectsAsync(0);
            }

            return;
        }

        string? chosen = null;
        await ShowAsync(new Sheet(
            S.Storage,
            sheet =>
            {
                var storage = State.Storage;
                if (storage.Items.All(i => i.InstanceId != chosen))
                {
                    chosen = storage.Items.FirstOrDefault()?.InstanceId;
                }

                var tiles = new List<View>();
                for (var i = 0; i < Math.Max(storage.Capacity, storage.Items.Count); i++)
                {
                    if (i >= storage.Items.Count)
                    {
                        var empty = Ui.Card(new Grid { HeightRequest = 76 }, 0, 13).Themed(BackgroundColorProperty, Theme.Soft);
                        SemanticProperties.SetDescription(empty, S.A11yEmpty);
                        tiles.Add(empty);
                        continue;
                    }

                    var stored = storage.Items[i];
                    var item = Zone.ItemsById[stored.ItemId];
                    var card = Ui.Card(new ArtView(item.AssetId, 60), 8, 13);
                    if (stored.InstanceId == chosen)
                    {
                        card.StrokeThickness = 3;
                        card.Themed(Microsoft.Maui.Controls.Border.StrokeProperty, Theme.GoldEdge).Themed(BackgroundColorProperty, Theme.Gold);
                    }

                    tiles.Add(Ui.Tappable(card, stored.InstanceId == chosen ? string.Format(S.Culture, S.A11ySelected, Name(item)) : Name(item), () =>
                    {
                        chosen = stored.InstanceId;
                        sheet.Refresh();
                        return Task.CompletedTask;
                    }, 13));
                }

                var picked = storage.Items.Find(i => i.InstanceId == chosen);
                var full = State.Board.FirstFree() is null;
                return Ui.Column(
                    10,
                    Ui.Line(null, Ui.Text(string.Format(S.Culture, S.StorageUsed, storage.Items.Count, storage.Capacity), 14, bold: true), Ui.Chip(string.Format(S.Culture, S.StorageFree, storage.Free))),
                    Ui.Tiles(tiles, 3),
                    picked is null
                        ? Ui.Note(S.StorageEmpty)
                        : Ui.Card(Ui.Line(new ArtView(Zone.ItemsById[picked.ItemId].AssetId, 48), Ui.Column(1, Ui.Heading(Name(Zone.ItemsById[picked.ItemId])), Ui.Text(full ? S.FailBoardFull : S.RetrieveHint, 13.5, secondary: true)))));
            },
            sheet => Ui.Split(Ui.Outline(S.Close, () => sheet.CloseAsync()), Ui.Primary(S.Retrieve, async () =>
            {
                if (chosen is { } id && await RunAsync((e, s) => e.Retrieve(s, id)) is not null)
                {
                    Host.Feedback.Play(SoundKind.Move);
                    Select(id);
                }
            }, State.Storage.Items.Count > 0 && State.Board.FirstFree() is not null))));
    }

    // ---- Decorations ----
    private async Task ShowBuildAsync(DecorationDef decoration)
    {
        string? built = null;
        await ShowAsync(new Sheet(
            string.Format(S.Culture, S.BuildTitle, Name(decoration)),
            _ =>
            {
                var missing = decoration.Prerequisites.Where(p => !State.CompletedProjects.Contains(p)).Select(p => Name(Zone.ProjectsById[p])).ToList();
                return Ui.Column(
                    12,
                    Ui.Card(Ui.Line(new ArtView(decoration.AssetId, 84), Ui.Column(2, Ui.Heading(Name(decoration)), Ui.Text(S.BuildText, 14, secondary: true)))),
                    Ui.Card(RequirementRows(Engine.Requirements(State, decoration.Requirements)), 12),
                    missing.Count > 0 ? Ui.Note(string.Format(S.Culture, S.AfterProjects, string.Join(", ", missing)), gold: true)
                        : !Engine.IsDecorationAvailable(State, decoration) ? Ui.Note(S.DecorationLocked, gold: true) : null);
            },
            sheet => Ui.Split(Ui.Outline(S.Cancel, () => sheet.CloseAsync()), Ui.Primary(S.Build, async () =>
            {
                if ((await RunAsync((e, s) => e.BuildDecoration(s, decoration.Id)))?.Events.OfType<DecorationBuilt>().FirstOrDefault() is { } result)
                {
                    built = result.InstanceId;
                    sheet.Close();
                }
            }, Engine.IsDecorationAvailable(State, decoration) && Engine.Requirements(State, decoration.Requirements).All(r => r.IsCovered)))));
        if (built is not null && _decorating)
        {
            StartPlacing(built, decoration, null);
        }
    }

    private async Task ShowLayoutsAsync()
    {
        string? chosen = null;
        await ShowAsync(new Sheet(
            S.SavedLayouts,
            sheet =>
            {
                var layouts = State.SavedLayouts;
                if (layouts.TrueForAll(l => l.Id != chosen))
                {
                    chosen = null;
                }

                var column = Ui.Column(10);
                if (layouts.Count == 0)
                {
                    column.Add(Ui.Note(S.NoLayouts));
                }

                foreach (var layout in layouts)
                {
                    var valid = Engine.IsLayoutValid(State, layout.World);
                    var info = string.Format(S.Culture, S.LayoutInfo, layout.World.FixedSlots.Count, layout.World.Placed.Count);
                    var card = Ui.Card(Ui.Line(null, Ui.Column(2, Ui.Heading(layout.Name, 16), Ui.Text(info, 13.5, secondary: true)), Ui.Chip(valid ? S.Saved : S.Unavailable, valid ? ChipStyle.Soft : ChipStyle.Plain)));
                    if (layout.Id == chosen)
                    {
                        card.StrokeThickness = 3;
                        card.Themed(Microsoft.Maui.Controls.Border.StrokeProperty, Theme.Accent);
                    }

                    var tile = Ui.Tappable(card, layout.Id == chosen ? string.Format(S.Culture, S.A11ySelected, layout.Name) : $"{layout.Name}, {info}", () =>
                    {
                        chosen = layout.Id;
                        sheet.Refresh();
                        return Task.CompletedTask;
                    });
                    column.Add(Ui.Line(null, tile, Ui.IconButton(Icons.Trash, string.Format(S.Culture, S.DeleteLayout, layout.Name), async () =>
                    {
                        if (await AskAsync(S.DeleteLayoutTitle, string.Format(S.Culture, S.DeleteLayoutText, layout.Name), S.Cancel, S.Delete, danger: true))
                        {
                            await RunAsync((e, s) => e.DeleteLayout(s, layout.Id));
                        }
                    }), 8));
                }

                column.Add(Ui.Soft(S.SaveLayout, SaveLayoutAsync));
                column.Add(Ui.Text(S.LayoutsText, 13.5, secondary: true));
                return column;
            },
            sheet => Ui.Split(Ui.Outline(S.Close, () => sheet.CloseAsync()), Ui.Primary(S.RestoreSelected, async () =>
            {
                var layout = State.SavedLayouts.Find(l => l.Id == chosen);
                if (layout is not null && await AskAsync(S.RestoreTitle, string.Format(S.Culture, S.RestoreText, layout.Name), S.Cancel, S.Restore)
                    && await RunAsync((e, s) => e.RestoreLayout(s, layout.Id)) is not null)
                {
                    Host.Feedback.Play(SoundKind.Place);
                    sheet.Close();
                    Toast(string.Format(S.Culture, S.LayoutRestored, layout.Name));
                }
            }, State.SavedLayouts.Find(l => l.Id == chosen) is { } selected && Engine.IsLayoutValid(State, selected.World)))));
    }

    private async Task SaveLayoutAsync()
    {
        var entry = new Entry { Text = string.Format(S.Culture, S.LayoutDefault, State.SavedLayouts.Count + 1), MaxLength = ZoneEngine.MaxLayoutNameLength, FontSize = 16 * Theme.TextScale, BackgroundColor = Colors.Transparent, ClearButtonVisibility = ClearButtonVisibility.WhileEditing }
            .Themed(Entry.TextColorProperty, Theme.Text);
        SemanticProperties.SetDescription(entry, S.LayoutName);
        var field = Ui.Card(entry, 6, 12);
        if (await AskAsync(S.SaveLayout, S.SaveLayoutText, S.Cancel, S.Save, content: field) && await RunAsync((e, s) => e.SaveLayout(s, entry.Text ?? string.Empty)) is not null)
        {
            Toast(S.LayoutSaved);
        }
    }

    // ---- Quick settings and tutorial ----
    private async Task ShowQuickSettingsAsync()
    {
        var settings = Host.Player.Settings;
        var result = await ShowAsync(new Sheet(
            S.QuickSettings,
            _ => Ui.Rows(
                Ui.SwitchRow(Icons.Music, S.Music, S.MusicText, settings.Current.Music, v => settings.Update(s => s with { Music = v })),
                Ui.SwitchRow(Icons.Sound, S.Sound, S.SoundText, settings.Current.Sound, v => settings.Update(s => s with { Sound = v })),
                Ui.SwitchRow(Icons.Haptics, S.Haptics, S.HapticsText, settings.Current.Haptics, v => settings.Update(s => s with { Haptics = v }))),
            s => Ui.Split(Ui.Outline(S.AllSettings, () => s.CloseAsync("all")), Ui.Primary(S.Resume, () => s.CloseAsync()))));
        if (result is not null)
        {
            await Nav.PushAsync(new SettingsPage());
        }
    }

    private Border? TutorialCard()
    {
        var step = Host.Player.View.Current.Tutorial;
        if (!Host.Settings.TutorialTips || step == TutorialStep.Done || (step == TutorialStep.Deliver && Engine.NextProject(State) is null))
        {
            return null;
        }

        (string title, string text, string action, Func<Task> run) = step switch
        {
            TutorialStep.Generate => (string.Format(S.Culture, S.TutorialGenerateTitle, FirstGenerator()), S.TutorialGenerateText, S.Next, (Func<Task>)NextStepAsync),
            TutorialStep.Merge => (S.TutorialMergeTitle, TapToMerge ? S.TutorialMergeTap : S.TutorialMergeDrag, S.Next, (Func<Task>)NextStepAsync),
            _ => (S.TutorialBuildTitle, S.TutorialBuildText, S.ChooseStyle, (Func<Task>)TutorialStyleAsync),
        };
        return Ui.Card(Ui.Column(IsTiny ? 4 : 8, Ui.Heading(title, 16), IsTiny ? null : Ui.Text(text, 14, secondary: true), Ui.Split(Ui.Outline(S.SkipTutorial, () => SetTutorialAsync(TutorialStep.Done)), Ui.Primary(action, run))), 12)
            .Themed(BackgroundColorProperty, Theme.Gold).Themed(Microsoft.Maui.Controls.Border.StrokeProperty, Theme.GoldEdge);

        string FirstGenerator() => State.Board.Placements.FirstOrDefault(p => p.IsGenerator) is { } g ? Name(Zone.GeneratorsById[g.GeneratorId!]) : S.GeneratorUnlimited;

        Task NextStepAsync() => SetTutorialAsync(Tutorial.Next(step));
    }

    private Task TutorialStyleAsync() => Engine.NextProject(State) is { } project ? ShowStylesAsync(project) : ShowProjectsAsync(0);

    private void AdvanceTutorial(IReadOnlyList<GameEvent> events)
    {
        var step = Host.Player.View.Current.Tutorial;
        var next = Tutorial.Advance(step, events);
        if (next != step)
        {
            _ = SetTutorialAsync(next);
        }
    }

    private async Task SetTutorialAsync(TutorialStep step)
    {
        Host.Player.View.Update(v => v with { Tutorial = step });
        UpdateBoard();
        if (step != TutorialStep.Deliver || !Host.Settings.TutorialTips || _tutorialShown || HasSheet || Engine.NextProject(State) is not { } project)
        {
            return;
        }

        _tutorialShown = true;
        var result = await ShowAsync(new Sheet(
            S.TutorialBuildTitle,
            _ => Ui.Column(12, Ui.Card(Ui.Line(new ArtView(Zone.DecorationsById[project.Decorations[0]].AssetId, 90), Ui.Column(3, Ui.Heading(Name(project)), Ui.Text(S.TutorialBuildText, 14, secondary: true)))), Ui.Note(S.TutorialBuildNote)),
            s => Ui.Split(Ui.Outline(S.SkipTutorial, () => s.CloseAsync("skip")), Ui.Primary(S.ChooseStyle, () => s.CloseAsync("style")))));
        if (result == "skip")
        {
            await SetTutorialAsync(TutorialStep.Done);
        }
        else if (result == "style")
        {
            await ShowStylesAsync(project);
        }
    }

    // ---- Small helpers ----
    private static View Center(View view)
    {
        view.HorizontalOptions = LayoutOptions.Center;
        return view;
    }

    private static Microsoft.Maui.Controls.Border Chip(string text, ChipStyle style)
    {
        var chip = Ui.Chip(text, style);
        chip.HorizontalOptions = LayoutOptions.Start;
        return chip;
    }

    private static View Festive(View content) => Host.ReduceMotion ? content : new Grid { Children = { content, new CelebrationCanvas { InputTransparent = true } } };

    private sealed class CelebrationCanvas : SceneCanvas
    {
        private readonly Celebration _leaves = new(Environment.TickCount);
        private readonly double _start = Now;

        protected override double? Draw(SKCanvas canvas, double width, double height) => _leaves.Render(canvas, width, height, Now - _start) ? 0.012 : null;
    }
}
