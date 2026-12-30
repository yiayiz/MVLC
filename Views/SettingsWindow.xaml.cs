using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using Mvlc.Models;
using Mvlc.Services;

namespace Mvlc.Views;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _s;
    private bool _loading = true;
    private readonly Dictionary<string, string> _pendingHotkeys = new();
    private string? _capturingAction;
    private Button? _capturingButton;
    private string _capturingOriginal = "";

    private Brush OkBrush => TryFindResource("TealBrush") as Brush ?? Brushes.Teal;
    private Brush DangerBrush => TryFindResource("DangerBrush") as Brush ?? Brushes.IndianRed;
    private Brush MutedBrush => TryFindResource("MutedBrush") as Brush ?? Brushes.Gray;

    public SettingsWindow()
    {
        InitializeComponent();
        _s = SettingsService.Current;
        LoadValues();
        BuildHotkeyList();
        _loading = false;
        NavList.SelectedIndex = 0;

        ChangelogText.Text = Changelog.BuildDisplayText();
        AboutVersionText.Text = $"MVLC  v{AppInfo.Version}";
        AboutConfigText.Text = $"配置文件目录：{AppInfo.ConfigDir}";
        UpdateSecurityUi();
        _ = LoadMpvVersionAsync();
    }

    private void LoadValues()
    {
        LayoutCombo.ItemsSource = LayoutPresets.All;
        LayoutCombo.SelectedValue = _s.DefaultLayoutId;
        if (LayoutCombo.SelectedIndex < 0) LayoutCombo.SelectedIndex = 0;

        bool themeSet = false;
        foreach (ComboBoxItem item in ThemeCombo.Items)
        {
            if (string.Equals(item.Tag as string, _s.Theme, StringComparison.OrdinalIgnoreCase))
            {
                ThemeCombo.SelectedItem = item;
                themeSet = true;
                break;
            }
        }
        if (!themeSet) ThemeCombo.SelectedIndex = 0;

        bool topSet = false;
        foreach (ComboBoxItem item in TopmostCombo.Items)
        {
            if (string.Equals(item.Tag as string, _s.TopmostMode, StringComparison.OrdinalIgnoreCase))
            {
                TopmostCombo.SelectedItem = item;
                topSet = true;
                break;
            }
        }
        if (!topSet) TopmostCombo.SelectedIndex = 3;
        LoopNoNextCheck.IsChecked = _s.LoopWhenNoNext;
        bool hideSet = false;
        foreach (ComboBoxItem item in OverlayHideCombo.Items)
        {
            if (string.Equals(item.Tag as string, _s.OverlayAutoHideSeconds.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                OverlayHideCombo.SelectedItem = item;
                hideSet = true;
                break;
            }
        }
        if (!hideSet) OverlayHideCombo.SelectedIndex = 3;

        RestoreLayoutCheck.IsChecked = _s.RestoreLastLayout;
        VolumeSlider.Value = Math.Clamp(_s.DefaultVolume, 0, 100);
        VolumeValueText.Text = ((int)VolumeSlider.Value).ToString();
        AutoNextCheck.IsChecked = _s.AutoPlayNext;
        ApplySpeedAllCheck.IsChecked = _s.ApplySpeedToAll;
        bool closeActionSet = false;
        foreach (ComboBoxItem item in CloseActionCombo.Items)
        {
            if (string.Equals(item.Tag as string, _s.NormalizedCloseAction(), StringComparison.OrdinalIgnoreCase))
            {
                CloseActionCombo.SelectedItem = item;
                closeActionSet = true;
                break;
            }
        }
        if (!closeActionSet) CloseActionCombo.SelectedIndex = 0;
        SubAutoCheck.IsChecked = _s.SubtitleAutoLoad;
        ShowAllFilesCheck.IsChecked = _s.ShowAllFiles;
        ScreenshotBox.Text = _s.ScreenshotDir;
        SpeedPresetsBox.Text = string.Join(",", _s.NormalizedSpeedPresets().Select(p => p.ToString("0.##", CultureInfo.InvariantCulture)));

        bool hwdecSet = false;
        foreach (ComboBoxItem item in HwdecCombo.Items)
        {
            if (string.Equals(item.Tag as string, _s.Hwdec, StringComparison.OrdinalIgnoreCase))
            {
                HwdecCombo.SelectedItem = item;
                hwdecSet = true;
                break;
            }
        }
        if (!hwdecSet) HwdecCombo.SelectedIndex = 0;

        bool gpuSet = false;
        foreach (ComboBoxItem item in GpuModeCombo.Items)
        {
            if (string.Equals(item.Tag as string, _s.GpuMode, StringComparison.OrdinalIgnoreCase))
            {
                GpuModeCombo.SelectedItem = item;
                gpuSet = true;
                break;
            }
        }
        if (!gpuSet) GpuModeCombo.SelectedIndex = 0;

        VideoPluginCheck.IsChecked = _s.VideoPluginEnabled;
        FfmpegBox.Text = string.IsNullOrWhiteSpace(_s.FfmpegPath) ? AppSettings.DefaultFfmpegPath : _s.FfmpegPath;
        HidePreviewFolderCheck.IsChecked = _s.HidePreviewFolder;
        int scale = _s.GridScale >= 10 && _s.GridScale <= 100 ? _s.GridScale : GridPreviewService.DefaultScale;
        bool scaleSet = false;
        foreach (ComboBoxItem item in GridScaleCombo.Items)
        {
            if (string.Equals(item.Tag as string, scale.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                GridScaleCombo.SelectedItem = item;
                scaleSet = true;
                break;
            }
        }
        if (!scaleSet) GridScaleCombo.SelectedIndex = 1;
        UpdateFfmpegStatus();
    }

    private void NavList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        int i = NavList.SelectedIndex;
        GeneralPanel.Visibility = i == 0 ? Visibility.Visible : Visibility.Collapsed;
        PlaybackPanel.Visibility = i == 1 ? Visibility.Visible : Visibility.Collapsed;
        PluginPanel.Visibility = i == 2 ? Visibility.Visible : Visibility.Collapsed;
        HotkeyPanel.Visibility = i == 3 ? Visibility.Visible : Visibility.Collapsed;
        SecurityPanel.Visibility = i == 4 ? Visibility.Visible : Visibility.Collapsed;
        ChangelogPanel.Visibility = i == 5 ? Visibility.Visible : Visibility.Collapsed;
        AboutPanel.Visibility = i == 6 ? Visibility.Visible : Visibility.Collapsed;
    }

    // ================= 插件 =================

    private void FfmpegBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading) return;
        UpdateFfmpegStatus();
    }

    private void UpdateFfmpegStatus()
    {
        var found = GridPreviewService.FindFfmpeg(FfmpegBox.Text);
        if (found != null)
        {
            FfmpegStatusText.Foreground = OkBrush;
            FfmpegStatusText.Text = "✓ ffmpeg 就绪：" + found;
            FfmpegStatusText.ToolTip = found;
        }
        else
        {
            FfmpegStatusText.Foreground = DangerBrush;
            FfmpegStatusText.Text = "未找到 ffmpeg.exe：请点「选择…」指定，或把 ffmpeg.exe 放到程序目录 / PATH";
            FfmpegStatusText.ToolTip = null;
        }
    }

    private void BrowseFfmpeg_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "选择 ffmpeg.exe",
            Filter = "ffmpeg.exe|ffmpeg.exe|可执行文件|*.exe|所有文件|*.*"
        };
        try
        {
            var current = FfmpegBox.Text.Trim();
            if (current.Length > 0 && Directory.Exists(Path.GetDirectoryName(current)))
                dlg.InitialDirectory = Path.GetDirectoryName(current);
        }
        catch { }
        if (dlg.ShowDialog(this) == true)
        {
            FfmpegBox.Text = dlg.FileName;
            UpdateFfmpegStatus();
        }
    }

    private void DetectFfmpeg_Click(object sender, RoutedEventArgs e)
    {
        var found = GridPreviewService.FindFfmpeg("");
        if (found != null)
        {
            FfmpegBox.Text = found;
            UpdateFfmpegStatus();
        }
        else
        {
            FfmpegStatusText.Foreground = DangerBrush;
            FfmpegStatusText.Text = "自动检测未找到 ffmpeg.exe（已检查默认路径、程序目录、PATH 和注册表）";
            FfmpegStatusText.ToolTip = null;
        }
    }

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (VolumeValueText != null) VolumeValueText.Text = ((int)e.NewValue).ToString();
    }

    private void BrowseScreenshot_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "选择截图保存目录" };
        if (Directory.Exists(ScreenshotBox.Text)) dlg.InitialDirectory = ScreenshotBox.Text;
        if (dlg.ShowDialog(this) == true) ScreenshotBox.Text = dlg.FolderName;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        var presets = new List<double>();
        var parts = SpeedPresetsBox.Text.Split(new[] { ',', '，', ' ', ';', '；' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var part in parts)
        {
            if (!double.TryParse(part.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || v < 0.1 || v > 16)
            {
                MessageBox.Show(this, $"倍速预设「{part}」无效，请输入 0.1 到 16 之间的数字，用逗号分隔。", "MVLC", MessageBoxButton.OK, MessageBoxImage.Warning);
                NavList.SelectedIndex = 1;
                SpeedPresetsBox.Focus();
                return;
            }
            presets.Add(v);
        }
        if (presets.Count == 0)
        {
            MessageBox.Show(this, "倍速预设不能为空。", "MVLC", MessageBoxButton.OK, MessageBoxImage.Warning);
            NavList.SelectedIndex = 1;
            return;
        }

        _s.DefaultLayoutId = LayoutCombo.SelectedValue as string ?? "4h";
        _s.Theme = (ThemeCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? ThemeService.Dark;
        _s.TopmostMode = (TopmostCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "Fullscreen";
        _s.LoopWhenNoNext = LoopNoNextCheck.IsChecked == true;
        if (int.TryParse((OverlayHideCombo.SelectedItem as ComboBoxItem)?.Tag as string, out var hideSecs)) _s.OverlayAutoHideSeconds = hideSecs;
        _s.RestoreLastLayout = RestoreLayoutCheck.IsChecked == true;
        _s.DefaultVolume = (int)Math.Round(VolumeSlider.Value);
        _s.AutoPlayNext = AutoNextCheck.IsChecked == true;
        _s.ApplySpeedToAll = ApplySpeedAllCheck.IsChecked == true;
        _s.CloseAction = (CloseActionCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "Taskbar";
        _s.Hwdec = (HwdecCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "auto-safe";
        _s.GpuMode = (GpuModeCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "auto";
        _s.ScreenshotDir = ScreenshotBox.Text.Trim();
        _s.SubtitleAutoLoad = SubAutoCheck.IsChecked == true;
        _s.ShowAllFiles = ShowAllFilesCheck.IsChecked == true;
        _s.SpeedPresets = presets.Distinct().OrderBy(x => x).ToList();
        _s.VideoPluginEnabled = VideoPluginCheck.IsChecked == true;
        _s.FfmpegPath = FfmpegBox.Text.Trim();
        _s.HidePreviewFolder = HidePreviewFolderCheck.IsChecked == true;
        if (int.TryParse((GridScaleCombo.SelectedItem as ComboBoxItem)?.Tag as string, out var gridScale) && gridScale >= 10 && gridScale <= 100)
            _s.GridScale = gridScale;
        else
            _s.GridScale = GridPreviewService.DefaultScale;
        if (_pendingHotkeys.Count > 0)
        {
            _s.Hotkeys = new Dictionary<string, string>(_pendingHotkeys);
        }
        SettingsService.Save();
        ThemeService.Apply(_s.Theme);
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void Close_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    // ================= 快捷键编辑 =================

    private string EffectiveGesture(string actionId)
    {
        if (_pendingHotkeys.TryGetValue(actionId, out var g)) return g;
        return HotkeyService.GetGesture(actionId);
    }

    private void BuildHotkeyList()
    {
        HotkeyListPanel.Children.Clear();
        string? lastGroup = null;
        foreach (var action in HotkeyService.Actions)
        {
            if (action.Group != lastGroup)
            {
                lastGroup = action.Group;
                HotkeyListPanel.Children.Add(new TextBlock
                {
                    Text = action.Group,
                    Foreground = MutedBrush,
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, HotkeyListPanel.Children.Count == 0 ? 0 : 10, 0, 6)
                });
            }
            var row = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var name = new TextBlock
            {
                Text = action.Name,
                Foreground = TryFindResource("TextBrush") as Brush ?? Brushes.White,
                FontSize = 12.5,
                VerticalAlignment = VerticalAlignment.Center
            };
            var btn = new Button
            {
                Content = EffectiveGesture(action.Id),
                Style = (Style)FindResource("DarkButton"),
                MinWidth = 130,
                Padding = new Thickness(10, 4, 10, 4),
                Tag = action.Id,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            btn.Click += HotkeyBtn_Click;
            Grid.SetColumn(name, 0);
            Grid.SetColumn(btn, 1);
            row.Children.Add(name);
            row.Children.Add(btn);
            HotkeyListPanel.Children.Add(row);
        }
    }

    private void HotkeyBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string actionId) return;
        CancelCapture();
        _capturingAction = actionId;
        _capturingButton = btn;
        _capturingOriginal = btn.Content as string ?? "";
        btn.Content = "按下新快捷键…";
        btn.Focus();
    }

    private void CancelCapture()
    {
        if (_capturingButton != null && _capturingAction != null)
        {
            _capturingButton.Content = _capturingOriginal;
        }
        _capturingAction = null;
        _capturingButton = null;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_capturingAction == null) return;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
        {
            CancelCapture();
            return;
        }
        var gesture = HotkeyService.GestureFromKey(key, Keyboard.Modifiers);
        if (string.IsNullOrEmpty(gesture)) return;

        foreach (var a in HotkeyService.Actions)
        {
            if (a.Id == _capturingAction) continue;
            if (string.Equals(EffectiveGesture(a.Id), gesture, StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(this, $"快捷键「{gesture}」已被「{a.Name}」占用，请换一个。", "MVLC", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
        }
        _pendingHotkeys[_capturingAction] = gesture;
        if (_capturingButton != null) _capturingButton.Content = gesture;
        _capturingAction = null;
        _capturingButton = null;
    }

    private void ResetHotkeys_Click(object sender, RoutedEventArgs e)
    {
        CancelCapture();
        _pendingHotkeys.Clear();
        foreach (var a in HotkeyService.Actions) _pendingHotkeys[a.Id] = a.DefaultGesture;
        BuildHotkeyList();
    }

    // ================= 安全 =================

    private void UpdateSecurityUi()
    {
        bool enabled = PasswordService.IsEnabled;
        PwdStatusText.Text = enabled ? "当前状态：已启用启动密码" : "当前状态：未设置启动密码（默认）";
        PwdStatusText.Foreground = enabled ? OkBrush : MutedBrush;
        CurrentPwdPanel.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        DisablePwdBtn.IsEnabled = enabled;
    }

    private void SavePwd_Click(object sender, RoutedEventArgs e)
    {
        if (PasswordService.IsEnabled && !PasswordService.Verify(CurrentPwdBox.Password))
        {
            PwdMessageText.Foreground = DangerBrush;
            PwdMessageText.Text = "当前密码不正确";
            return;
        }
        var np = NewPwdBox.Password;
        if (string.IsNullOrEmpty(np))
        {
            PwdMessageText.Foreground = DangerBrush;
            PwdMessageText.Text = "请输入新密码";
            return;
        }
        if (np != ConfirmPwdBox.Password)
        {
            PwdMessageText.Foreground = DangerBrush;
            PwdMessageText.Text = "两次输入的新密码不一致";
            return;
        }
        PasswordService.SetPassword(np);
        CurrentPwdBox.Clear();
        NewPwdBox.Clear();
        ConfirmPwdBox.Clear();
        UpdateSecurityUi();
        PwdMessageText.Foreground = OkBrush;
        PwdMessageText.Text = "已保存启动密码，下次启动生效";
    }

    private void DisablePwd_Click(object sender, RoutedEventArgs e)
    {
        if (!PasswordService.IsEnabled) return;
        if (!PasswordService.Verify(CurrentPwdBox.Password))
        {
            PwdMessageText.Foreground = DangerBrush;
            PwdMessageText.Text = "当前密码不正确";
            return;
        }
        PasswordService.Disable();
        CurrentPwdBox.Clear();
        NewPwdBox.Clear();
        ConfirmPwdBox.Clear();
        UpdateSecurityUi();
        PwdMessageText.Foreground = OkBrush;
        PwdMessageText.Text = "已关闭启动密码";
    }

    private void OpenConfigDir_Click(object sender, RoutedEventArgs e) => OpenFolder(AppInfo.ConfigDir);

    private void OpenAppDir_Click(object sender, RoutedEventArgs e) => OpenFolder(AppContext.BaseDirectory);

    private static void OpenFolder(string dir)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warn("打开目录失败: " + ex.Message);
        }
    }

    private async Task LoadMpvVersionAsync()
    {
        try
        {
            var exe = AppInfo.MpvExePath;
            if (exe == null)
            {
                AboutMpvText.Text = "播放内核：未找到 mpv.exe";
                return;
            }
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            psi.ArgumentList.Add("--version");
            using var p = Process.Start(psi);
            if (p == null) return;
            var line = await p.StandardOutput.ReadLineAsync();
            await p.WaitForExitAsync();
            AboutMpvText.Text = "播放内核：" + (line ?? "mpv");
        }
        catch (Exception ex)
        {
            AboutMpvText.Text = "播放内核：mpv（读取版本失败：" + ex.Message + "）";
        }
    }
}
