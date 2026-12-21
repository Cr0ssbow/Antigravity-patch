using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AntigravityPatch.Services;
using AntigravityPatch.Themes;

namespace AntigravityPatch;

public partial class MainWindow
{
    private readonly ObservableCollection<ThemeCardViewModel> _visibleThemes = [];
    private string _currentThemeId = ThemeCatalog.DefaultThemeId;
    private string _currentThemeFilter = "All";
    private bool _isLightTheme;

    private void SaveUserSettings()
    {
        if (_isInitializing)
            return;

        AppSettingsStore.Save(new AppSettings(
            ThemeId: _currentThemeId,
            IsLightTheme: _isLightTheme,
            WeatherAnimationEnabled: WeatherAnimationCheckBox.IsChecked != false));
    }

    private void ThemeToggleButton_Click(object sender, RoutedEventArgs e)
    {
        _isLightTheme = !_isLightTheme;
        ApplyTheme(_isLightTheme);
    }

    private void PolarityDarkButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_isLightTheme)
            return;

        _isLightTheme = false;
        ApplyTheme(false);
    }

    private void PolarityLightButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isLightTheme)
            return;

        _isLightTheme = true;
        ApplyTheme(true);
    }

    private void WeatherAnimationCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_weatherEngine is null)
            return;

        var theme = ThemeCatalog.FindById(_currentThemeId);
        bool animate = WeatherAnimationCheckBox.IsChecked != false;
        _weatherEngine.Configure(theme.WeatherEffect, _isLightTheme, animate);
        AmbientOrbCanvas.Visibility = animate ? Visibility.Visible : Visibility.Collapsed;
        if (animate)
            UpdateAmbientFrame();
        SaveUserSettings();
    }

    private void ThemeFilterButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string filter)
        {
            _currentThemeFilter = filter;
            HighlightActiveThemeFilterButton(filter);
            RefreshThemeCards();
        }
    }

    private void HighlightActiveThemeFilterButton(string activeFilter)
    {
        Button[] buttons =
        [
            ThemeFilterAllButton,
            ThemeFilterSeasonsButton,
            ThemeFilterCustomButton,
            ThemeFilterBaseButton
        ];

        foreach (var btn in buttons)
        {
            bool active = string.Equals(btn.Tag as string, activeFilter, StringComparison.Ordinal);
            HighlightActiveButton(btn, active);
        }
    }

    private void SelectThemeCard_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is string themeId)
            SelectTheme(themeId);
    }

    private void ThemeCard_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is string themeId)
            SelectTheme(themeId);
    }

    private void SelectTheme(string themeId)
    {
        if (string.Equals(_currentThemeId, themeId, StringComparison.Ordinal))
            return;

        _currentThemeId = themeId;
        ApplyTheme(_isLightTheme);
    }

    private void ApplyTheme(bool isLight, bool saveSettings = true)
    {
        var theme = ThemeCatalog.FindById(_currentThemeId);
        var p = theme.GetPalette(isLight);

        Resources["WindowBgBrush"] = CreateBrush(p.WindowBgTop);
        Resources["PrimaryTextBrush"] = CreateBrush(p.PrimaryText);
        Resources["SecondaryTextBrush"] = CreateBrush(p.SecondaryText);
        Resources["DisabledTextBrush"] = CreateBrush(p.DisabledText);

        Resources["GlassCardBackground"] = CreateGradient(
            ParseHexColor(p.GlassCardTop),
            ParseHexColor(p.GlassCardMid),
            ParseHexColor(p.GlassCardBottom));
        Resources["GlassCardBorder"] = CreateGradient(
            ParseHexColor(p.GlassBorderTop),
            ParseHexColor(p.GlassBorderMid),
            ParseHexColor(p.GlassBorderBottom));
        Resources["GlassInnerBackground"] = CreateVerticalGradient(
            ParseHexColor(p.GlassInnerTop),
            ParseHexColor(p.GlassInnerBottom));
        Resources["GlassInnerBorder"] = CreateBrush(p.GlassInnerBorder);

        Resources["AccentPrimaryBrush"] = CreateBrush(p.AccentPrimary);
        Resources["AccentSecondaryBrush"] = CreateBrush(p.AccentSecondary);
        Resources["WarningAccentBrush"] = CreateBrush(isLight ? "#B45309" : "#FBBF24");
        Resources["WarningBgBrush"] = CreateBrush(isLight ? "#B8FEF3C7" : "#2CF59E0B");
        Resources["WarningBorderBrush"] = CreateBrush(isLight ? "#B4F59E0B" : "#70F59E0B");

        Resources["ControlBgBrush"] = CreateBrush(p.ControlBg);
        Resources["ControlHoverBgBrush"] = CreateBrush(p.ControlHoverBg);
        Resources["ControlDisabledBgBrush"] = CreateBrush(p.ControlDisabledBg);
        Resources["ControlBorderBrush"] = CreateBrush(p.ControlBorder);
        Resources["ControlHoverBorderBrush"] = CreateBrush(p.ControlHoverBorder);
        Resources["ControlDisabledBorderBrush"] = CreateBrush(p.ControlDisabledBorder);
        Resources["ControlArrowBrush"] = CreateBrush(p.ControlArrow);

        Resources["PopupBgBrush"] = CreateBrush(p.PopupBg);
        Resources["PopupBorderBrush"] = CreateBrush(p.PopupBorder);
        Resources["ItemHoverBrush"] = CreateBrush(p.ItemHover);
        Resources["ItemSelectedBrush"] = CreateBrush(p.ItemSelected);

        Resources["GridHeaderBgBrush"] = CreateBrush(p.GridHeaderBg);
        Resources["GridAltRowBrush"] = CreateBrush(p.GridAltRow);
        Resources["GridLineBrush"] = CreateBrush(p.GridLine);

        Resources["ToolTipBgBrush"] = CreateBrush(p.ToolTipBg);
        Resources["ToolTipFgBrush"] = CreateBrush(p.ToolTipFg);
        Resources["ToolTipBorderBrush"] = CreateBrush(p.PopupBorder);
        Resources["SpeedBadgeBgBrush"] = CreateBrush(p.SpeedBadgeBg);

        Resources["SecondaryBtnBgBrush"] = CreateBrush(p.SecondaryBtnBg);
        Resources["SecondaryBtnHoverBgBrush"] = CreateBrush(p.SecondaryBtnHoverBg);
        Resources["ActiveTabBgBrush"] = CreateBrush(p.ActiveTabBg);
        Resources["ActiveTabBorderBrush"] = CreateBrush(p.ActiveTabBorder);

        Resources["ProgressFillBrush"] = CreateHorizontalGradient(
            ParseHexColor(p.AccentPrimary),
            ParseHexColor(p.AccentSecondary));

        UpdateThemeButtonLabel();
        HighlightActiveButton(PolarityDarkButton, !isLight);
        HighlightActiveButton(PolarityLightButton, isLight);
        UpdateThemeSummaryLabel(theme);

        bool animate = WeatherAnimationCheckBox.IsChecked != false;
        _weatherEngine?.Configure(theme.WeatherEffect, isLight, animate);
        AmbientOrbCanvas.Visibility = animate ? Visibility.Visible : Visibility.Collapsed;
        UpdateAmbientFrame();

        RefreshThemeCards();
        ApplyDwmTheme(isLight);

        RefreshLogColors();
        if (_lastBannerSuccess.HasValue)
            ApplyBannerColors(_lastBannerSuccess.Value);

        if (_targetEntries is not null)
            UpdateUi();

        if (saveSettings)
            SaveUserSettings();
    }

    private void UpdateThemeSummaryLabel(AppThemeDefinition theme)
    {
        string polarity = _isLightTheme ? "Светлая версия" : "Тёмная версия";
        ActiveThemeSummaryText.Text = $"Активна: {theme.Name} ({theme.WeatherLabel}) · {polarity}";
        ActiveThemePillText.Text = theme.Name;
        ActiveThemePillIconPath.Data = ThemeVectorIcons.GetWeatherIcon(theme.WeatherEffect);
    }

    private void RefreshThemeCards()
    {
        _visibleThemes.Clear();
        foreach (var theme in ThemeCatalog.GetThemes())
        {
            if (_currentThemeFilter != "All" &&
                !string.Equals(theme.Category, _currentThemeFilter, StringComparison.Ordinal))
            {
                continue;
            }

            bool isSelected = string.Equals(theme.Id, _currentThemeId, StringComparison.Ordinal);
            var preview = theme.GetPalette(_isLightTheme);

            var bgBrush = CreateGradient(
                ParseHexColor(preview.GlassInnerTop),
                ParseHexColor(preview.GlassCardMid),
                ParseHexColor(preview.GlassCardBottom));
            Brush borderBrush = isSelected
                ? CreateHorizontalGradient(ParseHexColor(preview.AccentPrimary), ParseHexColor(preview.AccentSecondary))
                : CreateBrush(preview.GlassInnerBorder);

            _visibleThemes.Add(new ThemeCardViewModel(
                Id: theme.Id,
                Name: theme.Name,
                Category: theme.Category,
                WeatherLabel: theme.WeatherLabel,
                WeatherIcon: ThemeVectorIcons.GetWeatherIcon(theme.WeatherEffect),
                Description: theme.Description,
                IsSelected: isSelected,
                CardBackgroundBrush: bgBrush,
                CardBorderBrush: borderBrush,
                Swatch0Brush: CreateBrush(theme.PreviewHexColors[0]),
                Swatch1Brush: CreateBrush(theme.PreviewHexColors[1]),
                Swatch2Brush: CreateBrush(theme.PreviewHexColors[2])));
        }
    }

    private void AmbientTimer_Tick(object? sender, EventArgs e)
    {
        if (WeatherAnimationCheckBox?.IsChecked == false)
            return;

        UpdateAmbientFrame();
    }

    private void UpdateAmbientFrame()
    {
        double t = _ambientStopwatch.Elapsed.TotalSeconds;
        double w = Math.Max(900, ActualWidth);
        double h = Math.Max(650, ActualHeight);

        Orb1Transform.X = -160 + Math.Sin(t * 0.23) * (w * 0.24) + w * 0.14;
        Orb1Transform.Y = -200 + Math.Cos(t * 0.19) * (h * 0.20) + h * 0.12;

        Orb2Transform.X = w * 0.55 + Math.Cos(t * 0.21) * (w * 0.22);
        Orb2Transform.Y = -140 + Math.Sin(t * 0.17) * (h * 0.24) + h * 0.16;

        Orb3Transform.X = w * 0.22 + Math.Sin(t * 0.16 + 1.4) * (w * 0.26);
        Orb3Transform.Y = h * 0.48 + Math.Cos(t * 0.22 + 0.8) * (h * 0.20);

        Orb4Transform.X = w * 0.62 + Math.Cos(t * 0.18 + 2.2) * (w * 0.20);
        Orb4Transform.Y = h * 0.45 + Math.Sin(t * 0.25 + 1.1) * (h * 0.22);

        var palette = ThemeCatalog.FindById(_currentThemeId).GetPalette(_isLightTheme);
        double drift = palette.OrbHueDrift;
        double sat = palette.OrbSaturation;
        double lit = palette.OrbLightness;

        SetOrbColor(Orb1Stop0, Orb1Stop1, (palette.OrbHue1 + Math.Sin(t * 0.30) * drift + 360.0) % 360.0, sat, lit);
        SetOrbColor(Orb2Stop0, Orb2Stop1, (palette.OrbHue2 + Math.Cos(t * 0.26) * drift + 360.0) % 360.0, sat, lit);
        SetOrbColor(Orb3Stop0, Orb3Stop1, (palette.OrbHue3 + Math.Sin(t * 0.22 + 1.2) * drift + 360.0) % 360.0, sat, lit);
        SetOrbColor(Orb4Stop0, Orb4Stop1, (palette.OrbHue4 + Math.Cos(t * 0.28 + 2.1) * drift + 360.0) % 360.0, sat, lit);

        _weatherEngine?.Update(t, w, h);
    }

    private static void SetOrbColor(GradientStop centerStop, GradientStop edgeStop, double hue, double sat, double lit)
    {
        var c = HslToColor(hue, sat, lit);
        centerStop.Color = c;
        edgeStop.Color = Color.FromArgb(0, c.R, c.G, c.B);
    }

    private static Color HslToColor(double h, double s, double l)
    {
        double c = (1.0 - Math.Abs(2.0 * l - 1.0)) * s;
        double x = c * (1.0 - Math.Abs((h / 60.0) % 2.0 - 1.0));
        double m = l - c / 2.0;
        double r = 0, g = 0, b = 0;

        if (h < 60) { r = c; g = x; }
        else if (h < 120) { r = x; g = c; }
        else if (h < 180) { g = c; b = x; }
        else if (h < 240) { g = x; b = c; }
        else if (h < 300) { r = x; b = c; }
        else { r = c; b = x; }

        return Color.FromRgb(
            (byte)Math.Clamp((r + m) * 255, 0, 255),
            (byte)Math.Clamp((g + m) * 255, 0, 255),
            (byte)Math.Clamp((b + m) * 255, 0, 255));
    }

    private static Color ParseHexColor(string hex) => (Color)ColorConverter.ConvertFromString(hex)!;

    private static LinearGradientBrush CreateGradient(Color c0, Color c1, Color c2)
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        g.GradientStops.Add(new GradientStop(c0, 0));
        g.GradientStops.Add(new GradientStop(c1, 0.48));
        g.GradientStops.Add(new GradientStop(c2, 1));
        g.Freeze();
        return g;
    }

    private static LinearGradientBrush CreateVerticalGradient(Color c0, Color c1)
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        g.GradientStops.Add(new GradientStop(c0, 0));
        g.GradientStops.Add(new GradientStop(c1, 1));
        g.Freeze();
        return g;
    }

    private static LinearGradientBrush CreateHorizontalGradient(Color c0, Color c1)
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        g.GradientStops.Add(new GradientStop(c0, 0));
        g.GradientStops.Add(new GradientStop(c1, 1));
        g.Freeze();
        return g;
    }

    private sealed record ThemeCardViewModel(
        string Id,
        string Name,
        string Category,
        string WeatherLabel,
        Geometry WeatherIcon,
        string Description,
        bool IsSelected,
        Brush CardBackgroundBrush,
        Brush CardBorderBrush,
        Brush Swatch0Brush,
        Brush Swatch1Brush,
        Brush Swatch2Brush)
    {
        public Thickness CardBorderThickness => IsSelected ? new Thickness(2) : new Thickness(1);
        public Visibility ActiveBadgeVisibility => IsSelected ? Visibility.Visible : Visibility.Collapsed;
        public string ActionText => IsSelected ? "Текущая тема" : "Применить тему";
        public bool CanApply => !IsSelected;
    }
}
