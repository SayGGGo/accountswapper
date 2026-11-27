using System.Diagnostics;
using System.Text.Json;

namespace AccountSwapper;

internal static class CodexDesktopSwitcher
{
    private static readonly string[] DesktopBinaries = { "/usr/lib/chatgpt/ChatGPT", "/opt/chatgpt/ChatGPT" };
    private static string Home => Environment.GetEnvironmentVariable("CODEX_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
    private static string? Identity(string path)
    {
        try
        {
            using var auth = JsonDocument.Parse(File.ReadAllBytes(path));
            var tokens = auth.RootElement.GetProperty("tokens");
            string? account = tokens.GetProperty("account_id").GetString();
            string[] token = (tokens.GetProperty("id_token").GetString() ?? "").Split('.');
            if (token.Length != 3 || string.IsNullOrEmpty(account)) return null;
            string encoded = token[1].Replace('-', '+').Replace('_', '/');
            using var claims = JsonDocument.Parse(Convert.FromBase64String(encoded.PadRight((encoded.Length + 3) / 4 * 4, '=')));
            string? subject = claims.RootElement.GetProperty("sub").GetString();
            return string.IsNullOrEmpty(subject) ? null : subject + ":" + account;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or FormatException or InvalidOperationException or KeyNotFoundException) { return null; }
    }
    private static List<Process> DesktopProcesses()
    {
        var result = new List<Process>();
        foreach (var process in Process.GetProcesses())
        {
            try
            {
                string? path = process.MainModule?.FileName;
                if (path != null && DesktopBinaries.Contains(path, StringComparer.Ordinal)) result.Add(process);
                else process.Dispose();
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { process.Dispose(); }
        }
        return result;
    }
    public static bool IsActiveAccount(string directory)
    {
        var processes = DesktopProcesses();
        try { string? stored = Identity(Path.Combine(directory, "auth.json")); return processes.Count > 0 && stored != null && stored == Identity(Path.Combine(Home, "auth.json")); }
        finally { foreach (var process in processes) process.Dispose(); }
    }
    public static string? GetActiveAuthPath(string directory) => IsActiveAccount(directory) ? Path.Combine(Home, "auth.json") : null;

    public static async Task SwitchAsync(string directory, string accountsRoot, string backupRoot, Action<string> progress)
    {
        string? binary = DesktopBinaries.FirstOrDefault(File.Exists);
        if (binary == null) throw new InvalidOperationException("ChatGPT Desktop не найден. Установите официальное приложение ChatGPT для Linux.");
        string source = Path.Combine(directory, "auth.json");
        if (Identity(source) == null) throw new InvalidOperationException("Сессия недоступна. Подключите аккаунт заново.");
        progress("Закрываем ChatGPT Desktop…");
        var processes = DesktopProcesses();
        try
        {
            foreach (var process in processes) { try { if (!process.HasExited) process.CloseMainWindow(); } catch (InvalidOperationException) { } }
            using (var wait = new CancellationTokenSource(TimeSpan.FromSeconds(4)))
            {
                try { await Task.WhenAll(processes.Select(process => process.WaitForExitAsync(wait.Token))); } catch (OperationCanceledException) { } catch (InvalidOperationException) { }
            }
            foreach (var process in processes)
            {
                try { if (!process.HasExited) process.Kill(true); } catch (InvalidOperationException) { }
            }
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try { await Task.WhenAll(processes.Select(process => process.WaitForExitAsync(stop.Token))); }
            catch (OperationCanceledException) { throw new InvalidOperationException("ChatGPT Desktop не закрылся."); }
            catch (InvalidOperationException) { }
        }
        finally { foreach (var process in processes) process.Dispose(); }
        var remaining = DesktopProcesses();
        try { if (remaining.Count > 0) throw new InvalidOperationException("Фоновые процессы ChatGPT Desktop ещё работают."); }
        finally { foreach (var process in remaining) process.Dispose(); }
        string destination = Path.Combine(Home, "auth.json");
        string backup = Path.Combine(backupRoot, "auth-" + Guid.NewGuid().ToString("N") + ".json");
        string temporary = Path.Combine(Home, ".account-swapper-" + Guid.NewGuid().ToString("N"));
        bool previous = File.Exists(destination), replaced = false;
        byte[]? credentials = null;
        try
        {
            Directory.CreateDirectory(Home); Directory.CreateDirectory(backupRoot);
            if (previous)
            {
                string? identity = Identity(destination);
                if (identity != null && Directory.Exists(accountsRoot))
                    foreach (string folder in Directory.EnumerateDirectories(accountsRoot))
                    {
                        if (!Guid.TryParseExact(Path.GetFileName(folder), "N", out _)) continue;
                        string stored = Path.Combine(folder, "auth.json");
                        if (Identity(stored) == identity) { File.Copy(destination, stored, true); break; }
                    }
                File.Copy(destination, backup);
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(backup, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                progress("Резервная копия сохранена.");
            }
            credentials = await File.ReadAllBytesAsync(source);
            using (var auth = JsonDocument.Parse(credentials))
            {
                var tokens = auth.RootElement.GetProperty("tokens");
                foreach (string field in new[] { "id_token", "access_token", "refresh_token", "account_id" })
                    if (!tokens.TryGetProperty(field, out var value) || value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString())) throw new InvalidOperationException("Сессия неполная.");
            }
            await File.WriteAllBytesAsync(temporary, credentials);
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.Move(temporary, destination, true); replaced = true;
            progress("Сессия заменена. Запускаем ChatGPT Desktop…");
            _ = Process.Start(new ProcessStartInfo(binary) { UseShellExecute = false }) ?? throw new InvalidOperationException("Не удалось запустить ChatGPT Desktop.");
            progress("Команда запуска выполнена.");
        }
        catch (Exception original)
        {
            if (replaced)
            {
                try { if (previous) File.Copy(backup, destination, true); else File.Delete(destination); }
                catch (Exception ex) { throw new InvalidOperationException("Не удалось восстановить сессию. Резервная копия находится в папке account-swapper/desktop-backups.", ex); }
            }
            try { Process.Start(new ProcessStartInfo(binary) { UseShellExecute = false }); } catch (Exception) { }
            throw new InvalidOperationException("Не удалось переключить аккаунт: " + original.Message, original);
        }
        finally { if (credentials != null) Array.Clear(credentials); if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
