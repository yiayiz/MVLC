using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Mvlc.Models;

public sealed class MediaItem : INotifyPropertyChanged
{
    private string _title = "";
    private string _path = "";

    public string Path
    {
        get => _path;
        set { _path = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsUrl)); }
    }

    public string Title
    {
        get => _title;
        set { _title = value; OnPropertyChanged(); }
    }

    public bool IsUrl => Path.Contains("://", StringComparison.Ordinal);

    public MediaItem() { }

    public MediaItem(string path)
    {
        Path = path;
        Title = Services.MediaTypes.DisplayName(path);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
