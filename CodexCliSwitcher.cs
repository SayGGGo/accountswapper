using System.Text.Json;
using System.Text.RegularExpressions;
namespace AccountSwapper;
internal static class CodexCliSwitcher
{
    public static async Task SwitchAsync(string directory, string backupRoot, Action<string> progress)
    {
        string home = Environment.GetEnvironmentVariable("CODEX_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
        string source = Path.Combine(directory, "auth.json"), destination = Path.Combine(home, "auth.json");
        string config = Path.Combine(home, "config.toml");
        if (File.Exists(config) && Regex.IsMatch(await File.ReadAllTextAsync(config), @"(?m)^\s*cli_auth_credentials_store\s*=\s*['""](?:keyring|auto|ephemeral)['""]"))
            throw new InvalidOperationException("Codex настроен на хранилище ключей. Переключение через auth.json в этой конфигурации недоступно.");
        byte[] bytes = await File.ReadAllBytesAsync(source);
        string staging = Path.Combine(home, ".account-swapper-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using var json = JsonDocument.Parse(bytes);
            var tokens = json.RootElement.GetProperty("tokens");
            foreach (var field in new[] { "id_token", "access_token", "refresh_token", "account_id" })
                if (!tokens.TryGetProperty(field, out var value) || value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString())) throw new InvalidOperationException("Сессия неполная. Подключите аккаунт заново.");
            Directory.CreateDirectory(home); Directory.CreateDirectory(backupRoot);
            if (File.Exists(destination))
            {
                string backup = Path.Combine(backupRoot, "cli-auth-" + Guid.NewGuid().ToString("N") + ".json");
                File.Copy(destination, backup);
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(backup, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                progress("Резервная копия сессии сохранена.");
            }
            await File.WriteAllBytesAsync(staging, bytes);
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(staging, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.Move(staging, destination, true);
            progress("Сессия CLI сохранена. Перезапустите запущенные процессы Codex CLI.");
        }
        finally { Array.Clear(bytes); if (File.Exists(staging)) File.Delete(staging); }
    }
}
