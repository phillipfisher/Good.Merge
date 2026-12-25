using Good.Frame.Controls;
using Good.Merge.App.Services;
using Microsoft.Maui.Controls.Shapes;

namespace Good.Merge.App.Infrastructure;

/// <summary>
/// Base of every page. The body is built by a function and built again when text size, contrast or language change. Sheets
/// lie on one stack above it: closing one returns to the previous.
/// </summary>
public abstract class AppPage : ContentPage
{
    private readonly Grid _root = new() { SafeAreaEdges = SafeAreaEdges.None };
    private readonly ContentView _body = new() { SafeAreaEdges = SafeAreaEdges.All };
    private readonly Grid _overlay = new() { IsVisible = false, SafeAreaEdges = SafeAreaEdges.None };
    private readonly Border _toast;
    private readonly Label _toastText;
    private readonly List<Sheet> _sheets = [];
    private int _version = -1;
    private int _toastNumber;
    private bool _visible;

    protected AppPage()
    {
        NavigationPage.SetHasNavigationBar(this, false);
#if WINDOWS
        NavigationPage.SetHasBackButton(this, false);
#endif
        this.Themed(BackgroundColorProperty, Theme.Background);
        _toastText = new Label { FontSize = 14.5, HorizontalTextAlignment = TextAlignment.Center }.Themed(Label.TextColorProperty, Theme.Background);
        _toast = new Border
        {
            Content = _toastText,
            Padding = new Thickness(18, 11),
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 20 },
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Start,
            Margin = new Thickness(24, 72, 24, 0),
            MaximumWidthRequest = 480,
            IsVisible = false,
            InputTransparent = true,
        }.Themed(VisualElement.BackgroundColorProperty, Theme.Text);
        _root.Add(_body);
        _root.Add(_overlay);
        _root.Add(Safe(_toast));
        _root.Add(Safe(new FamilyNotices()));
        SafeAreaEdges = SafeAreaEdges.None;
        Content = _root;
    }

    protected static GameHost Host => GameHost.Current;

    protected bool IsVisiblePage => _visible;

    protected bool HasSheet => _sheets.Count > 0;

    /// <summary>Room for content on wide windows.</summary>
    protected virtual double ContentWidth => Theme.MaxContentWidth;

    public void Rebuild()
    {
        _version = Theme.Version;
        _body.Content = Build();
        foreach (var sheet in _sheets)
        {
            sheet.Refresh();
        }
    }

    /// <summary>Shows a sheet above everything else and waits for its result.</summary>
    public Task<string?> ShowAsync(Sheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        sheet.Page = this;
        _sheets.Add(sheet);
        // It reaches behind the system bars; the sheet itself does not.
        var scrim = new BoxView { Color = Color.FromRgba(24, 42, 34, 150) };
        if (sheet.CanDismiss)
        {
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => sheet.Close();
            scrim.GestureRecognizers.Add(tap);
        }

        AutomationProperties.SetIsInAccessibleTree(scrim, false);
        var view = sheet.CreateView();
        // Without a gesture of its own, a tap on an empty part of the sheet would reach the backdrop and close it.
        view.GestureRecognizers.Add(new TapGestureRecognizer());
        var layer = new Grid { SafeAreaEdges = SafeAreaEdges.None, Children = { scrim, Safe(view) } };
        foreach (var below in _overlay.Children.OfType<Grid>())
        {
            below.IsVisible = false;
        }

        _overlay.Add(layer);
        PlaceSheet(view);
        _overlay.IsVisible = true;
        SetBodyEnabled(false);
        if (!Host.ReduceMotion)
        {
            layer.Opacity = 0;
            _ = layer.FadeToAsync(1, 130);
        }

        Dispatcher.Dispatch(() => sheet.TitleView.SetSemanticFocus());
        return sheet.Result;
    }

    /// <summary>A question with a message. The result is true for the action button.</summary>
    public async Task<bool> AskAsync(string title, string message, string cancel, string action, bool danger = false, View? content = null, (string Text, Func<Task> Action)? extra = null) =>
        await ShowAsync(new Sheet(title, _ => Ui.Column(12, message.Length > 0 ? Ui.Text(message, secondary: true) : null, content), sheet =>
        {
            Func<Task> yes = () => sheet.CloseAsync("yes");
            var buttons = Ui.Split(Ui.Outline(cancel, () => sheet.CloseAsync()), danger ? Ui.Danger(action, yes) : Ui.Primary(action, yes));
            return extra is { } more ? Ui.Column(8, Ui.Outline(more.Text, more.Action), buttons) : buttons;
        })) is not null;

    public Task TellAsync(string title, string message) => ShowAsync(new Sheet(title, _ => Ui.Text(message, secondary: true), s => Ui.Primary(S.Ok, () => s.CloseAsync())));

    /// <summary>A short message that needs no answer. Screen readers announce it.</summary>
    public async void Toast(string message)
    {
        var number = ++_toastNumber;
        _toastText.Text = message;
        _toast.IsVisible = true;
        SemanticScreenReader.Default.Announce(message);
        await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(message.Length / 16.0, 2.2, 6)));
        if (number == _toastNumber)
        {
            _toast.IsVisible = false;
        }
    }

    /// <summary>Keyboard commands. Sheets take over while they are open.</summary>
    public virtual bool HandleKey(AppKey key)
    {
        if (key != AppKey.Back)
        {
            return false;
        }

        GoBack();
        return true;
    }

    internal void Remove(Sheet sheet)
    {
        var index = _sheets.IndexOf(sheet);
        if (index < 0)
        {
            return;
        }

        _sheets.RemoveAt(index);
        _overlay.RemoveAt(index);
        if (_overlay.LastOrDefault() is Grid below)
        {
            below.IsVisible = true;
        }
        else
        {
            _overlay.IsVisible = false;
            SetBodyEnabled(true);
        }
    }

    protected abstract View Build();

    /// <summary>What the back button and the system's back gesture do when no sheet is open.</summary>
    protected virtual Task OnBackAsync() => Nav.PopAsync();

    protected void CloseSheets()
    {
        while (_sheets.LastOrDefault() is { } sheet)
        {
            sheet.Close();
        }
    }

    protected void RefreshSheets()
    {
        foreach (var sheet in _sheets.ToArray())
        {
            sheet.Refresh();
        }
    }

    /// <summary>Back button, title and optional trailing view, as on every page below the main menu.</summary>
    protected Grid Header(string title, string? subtitle = null, View? trailing = null)
    {
        var line = Ui.Line(Ui.IconButton(Icons.Back, S.Back, OnBackAsync), Ui.Column(0, Ui.Heading(title, 22), subtitle is null ? null : Ui.Text(subtitle, 13.5, secondary: true)), trailing, 10);
        line.Padding = new Thickness(0, 0, 0, 12);
        return line;
    }

    /// <summary>A header above a scrolling column of readable width, with an optional footer that stays visible.</summary>
    protected Grid Scrolling(View header, View content, View? footer = null)
    {
        var grid = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)], Padding = new Thickness(16, 12, 16, 0), MaximumWidthRequest = ContentWidth + 32 };
        grid.Add(header);
        content.VerticalOptions = LayoutOptions.Start;
        grid.Add(new ScrollView { Content = new ContentView { Content = content, Padding = new Thickness(0, 0, 0, 24) } }, 0, 1);
        if (footer is not null)
        {
            footer.Margin = new Thickness(0, 10, 0, 14);
            grid.Add(footer, 0, 2);
        }

        return grid;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _visible = true;
        Theme.Changed += OnThemeChanged;
        if (_version != Theme.Version)
        {
            Rebuild();
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _visible = false;
        Theme.Changed -= OnThemeChanged;
    }

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        foreach (var layer in _overlay.Children.OfType<Grid>())
        {
            PlaceSheet((View)((Grid)layer.Children[1]).Children[0]);
        }
    }

    protected override bool OnBackButtonPressed()
    {
        if (HasSheet || Navigation.NavigationStack.Count > 1)
        {
            GoBack();
            return true;
        }

        return base.OnBackButtonPressed();
    }

    /// <summary>Keeps a view clear of system bars, cutouts and the keyboard without catching touches beside it.</summary>
    private static Grid Safe(View view) => new() { SafeAreaEdges = SafeAreaEdges.All, InputTransparent = true, CascadeInputTransparent = false, Children = { view } };

    private void GoBack()
    {
        if (_sheets.LastOrDefault() is { } sheet)
        {
            if (sheet.CanDismiss)
            {
                sheet.Close();
            }
        }
        else
        {
            _ = OnBackAsync();
        }
    }

    private void OnThemeChanged()
    {
        if (_version != Theme.Version)
        {
            Rebuild();
        }
    }

    /// <summary>At the bottom on phones, centered on large windows.</summary>
    private void PlaceSheet(View view)
    {
        var wide = Width >= 700;
        view.VerticalOptions = wide ? LayoutOptions.Center : LayoutOptions.End;
        view.Margin = wide ? new Thickness(24) : new Thickness(8, 24, 8, 8);
        view.MaximumWidthRequest = 570;
        view.HorizontalOptions = LayoutOptions.Fill;
    }

    private void SetBodyEnabled(bool enabled)
    {
        _body.InputTransparent = !enabled;
        _body.IsEnabled = enabled;
        AutomationProperties.SetExcludedWithChildren(_body, !enabled);
    }
}
