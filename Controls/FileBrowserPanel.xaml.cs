using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Mvlc.Services;
using Mvlc.Views;

namespace Mvlc.Controls;

public sealed class FileEntry : INotifyPropertyChanged
{
    public string Name { get; init; } = "";
    /// <summary>本地/UNC 完整路径，或 WebDAV 播放地址（带凭据），或 WebDAV 文件夹相对路径</summary>
    public string FullPath { get; init; } = "";
    public bool IsFolder { get; init; }
    public bool IsVideo { get; init; }
    public string SizeText { get; init; } = "";
    public long Size { get; init; }
    public string Glyph { get; init; } = "";
    public Brush GlyphBrush { get; init; } = Brushes.Gray;
    /// <summary>已解析到的缩略图文件路径（后台批量解析，UI 线程按需解码）。</summary>
    public string? ThumbPath { get; set; }

    private ImageSource? _thumbnail;
    public ImageSource? Thumbnail
    {
        get => _thumbnail;
        set
        {
            _thumbnail = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ThumbVisibility));
            OnPropertyChanged(nameof(GlyphVisibility));
        }
    }

    public Visibility ThumbVisibility => _thumbnail != null ? Visibility.Visible : Visibility.Collapsed;
    public Visibility GlyphVisibility => _thumbnail != null ? Visibility.Collapsed : Visibility.Visible;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? n = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

public partial class FileBrowserPanel : UserControl, INotifyPropertyChanged
{
    private enum BrowseMode { Local, Smb, WebDav }

    private const string FavDragFormat = "MvlcFavItem";

    private ObservableCollection<FileEntry> _entries = new();
    private Dictionary<string, FileEntry> _entryIndex = new(StringComparer.OrdinalIgnoreCase);
    private BrowseMode _mode = BrowseMode.Local;
    private NetworkBinding? _netBinding;
    private string _currentDir = "";
    private string _webdavPath = "/";
    private string _viewMode = "list";
    private int _navToken;
    private Point _dragStart;
    private bool _dragArmed;
    private FavoriteItem? _favDragItem;
    private Point _favDragStart;
    private bool _favDragArmed;
    private FavoriteGroup? _favDragGroup;
    private Point _favGroupDragStart;
    private bool _favGroupDragArmed;
    private double _listThumbHeight = 36;
    private double _thumbWidth = 96;
    private bool _hidePreviewFolder = true;

    public event Action<string>? FileActivated;
    public event Action? CollapseRequested;
    public event Action<string>? Toast;
    public event Action<FavoriteGroup>? GroupPlayRequested;
    /// <summary>文件列表选中项变化：(名称, 大小, 路径)，没有选中时为 null。</summary>
    public event Action<string?, long, string?>? SelectionInfoChanged;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void RaiseProps(params string[] names)
    {
        foreach (var n in names) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    }

    public double ListThumbHeight
    {
        get => _listThumbHeight;
        set
        {
            if (Math.Abs(_listThumbHeight - value) < 0.01) return;
            _listThumbHeight = value;
            RaiseProps(nameof(ListThumbHeight), nameof(ListThumbWidth));
        }
    }

    public double ListThumbWidth => Math.Round(_listThumbHeight * 16.0 / 9.0);

    public double ThumbWidth
    {
        get => _thumbWidth;
        set
        {
            if (Math.Abs(_thumbWidth - value) < 0.01) return;
            _thumbWidth = value;
            RaiseProps(nameof(ThumbWidth), nameof(ThumbHeight), nameof(ThumbCellWidth), nameof(ThumbCellHeight));
        }
    }

    public double ThumbHeight => Math.Round(_thumbWidth * 9.0 / 16.0);
    public double ThumbCellWidth => Math.Max(60, _thumbWidth + 4);
    public double ThumbCellHeight => ThumbHeight + 42;

    public string CurrentDirectory => _currentDir;

    public FileBrowserPanel()
    {
        InitializeComponent();
        _listThumbHeight = Math.Clamp(SettingsService.Current.FileListThumbHeight, 28, 120);
        _thumbWidth = Math.Clamp(SettingsService.Current.FileThumbWidth, 64, 320);
        FileList.ItemsSource = _entries;
        ThumbList.ItemsSource = _entries;
        FavGroupsControl.ItemsSource = FavoritesService.Groups;
        NetList.ItemsSource = NetworkService.Bindings;
        ShowAllCheck.IsChecked = SettingsService.Current.ShowAllFiles;
        _hidePreviewFolder = SettingsService.Current.HidePreviewFolder;
        BuildQuickButtons();
        ApplyViewMode(SettingsService.Current.FileViewMode, persist: false);
        UpdateTabVisual();
        ThemeService.ThemeChanged += OnThemeChanged;
        PreviewService.Ready += OnThumbReady;
        Loaded += (_, _) =>
        {
            if (string.IsNullOrEmpty(_currentDir) && _mode == BrowseMode.Local)
            {
                var last = SettingsService.Current.LastDirectory;
                Navigate(Directory.Exists(last) ? last : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            }
        };
    }

    private Brush ThemeBrush(string key) => TryFindResource(key) as Brush ?? Brushes.Gray;

    private void OnThemeChanged()
    {
        if (Dispatcher.CheckAccess()) { Reload(); UpdateTabVisual(); }
        else Dispatcher.BeginInvoke(new Action(() => { Reload(); UpdateTabVisual(); }));
    }

    private void OnThumbReady(string mediaPath, string thumbPath)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!_entryIndex.TryGetValue(mediaPath, out var entry)) return;
            entry.ThumbPath = thumbPath;
            _ = LoadThumbIntoAsync(entry, thumbPath);
        }));
    }

    private async Task LoadThumbIntoAsync(FileEntry entry, string thumbPath)
    {
        var img = await Task.Run(() => LoadThumb(thumbPath));
        if (img != null) entry.Thumbnail = img;
    }

    private static ImageSource? LoadThumb(string path)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 192;
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    private void BuildQuickButtons()
    {
        void Add(string label, string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            var b = new Button
            {
                Content = label,
                Style = (Style)FindResource("ToolButton"),
                FontSize = 11,
                Padding = new Thickness(6, 3, 6, 3),
                Margin = new Thickness(0, 0, 3, 0),
                ToolTip = path
            };
            b.Click += (_, _) => Navigate(path);
            QuickPanel.Children.Add(b);
        }

        Add("桌面", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        Add("视频", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos));
        Add("下载", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
        Add("图片", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
        Add("音乐", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic));
        Add("文档", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        try
        {
            foreach (var d in DriveInfo.GetDrives())
            {
                if (!d.IsReady) continue;
                Add(d.Name.TrimEnd('\\'), d.RootDirectory.FullName);
            }
        }
        catch { }
    }

    public void ApplySettings()
    {
        var showAll = SettingsService.Current.ShowAllFiles;
        bool hideChanged = _hidePreviewFolder != SettingsService.Current.HidePreviewFolder;
        _hidePreviewFolder = SettingsService.Current.HidePreviewFolder;
        if (ShowAllCheck.IsChecked != showAll)
        {
            ShowAllCheck.IsChecked = showAll;
            Reload();
        }
        else if (hideChanged)
        {
            Reload();
        }
        if (!string.Equals(_viewMode, SettingsService.Current.FileViewMode, StringComparison.OrdinalIgnoreCase))
        {
            ApplyViewMode(SettingsService.Current.FileViewMode, persist: false);
        }
    }

    // ================= 导航 =================

    public void Navigate(string dir)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(dir)) return;
            dir = dir.Trim().Trim('"');
            if (dir.StartsWith(@"\\", StringComparison.Ordinal))
            {
                _mode = BrowseMode.Smb;
                _netBinding = NetworkService.Bindings.FirstOrDefault(b =>
                    string.Equals(b.Type, "smb", StringComparison.OrdinalIgnoreCase) &&
                    dir.StartsWith(NetworkService.NormalizeUnc(b.Address), StringComparison.OrdinalIgnoreCase));
                _currentDir = dir.TrimEnd('\\');
                PathBox.Text = _currentDir;
                Reload();
                return;
            }
            dir = Path.GetFullPath(dir);
            if (!Directory.Exists(dir)) return;
            _mode = BrowseMode.Local;
            _netBinding = null;
            _currentDir = dir;
            PathBox.Text = dir;
            SettingsService.Current.LastDirectory = dir;
            Reload();
        }
        catch (Exception ex)
        {
            Log.Warn("导航失败: " + ex.Message);
        }
    }

    public void NavigateWebDav(NetworkBinding b, string relPath)
    {
        _mode = BrowseMode.WebDav;
        _netBinding = b;
        var p = "/" + (relPath ?? "").Trim('/');
        if (p.Length > 1) p = p.TrimEnd('/');
        _webdavPath = p;
        PathBox.Text = "webdav://" + b.Name + p;
        Reload();
    }

    private void Reload()
    {
        _ = ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        int token = ++_navToken;
        var folderBrush = ThemeBrush("FolderBrush");
        var videoBrush = ThemeBrush("VideoBrush");
        var audioBrush = ThemeBrush("AudioBrush");
        var fileBrush = ThemeBrush("FileBrush");
        bool showAll = ShowAllCheck.IsChecked == true;
        bool hideCache = SettingsService.Current.HidePreviewFolder;
        var mode = _mode;
        var dir = _currentDir;
        var webdavPath = _webdavPath;
        var binding = _netBinding;

        SetEntries(new List<FileEntry>());
        CountText.Text = "加载中…";

        List<FileEntry> result;
        try
        {
            if (mode == BrowseMode.WebDav && binding != null)
            {
                var list = await NetworkService.ListWebDavAsync(binding, webdavPath).ConfigureAwait(true);
                if (token != _navToken) return;
                result = new List<FileEntry>();
                foreach (var e in list)
                {
                    if (e.IsFolder)
                    {
                        result.Add(new FileEntry { Name = e.Name, FullPath = e.Path, IsFolder = true, Glyph = "\uE8B7", GlyphBrush = folderBrush });
                    }
                    else if (showAll || MediaTypes.IsPlayableFile(e.Name))
                    {
                        var url = NetworkService.BuildWebDavPlayUrl(binding, e.Path);
                        result.Add(MakeFileEntry(e.Name, url, e.Size, folderBrush, videoBrush, audioBrush, fileBrush));
                    }
                }
            }
            else
            {
                result = await Task.Run(() => BuildEntries(mode, dir, binding, showAll, hideCache, folderBrush, videoBrush, audioBrush, fileBrush, token));
            }
        }
        catch (Exception ex)
        {
            Log.Warn("读取目录失败: " + ex.Message);
            if (token == _navToken)
            {
                CountText.Text = "读取失败：" + ex.Message;
                Toast?.Invoke("读取失败：" + ex.Message);
            }
            return;
        }
        if (token != _navToken) return;
        SetEntries(result);
        int folderCount = result.Count(e => e.IsFolder);
        CountText.Text = $"{folderCount} 个文件夹 · {result.Count - folderCount} 个文件";
        _ = LoadThumbnailsAsync(token);
    }

    /// <summary>在后台线程读取目录（本地 / SMB）并批量解析缩略图路径，避免大目录阻塞界面。</summary>
    private List<FileEntry> BuildEntries(BrowseMode mode, string dir, NetworkBinding? binding, bool showAll, bool hideCache,
        Brush folderBrush, Brush videoBrush, Brush audioBrush, Brush fileBrush, int token)
    {
        var list = new List<FileEntry>();
        if (mode == BrowseMode.Local)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return list;
            var di = new DirectoryInfo(dir);
            var dirs = di.GetDirectories()
                .Where(d => !(hideCache && GridPreviewService.IsCacheFolderName(d.Name)))
                .Where(d => !(d.Attributes.HasFlag(FileAttributes.System) && d.Attributes.HasFlag(FileAttributes.Hidden)))
                .OrderBy(d => d.Name, Comparer<string>.Create(MediaTypes.NaturalCompare))
                .ToList();
            foreach (var d in dirs)
            {
                if (token != _navToken) return list;
                list.Add(new FileEntry { Name = d.Name, FullPath = d.FullName, IsFolder = true, Glyph = "\uE8B7", GlyphBrush = folderBrush });
            }
            var files = di.GetFiles()
                .Where(f => showAll || MediaTypes.IsPlayableFile(f.Name))
                .OrderBy(f => f.Name, Comparer<string>.Create(MediaTypes.NaturalCompare))
                .ToList();
            foreach (var f in files) list.Add(MakeFileEntry(f.Name, f.FullName, f.Length, folderBrush, videoBrush, audioBrush, fileBrush));
            AttachThumbPaths(dir, list);
        }
        else if (mode == BrowseMode.Smb)
        {
            if (string.IsNullOrEmpty(dir)) return list;
            if (binding != null) NetworkService.ConnectSmb(binding, out _);
            if (!NetworkService.IsServerRoot(dir) && !Directory.Exists(dir))
                throw new IOException("无法访问：" + dir);
            var entries = NetworkService.ListSmb(binding ?? new NetworkBinding(), dir);
            foreach (var e in entries)
            {
                if (token != _navToken) return list;
                if (e.IsFolder)
                {
                    if (hideCache && GridPreviewService.IsCacheFolderName(e.Name)) continue;
                    list.Add(new FileEntry { Name = e.Name, FullPath = e.Path, IsFolder = true, Glyph = "\uE8B7", GlyphBrush = folderBrush });
                }
                else if (showAll || MediaTypes.IsPlayableFile(e.Name))
                {
                    list.Add(MakeFileEntry(e.Name, e.Path, e.Size, folderBrush, videoBrush, audioBrush, fileBrush));
                }
            }
            if (!NetworkService.IsServerRoot(dir)) AttachThumbPaths(dir, list);
        }
        return list;
    }

    private static void AttachThumbPaths(string dir, List<FileEntry> list)
    {
        var videos = list.Where(e => !e.IsFolder && e.IsVideo && !e.FullPath.Contains("://", StringComparison.Ordinal)).ToList();
        if (videos.Count == 0) return;
        var map = PreviewService.BuildThumbnailMap(dir, videos.Select(v => v.Name));
        foreach (var v in videos)
        {
            if (map.TryGetValue(v.Name, out var thumb)) v.ThumbPath = thumb;
        }
    }

    private void SetEntries(List<FileEntry> list)
    {
        var oc = new ObservableCollection<FileEntry>(list);
        _entries = oc;
        _entryIndex = new Dictionary<string, FileEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in list)
        {
            if (!e.IsFolder) _entryIndex[e.FullPath] = e;
        }
        FileList.ItemsSource = oc;
        ThumbList.ItemsSource = oc;
    }

    private static FileEntry MakeFileEntry(string name, string fullPath, long size, Brush folderBrush, Brush videoBrush, Brush audioBrush, Brush fileBrush)
    {
        string glyph;
        Brush brush;
        bool isVideo = MediaTypes.IsVideoFile(name);
        if (isVideo) { glyph = "\uE714"; brush = videoBrush; }
        else if (MediaTypes.IsAudioFile(name)) { glyph = "\uE8D6"; brush = audioBrush; }
        else if (MediaTypes.IsSubtitleFile(name)) { glyph = "\uE8A5"; brush = fileBrush; }
        else { glyph = "\uE7C3"; brush = fileBrush; }
        return new FileEntry
        {
            Name = name,
            FullPath = fullPath,
            IsFolder = false,
            IsVideo = isVideo,
            Size = size,
            SizeText = MediaTypes.FormatSize(size),
            Glyph = glyph,
            GlyphBrush = brush
        };
    }

    /// <summary>后台分批解码已有缩略图（_previewimg\视频名.mini.jpg，没有就退回九宫格大图），不做任何后台生成。</summary>
    private async Task LoadThumbnailsAsync(int token)
    {
        var items = _entries.Where(e => !e.IsFolder && e.IsVideo && !string.IsNullOrEmpty(e.ThumbPath)).ToList();
        if (items.Count == 0) return;
        const int batch = 16;
        for (int i = 0; i < items.Count; i += batch)
        {
            if (token != _navToken) return;
            var chunk = items.GetRange(i, Math.Min(batch, items.Count - i));
            var decoded = await Task.Run(() =>
            {
                var list = new List<(FileEntry Entry, ImageSource Image)>();
                foreach (var e in chunk)
                {
                    var img = LoadThumb(e.ThumbPath!);
                    if (img != null) list.Add((e, img));
                }
                return list;
            });
            if (token != _navToken) return;
            foreach (var (entry, img) in decoded) entry.Thumbnail = img;
            await Task.Yield();
        }
    }

    // ================= 视图切换 =================

    private void ApplyViewMode(string? mode, bool persist)
    {
        _viewMode = string.Equals(mode, "thumb", StringComparison.OrdinalIgnoreCase) ? "thumb" : "list";
        bool thumb = _viewMode == "thumb";
        FileList.Visibility = thumb ? Visibility.Collapsed : Visibility.Visible;
        ThumbList.Visibility = thumb ? Visibility.Visible : Visibility.Collapsed;
        var activeBg = ThemeBrush("Panel3Brush");
        var activeFg = ThemeBrush("TextBrush");
        var inactiveFg = ThemeBrush("MutedBrush");
        ListModeBtn.Background = thumb ? Brushes.Transparent : activeBg;
        ListModeBtn.Foreground = thumb ? inactiveFg : activeFg;
        ThumbModeBtn.Background = thumb ? activeBg : Brushes.Transparent;
        ThumbModeBtn.Foreground = thumb ? activeFg : inactiveFg;
        if (persist)
        {
            SettingsService.Current.FileViewMode = _viewMode;
            SettingsService.Save();
        }
        if (thumb) _ = LoadThumbnailsAsync(_navToken);
    }

    private void ListMode_Click(object sender, RoutedEventArgs e) => ApplyViewMode("list", persist: true);

    private void ThumbMode_Click(object sender, RoutedEventArgs e) => ApplyViewMode("thumb", persist: true);

    private void UpdateTabVisual()
    {
        var activeBg = ThemeBrush("Panel3Brush");
        var activeFg = ThemeBrush("TextBrush");
        var inactiveFg = ThemeBrush("MutedBrush");
        void Set(Button b, bool active)
        {
            b.Background = active ? activeBg : Brushes.Transparent;
            b.Foreground = active ? activeFg : inactiveFg;
        }
        Set(TabFiles, FilesView.Visibility == Visibility.Visible);
        Set(TabFav, FavView.Visibility == Visibility.Visible);
        Set(TabNet, NetView.Visibility == Visibility.Visible);
    }

    private void ShowTab(int index)
    {
        FilesView.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        FavView.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
        NetView.Visibility = index == 2 ? Visibility.Visible : Visibility.Collapsed;
        UpdateTabVisual();
    }

    // ================= 文件视图事件 =================

    private void Collapse_Click(object sender, RoutedEventArgs e) => CollapseRequested?.Invoke();

    private void TabFiles_Click(object sender, RoutedEventArgs e) => ShowTab(0);

    private void TabFav_Click(object sender, RoutedEventArgs e) => ShowTab(1);

    private void TabNet_Click(object sender, RoutedEventArgs e) => ShowTab(2);

    private void Tab_DragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop) && !e.Data.GetDataPresent(FavDragFormat))
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }
        e.Effects = e.Data.GetDataPresent(FavDragFormat) ? DragDropEffects.Move : DragDropEffects.Copy;
        e.Handled = true;
    }

    private void Tab_Drop(object sender, DragEventArgs e)
    {
        // 松手在「收藏夹」标签上：弹出分组菜单选择要收藏到哪个分组
        if (sender is not FrameworkElement fe || fe.Tag as string != "1") return;
        if (!e.Data.GetDataPresent(DataFormats.FileDrop) && !e.Data.GetDataPresent(FavDragFormat)) return;
        e.Handled = true;
        var files = e.Data.GetData(DataFormats.FileDrop) as string[];
        var favPayload = e.Data.GetData(FavDragFormat) as string;
        if (files == null && favPayload == null) return;
        var menu = new ContextMenu { PlacementTarget = fe, Placement = PlacementMode.Bottom };
        foreach (var g in FavoritesService.Groups.ToList())
        {
            var group = g;
            var mi = new MenuItem { Header = "收藏到：" + group.Name };
            mi.Click += (_, _) =>
            {
                if (favPayload != null) MoveFavPayload(favPayload, group);
                else if (files != null) AddFilesToGroup(group, files);
                ShowTab(1);
            };
            menu.Items.Add(mi);
        }
        var newMi = new MenuItem { Header = "新建分组并收藏…" };
        newMi.Click += (_, _) =>
        {
            var dlg = new InputDialog("新建分组", "输入分组名称：", "分组 " + (FavoritesService.Groups.Count + 1)) { Owner = Window.GetWindow(this) };
            if (dlg.ShowDialog() != true) return;
            var group = FavoritesService.AddGroup(dlg.Value);
            if (favPayload != null) MoveFavPayload(favPayload, group);
            else if (files != null) AddFilesToGroup(group, files);
            ShowTab(1);
        };
        menu.Items.Add(newMi);
        menu.IsOpen = true;
    }

    private void MoveFavPayload(string payload, FavoriteGroup target)
    {
        int nl = payload.IndexOf('\n');
        if (nl <= 0) return;
        var srcGroupName = payload[..nl];
        var itemPath = payload[(nl + 1)..];
        var src = FavoritesService.Groups.FirstOrDefault(g => g.Name == srcGroupName);
        if (src == null || ReferenceEquals(src, target)) return;
        var item = src.Items.FirstOrDefault(i => string.Equals(i.Path, itemPath, StringComparison.OrdinalIgnoreCase));
        if (item == null) return;
        FavoritesService.RemoveItem(src, item);
        bool ok = FavoritesService.AddItem(target, item.Name, item.Path, item.Kind);
        Toast?.Invoke(ok ? $"已移动到「{target.Name}」" : "目标分组已有该项");
    }

    private void AddFilesToGroup(FavoriteGroup target, string[] files)
    {
        int added = 0;
        foreach (var f in files)
        {
            try
            {
                bool isDir = Directory.Exists(f);
                bool isFile = !isDir && File.Exists(f);
                if (!isDir && !isFile) continue;
                var name = isDir ? Path.GetFileName(f.TrimEnd('\\', '/')) : Path.GetFileName(f);
                if (string.IsNullOrEmpty(name)) name = f;
                if (FavoritesService.AddItem(target, name, f, isDir ? "folder" : "file")) added++;
            }
            catch { }
        }
        Toast?.Invoke(added > 0 ? $"已收藏 {added} 项到「{target.Name}」" : "已在收藏夹中");
    }

    private void Up_Click(object sender, RoutedEventArgs e)
    {
        if (_mode == BrowseMode.WebDav)
        {
            if (_webdavPath == "/" || _netBinding == null) { ShowTab(2); return; }
            int idx = _webdavPath.LastIndexOf('/');
            NavigateWebDav(_netBinding, idx <= 0 ? "/" : _webdavPath[..idx]);
            return;
        }
        if (string.IsNullOrEmpty(_currentDir)) return;
        if (_mode == BrowseMode.Smb)
        {
            if (NetworkService.IsServerRoot(_currentDir)) { ShowTab(2); return; }
            var trimmed = _currentDir.TrimEnd('\\');
            int idx = trimmed.LastIndexOf('\\');
            if (idx <= 1) { ShowTab(2); return; }
            var parentUnc = trimmed[..idx];
            if (parentUnc.Length <= 2) { ShowTab(2); return; }
            Navigate(parentUnc);
            return;
        }
        var parent = Directory.GetParent(_currentDir);
        if (parent != null) Navigate(parent.FullName);
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => Reload();

    private void PathBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        var text = PathBox.Text.Trim().Trim('"');
        if (text.StartsWith("webdav://", StringComparison.OrdinalIgnoreCase) && _netBinding != null)
        {
            var rest = text["webdav://".Length..];
            int slash = rest.IndexOf('/');
            NavigateWebDav(_netBinding, slash >= 0 ? rest[slash..] : "/");
        }
        else if (text.StartsWith(@"\\", StringComparison.Ordinal)) Navigate(text);
        else if (Directory.Exists(text)) Navigate(text);
        else if (File.Exists(text)) FileActivated?.Invoke(text);
        else Toast?.Invoke("路径不存在：" + text);
        e.Handled = true;
    }

    private void ShowAll_Click(object sender, RoutedEventArgs e)
    {
        SettingsService.Current.ShowAllFiles = ShowAllCheck.IsChecked == true;
        SettingsService.Save();
        Reload();
    }

    private void Activate(FileEntry entry)
    {
        if (entry.IsFolder)
        {
            if (_mode == BrowseMode.WebDav && _netBinding != null) NavigateWebDav(_netBinding, entry.FullPath);
            else Navigate(entry.FullPath);
        }
        else
        {
            FileActivated?.Invoke(entry.FullPath);
        }
    }

    private void FileList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FileList.SelectedItem is FileEntry entry) Activate(entry);
    }

    private void ThumbList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ThumbList.SelectedItem is FileEntry entry) Activate(entry);
    }

    private void FileList_KeyDown(object sender, KeyEventArgs e) => ListKeyDown(FileList, e);

    private void ThumbList_KeyDown(object sender, KeyEventArgs e) => ListKeyDown(ThumbList, e);

    private void ListKeyDown(ListBox list, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && list.SelectedItem is FileEntry entry)
        {
            Activate(entry);
            e.Handled = true;
        }
    }

    private void FileList_SelectionChanged(object sender, SelectionChangedEventArgs e) => RaiseSelectionInfo(FileList);

    private void ThumbList_SelectionChanged(object sender, SelectionChangedEventArgs e) => RaiseSelectionInfo(ThumbList);

    private void RaiseSelectionInfo(ListBox list)
    {
        if (list.SelectedItem is FileEntry entry)
            SelectionInfoChanged?.Invoke(entry.Name, entry.Size, entry.FullPath);
        else
            SelectionInfoChanged?.Invoke(null, 0, null);
    }

    /// <summary>当前文件列表里选中的条目（空格预览用）。</summary>
    public IReadOnlyList<FileEntry> GetSelectedEntries()
    {
        var list = FilesView.Visibility == Visibility.Visible ? (ThumbList.Visibility == Visibility.Visible ? ThumbList : FileList) : null;
        if (list == null) return Array.Empty<FileEntry>();
        return list.SelectedItems.OfType<FileEntry>().ToList();
    }

    private void FileList_PreviewMouseWheel(object sender, MouseWheelEventArgs e) => HandleZoomWheel(e, list: true);

    private void ThumbList_PreviewMouseWheel(object sender, MouseWheelEventArgs e) => HandleZoomWheel(e, list: false);

    private void HandleZoomWheel(MouseWheelEventArgs e, bool list)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        e.Handled = true;
        int dir = e.Delta > 0 ? 1 : -1;
        if (list)
        {
            ListThumbHeight = Math.Clamp(_listThumbHeight + dir * 8, 28, 120);
            SettingsService.Current.FileListThumbHeight = _listThumbHeight;
        }
        else
        {
            ThumbWidth = Math.Clamp(_thumbWidth + dir * 16, 64, 320);
            SettingsService.Current.FileThumbWidth = _thumbWidth;
        }
        SettingsService.Save();
    }

    private void FileList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(null);
        _dragArmed = true;
    }

    private void ThumbList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(null);
        _dragArmed = true;
    }

    private void FileList_PreviewMouseMove(object sender, MouseEventArgs e) => DragMoveHandler(FileList, e);

    private void ThumbList_PreviewMouseMove(object sender, MouseEventArgs e) => DragMoveHandler(ThumbList, e);

    private async void DragMoveHandler(ListBox list, MouseEventArgs e)
    {
        if (!_dragArmed || e.LeftButton != MouseButtonState.Pressed) return;
        var pos = e.GetPosition(null);
        if (Math.Abs(pos.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(pos.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _dragArmed = false;
        var selected = list.SelectedItems.OfType<FileEntry>().ToList();
        if (selected.Count == 0) return;
        var paths = new List<string>();
        if (_mode == BrowseMode.WebDav && _netBinding != null)
        {
            foreach (var entry in selected)
            {
                if (entry.IsFolder)
                {
                    var files = await NetworkService.ExpandWebDavAsync(_netBinding, entry.FullPath);
                    paths.AddRange(files);
                }
                else
                {
                    paths.Add(entry.FullPath);
                }
            }
        }
        else
        {
            paths.AddRange(selected.Select(x => x.FullPath));
        }
        if (paths.Count == 0) return;
        try
        {
            DragDrop.DoDragDrop(list, new DataObject(DataFormats.FileDrop, paths.ToArray()), DragDropEffects.Copy);
        }
        catch (Exception ex)
        {
            Log.Warn("拖拽失败: " + ex.Message);
        }
    }

    private void FileList_ContextMenuOpening(object sender, ContextMenuEventArgs e) => BuildFileContextMenu(FileList);

    private void ThumbList_ContextMenuOpening(object sender, ContextMenuEventArgs e) => BuildFileContextMenu(ThumbList);

    private void BuildFileContextMenu(ListBox list)
    {
        var selected = list.SelectedItems.OfType<FileEntry>().ToList();
        if (selected.Count == 0) return;
        var menu = new ContextMenu { PlacementTarget = list, Placement = PlacementMode.MousePoint };
        if (selected.Count == 1 && !selected[0].IsFolder)
        {
            var play = new MenuItem { Header = "播放" };
            play.Click += (_, _) => FileActivated?.Invoke(selected[0].FullPath);
            menu.Items.Add(play);
        }
        if (selected.Count == 1 && selected[0].IsFolder)
        {
            var open = new MenuItem { Header = "打开" };
            open.Click += (_, _) => Activate(selected[0]);
            menu.Items.Add(open);
        }
        if (selected.Count == 1 && !selected[0].IsFolder)
        {
            var copy = new MenuItem { Header = "复制路径" };
            copy.Click += (_, _) =>
            {
                try { Clipboard.SetText(selected[0].FullPath); Toast?.Invoke("已复制路径"); }
                catch { }
            };
            menu.Items.Add(copy);
        }
        foreach (var g in FavoritesService.Groups.ToList())
        {
            var group = g;
            var mi = new MenuItem { Header = "收藏到：" + group.Name };
            mi.Click += (_, _) =>
            {
                int added = 0;
                foreach (var s in selected)
                {
                    string kind = s.IsFolder ? "folder" : "file";
                    if (FavoritesService.AddItem(group, s.Name, s.FullPath, kind)) added++;
                }
                Toast?.Invoke(added > 0 ? $"已收藏 {added} 项到「{group.Name}」" : "已在收藏夹中");
            };
            menu.Items.Add(mi);
        }
        list.ContextMenu = menu;
    }

    // ================= 收藏夹事件 =================

    private void WithGroupChosen(FrameworkElement anchor, Action<FavoriteGroup> action)
    {
        if (FavoritesService.Groups.Count == 0) FavoritesService.AddGroup("默认分组");
        if (FavoritesService.Groups.Count == 1)
        {
            action(FavoritesService.Groups[0]);
            return;
        }
        var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom };
        foreach (var g in FavoritesService.Groups.ToList())
        {
            var group = g;
            var mi = new MenuItem { Header = "收藏到：" + group.Name };
            mi.Click += (_, _) => action(group);
            menu.Items.Add(mi);
        }
        menu.IsOpen = true;
    }

    private void FavNewGroup_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new InputDialog("新建分组", "输入分组名称：", "分组 " + (FavoritesService.Groups.Count + 1)) { Owner = Window.GetWindow(this) };
        if (dlg.ShowDialog() == true)
        {
            FavoritesService.AddGroup(dlg.Value);
            Toast?.Invoke($"已新建分组「{dlg.Value}」");
        }
    }

    private void FavAddFolder_Click(object sender, RoutedEventArgs e)
    {
        var dir = _mode == BrowseMode.Local && !string.IsNullOrEmpty(_currentDir) ? _currentDir : SettingsService.Current.LastDirectory;
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
        {
            Toast?.Invoke("当前没有可收藏的文件夹");
            return;
        }
        WithGroupChosen((FrameworkElement)sender, group =>
        {
            var name = Path.GetFileName(dir.TrimEnd('\\', '/'));
            if (string.IsNullOrEmpty(name)) name = dir;
            bool ok = FavoritesService.AddItem(group, name, dir, "folder");
            Toast?.Invoke(ok ? $"已收藏文件夹到「{group.Name}」" : "该文件夹已在收藏夹中");
        });
    }

    private void FavAddFile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "选择要收藏的文件",
            Multiselect = true,
            Filter = "媒体文件|*.mp4;*.mkv;*.avi;*.mov;*.wmv;*.flv;*.ts;*.m2ts;*.mpg;*.mpeg;*.rmvb;*.webm;*.mp3;*.flac;*.wav;*.aac;*.m4a;*.ogg|所有文件|*.*"
        };
        if (dlg.ShowDialog() != true) return;
        WithGroupChosen((FrameworkElement)sender, group =>
        {
            int added = 0;
            foreach (var f in dlg.FileNames)
            {
                if (FavoritesService.AddItem(group, Path.GetFileName(f), f, "file")) added++;
            }
            Toast?.Invoke(added > 0 ? $"已收藏 {added} 项到「{group.Name}」" : "所选文件已在收藏夹中");
        });
    }

    private void FavRemoveGroup_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not FavoriteGroup group) return;
        var r = MessageBox.Show(Window.GetWindow(this), $"确定删除分组「{group.Name}」及其中的 {group.Items.Count} 个收藏项？",
            "MVLC", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r == MessageBoxResult.Yes)
        {
            FavoritesService.RemoveGroup(group);
            Toast?.Invoke($"已删除分组「{group.Name}」");
        }
    }

    private void FavRemoveItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not FavoriteItem item) return;
        var group = FavoritesService.Groups.FirstOrDefault(g => g.Items.Contains(item));
        if (group != null)
        {
            FavoritesService.RemoveItem(group, item);
            Toast?.Invoke("已从收藏夹移除");
        }
    }

    private void FavPlayGroup_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is FavoriteGroup group) GroupPlayRequested?.Invoke(group);
    }

    private void FavGroup_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not FavoriteGroup group) return;
        if (e.ClickCount == 2)
        {
            GroupPlayRequested?.Invoke(group);
            e.Handled = true;
            return;
        }
        _favDragGroup = group;
        _favGroupDragStart = e.GetPosition(null);
        _favGroupDragArmed = true;
    }

    private void FavGroup_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_favGroupDragArmed || _favDragGroup == null || e.LeftButton != MouseButtonState.Pressed) return;
        var pos = e.GetPosition(null);
        if (Math.Abs(pos.X - _favGroupDragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(pos.Y - _favGroupDragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _favGroupDragArmed = false;
        var group = _favDragGroup;
        _favDragGroup = null;
        var paths = group.Items.Select(i => i.Path).Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
        if (paths.Length == 0) return;
        try
        {
            DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(DataFormats.FileDrop, paths), DragDropEffects.Copy);
        }
        catch (Exception ex)
        {
            Log.Warn("拖拽收藏分组失败: " + ex.Message);
        }
    }

    private void FavItem_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not FavoriteItem item) return;
        if (e.ClickCount == 2)
        {
            if (item.Kind == "folder" && Directory.Exists(item.Path))
            {
                ShowTab(0);
                Navigate(item.Path);
            }
            else
            {
                FileActivated?.Invoke(item.Path);
            }
            e.Handled = true;
            return;
        }
        _favDragItem = item;
        _favDragStart = e.GetPosition(null);
        _favDragArmed = true;
    }

    private void FavItem_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_favDragArmed || _favDragItem == null || e.LeftButton != MouseButtonState.Pressed) return;
        var pos = e.GetPosition(null);
        if (Math.Abs(pos.X - _favDragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(pos.Y - _favDragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _favDragArmed = false;
        var item = _favDragItem;
        _favDragItem = null;
        if (item.Kind == "url") return;
        if (!File.Exists(item.Path) && !Directory.Exists(item.Path)) return;
        try
        {
            var group = FavoritesService.Groups.FirstOrDefault(g => g.Items.Contains(item));
            var data = new DataObject(DataFormats.FileDrop, new[] { item.Path });
            if (group != null) data.SetData(FavDragFormat, group.Name + "\n" + item.Path);
            DragDrop.DoDragDrop((DependencyObject)sender, data, DragDropEffects.Copy | DragDropEffects.Move);
        }
        catch (Exception ex)
        {
            Log.Warn("拖拽收藏项失败: " + ex.Message);
        }
    }

    // ================= 收藏夹拖放（从文件列表 / 其它分组拖入） =================

    private static FavoriteGroup? GroupFromSender(object sender)
    {
        if (sender is FrameworkElement fe)
        {
            if (fe.DataContext is FavoriteGroup g) return g;
            if (fe.DataContext is FavoriteItem it) return FavoritesService.Groups.FirstOrDefault(x => x.Items.Contains(it));
        }
        return null;
    }

    private void FavGroup_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(FavDragFormat) || e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = e.Data.GetDataPresent(FavDragFormat) ? DragDropEffects.Move : DragDropEffects.Copy;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void FavGroup_Drop(object sender, DragEventArgs e)
    {
        var target = GroupFromSender(sender);
        if (target == null) return;
        e.Handled = true;
        if (e.Data.GetData(FavDragFormat) is string payload)
        {
            MoveFavPayload(payload, target);
            return;
        }
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            AddFilesToGroup(target, files);
        }
    }

    /// <summary>屏幕坐标命中的收藏分组（从格子拖动视频到收藏夹时用）。</summary>
    public FavoriteGroup? GetFavoriteGroupAtScreenPoint(Point screenPt)
    {
        if (FavView.Visibility != Visibility.Visible || !IsVisible) return null;
        try
        {
            var local = PointFromScreen(screenPt);
            if (local.X < 0 || local.Y < 0 || local.X > ActualWidth || local.Y > ActualHeight) return null;
            FavoriteGroup? hit = null;
            void Walk(DependencyObject d)
            {
                if (hit != null) return;
                int n = VisualTreeHelper.GetChildrenCount(d);
                for (int i = 0; i < n && hit == null; i++)
                {
                    var child = VisualTreeHelper.GetChild(d, i);
                    if (child is FrameworkElement fe && fe.DataContext is FavoriteGroup g && fe.IsVisible)
                    {
                        try
                        {
                            var p = fe.PointFromScreen(screenPt);
                            if (p.X >= 0 && p.Y >= 0 && p.X <= fe.ActualWidth && p.Y <= fe.ActualHeight)
                            {
                                hit = g;
                                return;
                            }
                        }
                        catch { }
                    }
                    Walk(child);
                }
            }
            Walk(FavGroupsControl);
            return hit;
        }
        catch
        {
            return null;
        }
    }

    // ================= 网络视图事件 =================

    private void RefreshNetList()
    {
        NetList.Items.Refresh();
    }

    private void NetAdd_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new NetworkBindingDialog { Owner = Window.GetWindow(this) };
        if (dlg.ShowDialog() == true)
        {
            NetworkService.Add(dlg.Binding);
            RefreshNetList();
            Toast?.Invoke($"已添加网络位置「{dlg.Binding.Name}」");
        }
    }

    private void NetEdit_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is NetworkBinding b) EditBinding(b);
    }

    private void NetDelete_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is NetworkBinding b) DeleteBinding(b);
    }

    private void EditBinding(NetworkBinding b)
    {
        var dlg = new NetworkBindingDialog(b) { Owner = Window.GetWindow(this) };
        if (dlg.ShowDialog() == true)
        {
            NetworkService.Save();
            RefreshNetList();
            Toast?.Invoke($"已保存「{b.Name}」");
        }
    }

    private void DeleteBinding(NetworkBinding b)
    {
        var r = MessageBox.Show(Window.GetWindow(this), $"确定删除网络位置「{b.Name}」？", "MVLC", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r == MessageBoxResult.Yes)
        {
            NetworkService.Remove(b);
            RefreshNetList();
            Toast?.Invoke($"已删除「{b.Name}」");
        }
    }

    private void NetList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (NetList.SelectedItem is NetworkBinding b) OpenBinding(b);
    }

    private void NetList_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (NetList.SelectedItem is not NetworkBinding b) return;
        var menu = new ContextMenu { PlacementTarget = NetList, Placement = PlacementMode.MousePoint };
        var open = new MenuItem { Header = "打开" };
        open.Click += (_, _) => OpenBinding(b);
        var edit = new MenuItem { Header = "编辑…" };
        edit.Click += (_, _) => EditBinding(b);
        var del = new MenuItem { Header = "删除" };
        del.Click += (_, _) => DeleteBinding(b);
        menu.Items.Add(open);
        menu.Items.Add(edit);
        menu.Items.Add(del);
        NetList.ContextMenu = menu;
    }

    private void OpenBinding(NetworkBinding b)
    {
        if (string.Equals(b.Type, "webdav", StringComparison.OrdinalIgnoreCase))
        {
            ShowTab(0);
            NavigateWebDav(b, "/");
            return;
        }
        if (!NetworkService.ConnectSmb(b, out var err))
        {
            Toast?.Invoke("连接失败：" + err);
            return;
        }
        ShowTab(0);
        Navigate(NetworkService.NormalizeUnc(b.Address));
    }
}
