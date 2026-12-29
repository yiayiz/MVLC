using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using Mvlc.Models;

namespace Mvlc.Controls;

public sealed class PlaylistRow
{
    public int Index { get; init; }
    public string IndexText => (Index + 1).ToString("00");
    public string Title { get; init; } = "";
    public string Path { get; init; } = "";
    public string PlayingMark { get; init; } = "";
}

public partial class PlaylistPanel : UserControl
{
    private readonly ObservableCollection<PlaylistRow> _rows = new();
    private VideoCellControl? _cell;

    public event Action? CollapseRequested;

    /// <summary>当前在播放列表里选中的条目（空格预览用）。</summary>
    public PlaylistRow? SelectedRow => List.SelectedItem as PlaylistRow;

    public PlaylistPanel()
    {
        InitializeComponent();
        List.ItemsSource = _rows;
    }

    public void Bind(VideoCellControl? cell)
    {
        if (ReferenceEquals(_cell, cell))
        {
            Rebuild();
            return;
        }
        if (_cell != null)
        {
            _cell.PlaylistChanged -= OnCellChanged;
        }
        _cell = cell;
        if (_cell != null)
        {
            _cell.PlaylistChanged += OnCellChanged;
        }
        Rebuild();
    }

    private void OnCellChanged(VideoCellControl cell)
    {
        if (Dispatcher.CheckAccess()) Rebuild();
        else Dispatcher.BeginInvoke(new Action(Rebuild));
    }

    public void Rebuild()
    {
        _rows.Clear();
        if (_cell == null)
        {
            HeaderText.Text = "播放列表";
            return;
        }
        HeaderText.Text = $"播放列表 · 格 {_cell.CellNumber}（{_cell.Playlist.Count}）";
        for (int i = 0; i < _cell.Playlist.Count; i++)
        {
            var item = _cell.Playlist[i];
            _rows.Add(new PlaylistRow
            {
                Index = i,
                Title = item.Title,
                Path = item.Path,
                PlayingMark = i == _cell.CurrentIndex ? "\uE768" : ""
            });
        }
    }

    private void Collapse_Click(object sender, RoutedEventArgs e) => CollapseRequested?.Invoke();

    private void AddFiles_Click(object sender, RoutedEventArgs e)
    {
        if (_cell == null) return;
        var dlg = new OpenFileDialog
        {
            Title = "添加文件到播放列表",
            Multiselect = true,
            Filter = "媒体文件|*.mp4;*.mkv;*.avi;*.mov;*.wmv;*.flv;*.ts;*.m2ts;*.mpg;*.mpeg;*.rmvb;*.webm;*.mp3;*.flac;*.wav;*.aac;*.m4a;*.ogg|所有文件|*.*"
        };
        if (dlg.ShowDialog() == true)
        {
            _ = _cell.AddToPlaylistAsync(dlg.FileNames);
        }
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        _cell?.ClearPlaylist();
    }

    private void List_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_cell != null && List.SelectedItem is PlaylistRow row)
        {
            _ = _cell.PlayIndexAsync(row.Index);
        }
    }

    private void List_KeyDown(object sender, KeyEventArgs e)
    {
        if (_cell != null && e.Key == Key.Delete && List.SelectedItem is PlaylistRow row)
        {
            _cell.RemoveAt(row.Index);
            e.Handled = true;
        }
    }
}
