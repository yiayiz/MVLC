using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Mvlc.Services;

public static class PasswordService
{
    private const int Iterations = 120_000;
    private const int HashBytes = 32;

    private sealed class LockFile
    {
        public string Salt { get; set; } = "";
        public string Hash { get; set; } = "";
        public int Iterations { get; set; } = 120_000;
        public string Created { get; set; } = "";
    }

    public static bool IsEnabled => File.Exists(AppInfo.LockPath);

    public static void SetPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, Iterations, HashAlgorithmName.SHA256, HashBytes);
        var data = new LockFile
        {
            Salt = Convert.ToBase64String(salt),
            Hash = Convert.ToBase64String(hash),
            Iterations = Iterations,
            Created = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
        };
        var json = JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });
        var tmp = AppInfo.LockPath + ".tmp";
        File.WriteAllText(tmp, json, new UTF8Encoding(false));
        File.Move(tmp, AppInfo.LockPath, true);
        Log.Info("已设置启动密码");
    }

    public static bool Verify(string password)
    {
        try
        {
            if (!File.Exists(AppInfo.LockPath)) return true;
            var json = File.ReadAllText(AppInfo.LockPath, Encoding.UTF8);
            var data = JsonSerializer.Deserialize<LockFile>(json);
            if (data == null || string.IsNullOrEmpty(data.Salt) || string.IsNullOrEmpty(data.Hash)) return false;
            var salt = Convert.FromBase64String(data.Salt);
            var expected = Convert.FromBase64String(data.Hash);
            var actual = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, data.Iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (Exception ex)
        {
            Log.Error("校验启动密码失败", ex);
            return false;
        }
    }

    public static void Disable()
    {
        try
        {
            if (File.Exists(AppInfo.LockPath)) File.Delete(AppInfo.LockPath);
            Log.Info("已关闭启动密码");
        }
        catch (Exception ex)
        {
            Log.Error("关闭启动密码失败", ex);
        }
    }
}
