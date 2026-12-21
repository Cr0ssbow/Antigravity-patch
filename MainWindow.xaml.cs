using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using AntigravityPatch.Services;
using AntigravityPatch.Themes;
using Microsoft.Win32;

namespace AntigravityPatch;

public partial class MainWindow : Window
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwcpRound = 2;
    private const int MaxLogEntries = 400;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private enum LogLevel
    {
        Info,
        Success,
        Warn,
        Error,
    }

    private sealed record StateVisual(Brush Text, Brush Background, Brush Border, Brush Dot);
    private sealed record BannerPalette(Brush Background, Brush Border, Brush Text);

    private sealed class TargetEntry(
        string key,
        string subtitle,
        string displayName,
        string expectedPath,
        Button button,
        Ellipse dot)
    {
        public string Key { get; } = key;
        public string Subtitle { get; } = subtitle;
        public string DisplayName { get; } = displayName;
        public string ExpectedPath { get; } = expectedPath;
        public Button Button { get; } = button;
        public Ellipse Dot { get; } = dot;
        public string? Path { get; set; }
        public FileStatus? Status { get; set; }
    }

    // Читаемые цвета журнала для тёмного и светлого режимов.
    private static readonly Brush DarkLogTimestamp = CreateBrush("#94A3B8");
    private static readonly Brush DarkLogInfo = CreateBrush("#E2E8F0");
    private static readonly Brush DarkLogSuccess = CreateBrush("#4ADE80");
    private static readonly Brush DarkLogWarn = CreateBrush("#FBBF24");
    private static readonly Brush DarkLogError = CreateBrush("#F87171");

    private static readonly Brush LightLogTimestamp = CreateBrush("#64748B");
    private static readonly Brush LightLogInfo = CreateBrush("#1E293B");
    private static readonly Brush LightLogSuccess = CreateBrush("#15803D");
    private static readonly Brush LightLogWarn = CreateBrush("#B45309");
    private static readonly Brush LightLogError = CreateBrush("#B91C1C");

    // Цвета баннеров для тёмного и светлого режимов.
    private static readonly BannerPalette DarkBannerSuccess = new(CreateBrush("#3610B981"), CreateBrush("#8034D399"), CreateBrush("#A7F3D0"));
    private static readonly BannerPalette DarkBannerError = new(CreateBrush("#36EF4444"), CreateBrush("#80F87171"), CreateBrush("#FECACA"));
    private static readonly BannerPalette LightBannerSuccess = new(CreateBrush("#D8DCFCE7"), CreateBrush("#86EFAC"), CreateBrush("#166534"));
    private static readonly BannerPalette LightBannerError = new(CreateBrush("#D8FEE2E2"), CreateBrush("#FCA5A5"), CreateBrush("#991B1B"));

    // Цвета бейджей статуса.
    private static readonly Dictionary<PatchState, StateVisual> DarkStateVisuals = new()
    {
        [PatchState.Original] = new(CreateBrush("#FDE68A"), CreateBrush("#38F59E0B"), CreateBrush("#78F59E0B"), CreateBrush("#FBBF24")),
        [PatchState.Patched] = new(CreateBrush("#86EFAC"), CreateBrush("#3810B981"), CreateBrush("#7810B981"), CreateBrush("#34D399")),
        [PatchState.Mixed] = new(CreateBrush("#FDBA74"), CreateBrush("#38F97316"), CreateBrush("#78F97316"), CreateBrush("#FB923C")),
        [PatchState.NotFound] = new(CreateBrush("#FCA5A5"), CreateBrush("#38EF4444"), CreateBrush("#78EF4444"), CreateBrush("#F87171")),
        [PatchState.Error] = new(CreateBrush("#FCA5A5"), CreateBrush("#38EF4444"), CreateBrush("#78EF4444"), CreateBrush("#F87171")),
        [PatchState.Unknown] = new(CreateBrush("#CBD5E1"), CreateBrush("#3864748B"), CreateBrush("#6094A3B8"), CreateBrush("#94A3B8")),
    };

    private static readonly Dictionary<PatchState, StateVisual> LightStateVisuals = new()
    {
        [PatchState.Original] = new(CreateBrush("#92400E"), CreateBrush("#CCFEF3C7"), CreateBrush("#99F59E0B"), CreateBrush("#D97706")),
        [PatchState.Patched] = new(CreateBrush("#166534"), CreateBrush("#CCDCFCE7"), CreateBrush("#9922C55E"), CreateBrush("#16A34A")),
        [PatchState.Mixed] = new(CreateBrush("#9A3412"), CreateBrush("#CCFFEDD5"), CreateBrush("#99F97316"), CreateBrush("#EA580C")),
        [PatchState.NotFound] = new(CreateBrush("#991B1B"), CreateBrush("#CCFEE2E2"), CreateBrush("#99EF4444"), CreateBrush("#DC2626")),
        [PatchState.Error] = new(CreateBrush("#991B1B"), CreateBrush("#CCFEE2E2"), CreateBrush("#99EF4444"), CreateBrush("#DC2626")),
        [PatchState.Unknown] = new(CreateBrush("#334155"), CreateBrush("#B8E2E8F0"), CreateBrush("#8094A3B8"), CreateBrush("#64748B")),
    };

    private readonly DispatcherTimer _ambientTimer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Stopwatch _ambientStopwatch = Stopwatch.StartNew();
    private readonly WeatherParticleEngine _weatherEngine;
    private readonly TargetEntry[] _targetEntries;
    private readonly Dictionary<string, FileStatus> _knownStatuses = new(StringComparer.OrdinalIgnoreCase);

    private bool _isInitializing = true;
    private bool _isDrawerCollapsed;
    private bool? _lastBannerSuccess;
    private string? _currentPath;
    private FileStatus? _status;
    private bool _busy;
    private string? _busyText;

    public MainWindow()
    {
        InitializeComponent();
        InitializeVectorIcons();

        _weatherEngine = new WeatherParticleEngine(WeatherEffectsCanvas);
        ThemeCardsItems.ItemsSource = _visibleThemes;

        _targetEntries =
        [
            new TargetEntry("ls", "Antigravity", "language_server.exe",
                PatchService.GetDefaultLanguageServerPath(), LanguageChipButton, LanguageChipDot),
            new TargetEntry("agy", "Antigravity IDE", "agy.exe",
                PatchService.GetAgyPath(), AgyChipButton, AgyChipDot),
        ];

        _ambientTimer.Tick += AmbientTimer_Tick;
        _ambientTimer.Start();

        var settings = AppSettingsStore.Load();
        _currentThemeId = settings.ThemeId;
        _isLightTheme = settings.IsLightTheme;
        WeatherAnimationCheckBox.IsChecked = settings.WeatherAnimationEnabled;

        ApplyTheme(_isLightTheme, saveSettings: false);
        HighlightActiveThemeFilterButton("All");
        _isInitializing = false;

        _busyText = "Поиск файлов…";
        SetBusy(true);
    }

    private void InitializeVectorIcons()
    {
        ToggleDrawerIconPath.Data = ThemeVectorIcons.CollapseArrow;
        PatchNavIconPath.Data = ThemeVectorIcons.PatchWrench;
        ThemesNavIconPath.Data = ThemeVectorIcons.Palette;
        ThemesHeaderIconPath.Data = ThemeVectorIcons.Palette;
        ReminderBoltIconPath.Data = ThemeVectorIcons.Bolt;
        PolarityDarkIconPath.Data = ThemeVectorIcons.Moon;
        PolarityLightIconPath.Data = ThemeVectorIcons.Sun;
        FilterAllIconPath.Data = ThemeVectorIcons.GridAll;
        FilterSeasonsIconPath.Data = ThemeVectorIcons.Leaf;
        FilterCustomIconPath.Data = ThemeVectorIcons.Sparkles;
        FilterBaseIconPath.Data = ThemeVectorIcons.Crystal;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplyDwmTheme(_isLightTheme);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _ambientTimer.Stop();
        SaveUserSettings();
        base.OnClosing(e);
    }

    private void ApplyDwmTheme(bool isLight)
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero)
                return;

            int dark = isLight ? 0 : 1;
            DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));
            int corner = DwmwcpRound;
            DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref corner, sizeof(int));
        }
        catch
        {
            // Игнорируем на старых сборках Windows.
        }
    }

    // ───────────────────────── Навигация ─────────────────────────

    private void TabPatchButton_Click(object sender, RoutedEventArgs e) => SwitchSection(0);
    private void TabThemesButton_Click(object sender, RoutedEventArgs e) => SwitchSection(1);
    private void ActiveThemePill_Click(object sender, MouseButtonEventArgs e) => SwitchSection(1);

    private void SwitchSection(int index)
    {
        PatchSection.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        ThemesSection.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;

        HighlightActiveButton(TabPatchButton, index == 0);
        HighlightActiveButton(TabThemesButton, index == 1);
    }

    private void HighlightActiveButton(Button btn, bool active)
    {
        if (active)
        {
            btn.SetResourceReference(BackgroundProperty, "ActiveTabBgBrush");
            btn.SetResourceReference(BorderBrushProperty, "ActiveTabBorderBrush");
        }
        else
        {
            btn.SetResourceReference(BackgroundProperty, "SecondaryBtnBgBrush");
            btn.SetResourceReference(BorderBrushProperty, "ControlBorderBrush");
        }
    }

    private void ToggleDrawerButton_Click(object sender, RoutedEventArgs e)
    {
        _isDrawerCollapsed = !_isDrawerCollapsed;
        var textVis = _isDrawerCollapsed ? Visibility.Collapsed : Visibility.Visible;

        NavDrawerBorder.Width = _isDrawerCollapsed ? 76 : 236;
        DrawerLogoBorder.Visibility = textVis;
        DrawerBrandTextPanel.Visibility = textVis;
        DrawerNavHeaderText.Visibility = textVis;
        NavPatchLabel.Visibility = textVis;
        NavThemesLabel.Visibility = textVis;
        ActiveThemePillText.Visibility = textVis;
        ActiveThemePillPanel.HorizontalAlignment = _isDrawerCollapsed ? HorizontalAlignment.Center : HorizontalAlignment.Left;

        var navAlign = _isDrawerCollapsed ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        TabPatchButton.HorizontalContentAlignment = navAlign;
        TabThemesButton.HorizontalContentAlignment = navAlign;

        if (_isDrawerCollapsed)
        {
            Grid.SetColumn(ToggleDrawerButton, 0);
            Grid.SetColumnSpan(ToggleDrawerButton, 3);
            ToggleDrawerButton.Width = double.NaN;
            ToggleDrawerButton.Height = 40;
            ToggleDrawerButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            ToggleDrawerIconPath.Data = ThemeVectorIcons.MenuLines;
        }
        else
        {
            Grid.SetColumn(ToggleDrawerButton, 2);
            Grid.SetColumnSpan(ToggleDrawerButton, 1);
            ToggleDrawerButton.Width = 34;
            ToggleDrawerButton.Height = 34;
            ToggleDrawerButton.HorizontalAlignment = HorizontalAlignment.Right;
            ToggleDrawerIconPath.Data = ThemeVectorIcons.CollapseArrow;
        }

        UpdateThemeButtonLabel();
    }

    private void UpdateThemeButtonLabel()
    {
        ThemeToggleIconPath.Data = _isLightTheme ? ThemeVectorIcons.Moon : ThemeVectorIcons.Sun;
        ThemeToggleLabel.Visibility = _isDrawerCollapsed ? Visibility.Collapsed : Visibility.Visible;
        ThemeToggleLabel.Text = _isLightTheme ? "Тёмная тема" : "Светлая тема";
    }

    // ───────────────────────── События патча ─────────────────────────

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        Log("Antigravity patch запущен.");
        await DetectTargetsAndCheckAsync();
    }

    private async void LanguageChipButton_Click(object sender, RoutedEventArgs e)
        => await SelectTargetAsync(_targetEntries[0]);

    private async void AgyChipButton_Click(object sender, RoutedEventArgs e)
        => await SelectTargetAsync(_targetEntries[1]);

    private async void CheckButton_Click(object sender, RoutedEventArgs e)
    {
        HideBanner();
        Log("Проверка состояния файла…");
        await RefreshStatusAsync(verbose: true);
    }

    private async void PatchButton_Click(object sender, RoutedEventArgs e)
    {
        if (_currentPath is null)
            return;

        string path = _currentPath;
        HideBanner();
        Log("════ Применение патча ════");
        Log($"Файл: {path}");

        _busyText = "Патч…";
        SetBusy(true);

        IProgress<string> progress = new Progress<string>(message => Log(message));
        try
        {
            var result = await Task.Run(() => PatchService.ApplyPatch(path, progress.Report));
            ShowBanner(true,
                $"✔ Патч успешно применён. Заменено вхождений: {result.ReplacedCount}. " +
                $"Бэкап: {System.IO.Path.GetFileName(result.BackupPath)}");
            Log($"Патч применён. Заменено вхождений: {result.ReplacedCount}.", LogLevel.Success);
        }
        catch (Exception ex)
        {
            ShowBanner(false, $"✖ Не удалось применить патч: {ex.Message}");
            Log($"Ошибка: {ex.Message}", LogLevel.Error);
        }

        await RefreshStatusAsync(verbose: false);
    }

    private async void UnpatchButton_Click(object sender, RoutedEventArgs e)
    {
        if (_currentPath is null)
            return;

        string path = _currentPath;
        HideBanner();
        Log("════ Снятие патча ════");
        Log($"Файл: {path}");

        _busyText = "Снятие патча…";
        SetBusy(true);

        IProgress<string> progress = new Progress<string>(message => Log(message));
        try
        {
            var result = await Task.Run(() => PatchService.RemovePatch(path, progress.Report));
            string detail = result.RestoredFromBackup
                ? "Файл восстановлен из резервной копии."
                : $"Выполнена обратная замена вхождений: {result.ReplacedCount}.";

            ShowBanner(true, $"✔ Патч снят. {detail}");
            Log($"Патч снят. {detail}", LogLevel.Success);
        }
        catch (Exception ex)
        {
            ShowBanner(false, $"✖ Не удалось снять патч: {ex.Message}");
            Log($"Ошибка: {ex.Message}", LogLevel.Error);
        }

        await RefreshStatusAsync(verbose: false);
    }

    private async void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Выберите language_server.exe или agy.exe",
            Filter = "Поддерживаемые файлы (*.exe)|language_server*.exe;agy.exe|Исполняемые файлы (*.exe)|*.exe|Все файлы (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false,
        };

        string? initialDirectory = _currentPath is not null
            ? System.IO.Path.GetDirectoryName(_currentPath)
            : PatchService.GetCandidateDirectories().FirstOrDefault(Directory.Exists);

        if (!string.IsNullOrEmpty(initialDirectory) && Directory.Exists(initialDirectory))
            dialog.InitialDirectory = initialDirectory;

        if (dialog.ShowDialog(this) != true)
            return;

        _currentPath = dialog.FileName;
        _status = _knownStatuses.GetValueOrDefault(dialog.FileName);
        HideBanner();
        Log($"Выбран файл: {_currentPath}");

        string fileName = System.IO.Path.GetFileName(_currentPath);
        if (!fileName.StartsWith("language_server", StringComparison.OrdinalIgnoreCase) &&
            !fileName.Equals("agy.exe", StringComparison.OrdinalIgnoreCase))
        {
            Log("Имя файла не похоже на language_server.exe или agy.exe — убедитесь, что выбран правильный файл.", LogLevel.Warn);
        }

        await RefreshStatusAsync(verbose: true);
    }

    private void CopyCurrentPathButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_currentPath))
            return;

        if (TryCopyToClipboard(_currentPath))
        {
            ShowBanner(true, $"✔ Путь скопирован в буфер обмена: {_currentPath}");
            Log($"Скопирован путь: {_currentPath}", LogLevel.Success);
        }
        else
        {
            ShowBanner(false, "✖ Не удалось скопировать путь — буфер обмена занят.");
            Log("Не удалось скопировать путь в буфер обмена.", LogLevel.Error);
        }
    }

    private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
    {
        if (_currentPath is not null)
            OpenPathInExplorer(_currentPath);
    }

    private void OpenPathInExplorer(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"")
                {
                    UseShellExecute = true,
                });
                return;
            }

            string? dir = System.IO.Path.GetDirectoryName(path);
            while (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                dir = System.IO.Path.GetDirectoryName(dir);

            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"")
                {
                    UseShellExecute = true,
                });
                return;
            }

            ShowBanner(false, $"✖ Папка не найдена: {path}");
        }
        catch (Exception ex)
        {
            ShowBanner(false, $"✖ Не удалось открыть проводник: {ex.Message}");
            Log($"Не удалось открыть проводник: {ex.Message}", LogLevel.Error);
        }
    }

    private static bool TryCopyToClipboard(string text)
    {
        for (int i = 0; i < 3; i++)
        {
            try
            {
                Clipboard.SetDataObject(text, true);
                return true;
            }
            catch (ExternalException)
            {
                Thread.Sleep(40);
            }
        }

        return false;
    }

    // ───────────────────────── Поиск и обновление состояния ─────────────────────────

    private async Task DetectTargetsAndCheckAsync()
    {
        _busyText = "Поиск файлов…";
        SetBusy(true);
        Log("Поиск language_server.exe и agy.exe в стандартных местах…");

        (string? LsPath, string? AgyPath) found = (null, null);
        try
        {
            found = await Task.Run(() =>
            {
                string? ls = PatchService.FindLanguageServerExe();
                string agyCandidate = PatchService.GetAgyPath();
                string? agy = File.Exists(agyCandidate) ? agyCandidate : null;
                return (ls, agy);
            });
        }
        catch (Exception ex)
        {
            Log($"Ошибка поиска файлов: {ex.Message}", LogLevel.Error);
        }

        foreach (var target in _targetEntries)
            target.Path = target.Key == "ls" ? found.LsPath : found.AgyPath;

        var available = _targetEntries.Where(t => t.Path is not null).ToList();
        if (available.Count == 0)
        {
            _currentPath = null;
            _status = FileStatus.NotFound;
            Log("Файлы language_server.exe и agy.exe не найдены. Укажите файл вручную кнопкой «Выбрать файл…».", LogLevel.Warn);
            _busyText = null;
            SetBusy(false);
            return;
        }

        foreach (var target in available)
            Log($"Найден {target.Subtitle}: {target.Path}");

        var primary = available.FirstOrDefault(t => t.Key == "ls") ?? available[0];
        _currentPath = primary.Path;
        _status = null;

        var secondary = available.FirstOrDefault(t => !ReferenceEquals(t, primary));
        if (secondary is not null)
            _ = CheckTargetSilentlyAsync(secondary);

        await RefreshStatusAsync(verbose: true);
    }

    private async Task CheckTargetSilentlyAsync(TargetEntry target)
    {
        if (target.Path is null)
            return;

        string path = target.Path;
        try
        {
            var status = await Task.Run(() => PatchService.Check(path));
            if (!string.Equals(target.Path, path, StringComparison.OrdinalIgnoreCase))
                return;

            target.Status = status;
            _knownStatuses[path] = status;

            if (!string.Equals(_currentPath, path, StringComparison.OrdinalIgnoreCase))
            {
                Log(
                    $"{target.DisplayName}: {PatchService.StateName(status.State)} " +
                    $"(ineligible: {status.OriginalCount}, inexigible: {status.PatchedCount}).",
                    LevelForState(status.State));
            }

            UpdateChipVisuals();
        }
        catch (Exception ex)
        {
            target.Status = FileStatus.Error;
            Log($"{target.DisplayName}: ошибка проверки — {ex.Message}", LogLevel.Error);
            UpdateChipVisuals();
        }
    }

    private async Task SelectTargetAsync(TargetEntry target)
    {
        if (_busy)
            return;

        if (target.Path is null)
        {
            Log($"{target.DisplayName}: файл не найден ({target.ExpectedPath}).", LogLevel.Warn);
            return;
        }

        if (string.Equals(_currentPath, target.Path, StringComparison.OrdinalIgnoreCase))
            return;

        _currentPath = target.Path;
        _status = _knownStatuses.GetValueOrDefault(target.Path);
        HideBanner();
        Log($"Выбрана цель: {target.Subtitle} · {target.DisplayName}");
        await RefreshStatusAsync(verbose: true);
    }

    private async Task RefreshStatusAsync(bool verbose)
    {
        if (string.IsNullOrEmpty(_currentPath))
            return;

        string path = _currentPath;
        _busyText = "Проверка…";
        SetBusy(true);

        try
        {
            var inspection = await Task.Run(() => PatchService.Inspect(path));
            if (!string.Equals(path, _currentPath, StringComparison.OrdinalIgnoreCase))
                return;

            _status = inspection.Status;
            _knownStatuses[path] = inspection.Status;
            var target = _targetEntries.FirstOrDefault(t => string.Equals(t.Path, path, StringComparison.OrdinalIgnoreCase));
            if (target is not null)
                target.Status = inspection.Status;

            if (verbose)
            {
                Log(
                    $"Состояние: {PatchService.StateName(inspection.Status.State)} " +
                    $"(ineligible: {inspection.Status.OriginalCount}, inexigible: {inspection.Status.PatchedCount}).",
                    LevelForState(inspection.Status.State));
            }

            if (inspection.RunningServerProcesses.Count > 0)
            {
                Log(
                    $"Запущен языковой сервер: {string.Join(", ", inspection.RunningServerProcesses)}. " +
                    "Закройте Antigravity / Antigravity IDE перед патчем.",
                    LogLevel.Warn);
            }
            else if (inspection.IsLocked && verbose)
            {
                Log("Файл заблокирован другим процессом (возможно, антивирус) — изменение может не удаться.", LogLevel.Warn);
            }

            if (inspection.IsReadOnly && verbose && inspection.Status.State == PatchState.Original)
                Log("Файл доступен только для чтения — патч будет невозможен, пока атрибут не снят.", LogLevel.Warn);
        }
        catch (Exception ex)
        {
            _status = FileStatus.Error;
            _knownStatuses[path] = FileStatus.Error;
            var target = _targetEntries.FirstOrDefault(t => string.Equals(t.Path, path, StringComparison.OrdinalIgnoreCase));
            if (target is not null)
                target.Status = FileStatus.Error;

            Log($"Ошибка проверки файла: {ex.Message}", LogLevel.Error);
        }
        finally
        {
            _busyText = null;
            SetBusy(false);
        }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        BusyBar.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        UpdateUi();
    }

    private void UpdateChipVisuals()
    {
        foreach (var target in _targetEntries)
        {
            bool exists = target.Path is not null && File.Exists(target.Path);
            bool selected = exists && string.Equals(_currentPath, target.Path, StringComparison.OrdinalIgnoreCase);

            target.Button.IsEnabled = !_busy && exists;
            target.Button.SetResourceReference(BackgroundProperty, selected ? "ActiveTabBgBrush" : "ControlBgBrush");
            target.Button.SetResourceReference(BorderBrushProperty, selected ? "ActiveTabBorderBrush" : "ControlBorderBrush");
            target.Button.ToolTip = exists ? target.Path : $"Файл не найден: {target.ExpectedPath}";

            if (!exists)
            {
                target.Dot.Fill = GetStateVisual(PatchState.NotFound).Dot;
                continue;
            }

            FileStatus? status = target.Status;
            if (status is null && target.Path is not null)
                _knownStatuses.TryGetValue(target.Path, out status);

            target.Dot.Fill = GetStateVisual(status?.State ?? PatchState.Unknown).Dot;
        }
    }

    private void UpdateUi()
    {
        UpdateChipVisuals();

        bool hasPath = !string.IsNullOrWhiteSpace(_currentPath);
        PathText.Text = hasPath ? _currentPath! : "Файл не выбран — нажмите «Выбрать файл…»";

        BrowseButton.IsEnabled = !_busy;
        CopyCurrentPathButton.IsEnabled = hasPath;
        OpenFolderButton.IsEnabled = !_busy && hasPath && Directory.Exists(System.IO.Path.GetDirectoryName(_currentPath!));

        var state = _status?.State ?? PatchState.NotFound;

        if (_busy)
        {
            var busyVisual = GetStateVisual(PatchState.Unknown);
            StatusBadge.Background = busyVisual.Background;
            StatusBadge.BorderBrush = (Brush)FindResource("ActiveTabBorderBrush");
            StatusDot.Fill = (Brush)FindResource("AccentSecondaryBrush");
            StatusText.Text = _busyText ?? "Выполняется…";
            StatusText.Foreground = (Brush)FindResource("PrimaryTextBrush");
            CountsText.Text = "Пожалуйста, подождите…";
        }
        else
        {
            var visual = GetStateVisual(state);
            StatusBadge.Background = visual.Background;
            StatusBadge.BorderBrush = visual.Border;
            StatusDot.Fill = visual.Dot;
            StatusText.Text = PatchService.StateName(state);
            StatusText.Foreground = visual.Text;

            CountsText.Text = state switch
            {
                PatchState.Original or PatchState.Patched or PatchState.Mixed when _status is not null =>
                    $"Вхождений «ineligible»: {_status.OriginalCount} · «inexigible»: {_status.PatchedCount} · " +
                    $"размер файла: {FormatSize(_status.FileSize)}",
                PatchState.NotFound => "Файл не найден в стандартных папках — укажите путь вручную.",
                PatchState.Error => "Не удалось прочитать файл — подробности в журнале.",
                _ => "Строка «ineligible» не найдена — возможно, эта версия language_server не поддерживается.",
            };
        }

        CheckButton.IsEnabled = !_busy && hasPath && _status is not null && state is not (PatchState.NotFound or PatchState.Error);
        PatchButton.IsEnabled = !_busy && hasPath && state == PatchState.Original;
        UnpatchButton.IsEnabled = !_busy && hasPath && (state is PatchState.Patched or PatchState.Mixed);
    }

    private void ShowBanner(bool success, string message)
    {
        _lastBannerSuccess = success;
        ResultText.Text = message;
        ApplyBannerColors(success);
        ResultBanner.Visibility = Visibility.Visible;
    }

    private void ApplyBannerColors(bool success)
    {
        var palette = GetBannerPalette(success);
        ResultBanner.Background = palette.Background;
        ResultBanner.BorderBrush = palette.Border;
        ResultText.Foreground = palette.Text;
    }

    private void HideBanner()
    {
        _lastBannerSuccess = null;
        ResultBanner.Visibility = Visibility.Collapsed;
    }

    // ───────────────────────── Журнал ─────────────────────────

    private void Log(string message, LogLevel level = LogLevel.Info)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => Log(message, level));
            return;
        }

        var paragraph = new Paragraph
        {
            Margin = new Thickness(0, 0, 0, 2),
            Tag = level,
        };

        paragraph.Inlines.Add(new Run($"[{DateTime.Now:HH:mm:ss}] ") { Foreground = GetLogTimestampBrush() });
        paragraph.Inlines.Add(new Run(message) { Foreground = GetLogBrush(level) });

        LogBox.Document.Blocks.Add(paragraph);

        while (LogBox.Document.Blocks.Count > MaxLogEntries)
            LogBox.Document.Blocks.Remove(LogBox.Document.Blocks.FirstBlock);

        LogBox.ScrollToEnd();
    }

    private void RefreshLogColors()
    {
        if (LogBox?.Document is null)
            return;

        var timestampBrush = GetLogTimestampBrush();
        foreach (var block in LogBox.Document.Blocks)
        {
            if (block is not Paragraph p)
                continue;

            var level = p.Tag is LogLevel l ? l : LogLevel.Info;
            var messageBrush = GetLogBrush(level);
            int idx = 0;
            foreach (var inline in p.Inlines)
            {
                inline.Foreground = idx == 0 ? timestampBrush : messageBrush;
                idx++;
            }
        }
    }

    // ───────────────────────── Вспомогательные методы ─────────────────────────

    private StateVisual GetStateVisual(PatchState state)
        => (_isLightTheme ? LightStateVisuals : DarkStateVisuals)[state];

    private BannerPalette GetBannerPalette(bool success)
        => _isLightTheme
            ? (success ? LightBannerSuccess : LightBannerError)
            : (success ? DarkBannerSuccess : DarkBannerError);

    private Brush GetLogTimestampBrush() => _isLightTheme ? LightLogTimestamp : DarkLogTimestamp;

    private Brush GetLogBrush(LogLevel level) => _isLightTheme
        ? level switch
        {
            LogLevel.Success => LightLogSuccess,
            LogLevel.Warn => LightLogWarn,
            LogLevel.Error => LightLogError,
            _ => LightLogInfo,
        }
        : level switch
        {
            LogLevel.Success => DarkLogSuccess,
            LogLevel.Warn => DarkLogWarn,
            LogLevel.Error => DarkLogError,
            _ => DarkLogInfo,
        };

    private static LogLevel LevelForState(PatchState state) => state switch
    {
        PatchState.Patched => LogLevel.Success,
        PatchState.Mixed or PatchState.Unknown => LogLevel.Warn,
        PatchState.NotFound or PatchState.Error => LogLevel.Error,
        _ => LogLevel.Info,
    };

    private static string FormatSize(long bytes)
    {
        var culture = CultureInfo.CurrentCulture;
        if (bytes >= 1024L * 1024 * 1024)
            return (bytes / (1024d * 1024 * 1024)).ToString("0.00", culture) + " ГБ";
        if (bytes >= 1024L * 1024)
            return (bytes / (1024d * 1024)).ToString("0.0", culture) + " МБ";
        if (bytes >= 1024)
            return (bytes / 1024d).ToString("0.0", culture) + " КБ";
        return bytes + " Б";
    }

    private static Brush CreateBrush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)!);
        brush.Freeze();
        return brush;
    }
}
