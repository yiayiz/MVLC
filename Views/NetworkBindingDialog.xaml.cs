using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Mvlc.Services;

namespace Mvlc.Views;

public partial class NetworkBindingDialog : Window
{
    private readonly NetworkBinding _binding;
    private readonly bool _isNew;

    public NetworkBinding Binding => _binding;

    public NetworkBindingDialog(NetworkBinding? existing = null)
    {
        InitializeComponent();
        _isNew = existing == null;
        _binding = existing ?? new NetworkBinding();
        TitleText.Text = _isNew ? "添加网络位置" : "编辑网络位置";
        NameBox.Text = _binding.Name;
        AddressBox.Text = _binding.Address;
        UserBox.Text = _binding.Username;
        PwdBox.Password = _binding.Password;
        TypeCombo.SelectedIndex = string.Equals(_binding.Type, "webdav", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        UpdateHint();
        Loaded += (_, _) => NameBox.Focus();
    }

    private string SelectedType => (TypeCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "smb";

    private void TypeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (HintText != null) UpdateHint();
    }

    private void UpdateHint()
    {
        if (SelectedType == "webdav")
        {
            AddressBox.ToolTip = "例如 http://192.168.1.10:5005 或 https://nas.example.com/dav";
            HintText.Text = "地址填 WebDAV 根地址，例如 http://192.168.1.10:5005 或 https://nas.example.com/dav。用户名密码用于 Basic 认证，密码用 Windows DPAPI 加密保存。";
        }
        else
        {
            AddressBox.ToolTip = @"例如 \\192.168.1.10\video 或 \\nas\share";
            HintText.Text = @"地址填共享路径，例如 \\192.168.1.10\video 或 \\nas\share。用户名密码留空则用当前 Windows 账号；密码用 Windows DPAPI 加密保存。";
        }
    }

    private void Border_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private bool ApplyFields()
    {
        var name = NameBox.Text.Trim();
        var addr = AddressBox.Text.Trim();
        if (string.IsNullOrEmpty(addr))
        {
            ResultText.Foreground = TryFindResource("DangerBrush") as Brush ?? Brushes.IndianRed;
            ResultText.Text = "请填写地址";
            AddressBox.Focus();
            return false;
        }
        if (string.IsNullOrEmpty(name))
        {
            name = SelectedType == "webdav" ? addr : NetworkService.NormalizeUnc(addr);
        }
        _binding.Name = name;
        _binding.Type = SelectedType;
        _binding.Address = SelectedType == "webdav" ? NetworkService.NormalizeWebDavBase(addr) : NetworkService.NormalizeUnc(addr);
        _binding.Username = UserBox.Text.Trim();
        _binding.Password = PwdBox.Password;
        return true;
    }

    private async void Test_Click(object sender, RoutedEventArgs e)
    {
        if (!ApplyFields()) return;
        ResultText.Foreground = TryFindResource("MutedBrush") as Brush ?? Brushes.Gray;
        ResultText.Text = "正在测试连接…";
        var (ok, msg) = await NetworkService.TestAsync(_binding);
        ResultText.Foreground = ok
            ? (TryFindResource("TealBrush") as Brush ?? Brushes.Teal)
            : (TryFindResource("DangerBrush") as Brush ?? Brushes.IndianRed);
        ResultText.Text = msg;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (!ApplyFields()) return;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
