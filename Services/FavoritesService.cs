using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Mvlc.Services;

public sealed class FavoriteItem : INotifyPropertyChanged
{
    private string _name = "";
    private string _path = "";
    private string _kind = "file";

    public string Name { get => _name; set { _name = value; OnPropertyChanged(); } }
    public string Path { get => _path; set { _path = value; OnPropertyChanged(); } }
    /// <summary>file / folder / url</summary>
    public string Kind { get => _kind; set { _kind = value; OnPropertyChanged(); OnPropertyChanged(nameof(Glyph)); } }

    public string Glyph => Kind switch
    {
        "folder" => "\uE8B7",
        "url" => "\uE774",
        _ => "\uE8A5"
    };

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? n = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

public sealed class FavoriteGroup : INotifyPropertyChanged
{
    private string _name = "";

    public FavoriteGroup()
    {
        Items.CollectionChanged += (_, _) => OnPropertyChanged(nameof(EmptyVisibility));
    }

    public string Name { get => _name; set { _name = value; OnPropertyChanged(); } }
    public ObservableCollection<FavoriteItem> Items { get; set; } = new();

    public System.Windows.Visibility EmptyVisibility =>
        Items.Count == 0 ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? n = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

public static class FavoritesService
{
    private sealed class Dto
    {
        public List<GroupDto> Groups { get; set; } = new();
    }

    private sealed class GroupDto
    {
        public string Name { get; set; } = "";
        public List<ItemDto> Items { get; set; } = new();
    }

    private sealed class ItemDto
    {
        public string Name { get; set; } = "";
        public string Path { get; set; } = "";
        public string Kind { get; set; } = "file";
    }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    public static ObservableCollection<FavoriteGroup> Groups { get; private set; } = new();

    public static event Action? Changed;

    public static void Load()
    {
        var list = new ObservableCollection<FavoriteGroup>();
        try
        {
            if (File.Exists(AppInfo.FavoritesPath))
            {
                var json = File.ReadAllText(AppInfo.FavoritesPath, Encoding.UTF8);
                var dto = JsonSerializer.Deserialize<Dto>(json, JsonOpts);
                if (dto?.Groups != null)
                {
                    foreach (var g in dto.Groups)
                    {
                        var group = new FavoriteGroup { Name = g.Name };
                        foreach (var it in g.Items)
                            group.Items.Add(new FavoriteItem { Name = it.Name, Path = it.Path, Kind = string.IsNullOrEmpty(it.Kind) ? "file" : it.Kind });
                        list.Add(group);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("读取收藏夹失败", ex);
        }
        if (list.Count == 0)
        {
            list.Add(new FavoriteGroup { Name = "默认分组" });
        }
        Groups = list;
    }

    public static void Save()
    {
        try
        {
            var dto = new Dto();
            foreach (var g in Groups)
            {
                var gd = new GroupDto { Name = g.Name };
                foreach (var it in g.Items)
                    gd.Items.Add(new ItemDto { Name = it.Name, Path = it.Path, Kind = it.Kind });
                dto.Groups.Add(gd);
            }
            var json = JsonSerializer.Serialize(dto, JsonOpts);
            var tmp = AppInfo.FavoritesPath + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            File.Move(tmp, AppInfo.FavoritesPath, true);
        }
        catch (Exception ex)
        {
            Log.Error("保存收藏夹失败", ex);
        }
        Changed?.Invoke();
    }

    public static FavoriteGroup AddGroup(string name)
    {
        var g = new FavoriteGroup { Name = name };
        Groups.Add(g);
        Save();
        return g;
    }

    public static void RemoveGroup(FavoriteGroup g)
    {
        Groups.Remove(g);
        Save();
    }

    public static bool AddItem(FavoriteGroup group, string name, string path, string kind)
    {
        if (group.Items.Any(i => string.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase))) return false;
        group.Items.Add(new FavoriteItem { Name = name, Path = path, Kind = kind });
        Save();
        return true;
    }

    public static void RemoveItem(FavoriteGroup group, FavoriteItem item)
    {
        group.Items.Remove(item);
        Save();
    }
}
