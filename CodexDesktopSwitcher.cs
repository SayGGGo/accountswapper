using System.Diagnostics;
using System.Text.Json;
using System.Runtime.InteropServices;

namespace AccountSwapper;

internal static class CodexDesktopSwitcher
{
    private const string PackageId = "OpenAI.Codex_2p2nqsd0c76g0!App";

    [ComImport, Guid("2E941141-7F97-4756-BA1D-9DECDE894A3D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IApplicationActivationManager
    {
        [PreserveSig]
        int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string appUserModelId, [MarshalAs(UnmanagedType.LPWStr)] string? arguments, uint options, out uint processId);
    }

    [ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")]
    private sealed class ApplicationActivationManager { }

    private static void LaunchDesktop()
    {
        var manager = (IApplicationActivationManager)(object)new ApplicationActivationManager();
        try { Marshal.ThrowExceptionForHR(manager.ActivateApplication(PackageId, null, 0, out _)); }
        finally { Marshal.ReleaseComObject(manager); }
    }

    private static string DesktopDirectory
    {
        get
        {
            string? configured = Environment.GetEnvironmentVariable("CODEX_HOME");
            return string.IsNullOrWhiteSpace(configured)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex")
                : Path.GetFullPath(configured);
        }
    }

    private static string? Identity(string path)
    {
        try
        {
            using var auth = JsonDocument.Parse(File.ReadAllBytes(path));
            var tokens = auth.RootElement.GetProperty("tokens");
            string? accountId = tokens.GetProperty("account_id").GetString();
            string[] jwt = (tokens.GetProperty("id_token").GetString() ?? "").Split('.');
            if (jwt.Length != 3 || string.IsNullOrWhiteSpace(accountId)) return null;
            string data = jwt[1].Replace('-', '+').Replace('_', '/');
            using var claims = JsonDocument.Parse(Convert.FromBase64String(data.PadRight((data.Length + 3) / 4 * 4, '=')));
            string? subject = claims.RootElement.GetProperty("sub").GetString();
            return string.IsNullOrWhiteSpace(subject) ? null : subject + ":" + accountId;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or FormatException or KeyNotFoundException) { return null; }
    }

    private static List<Process> DesktopProcesses()
    {
        var results = new List<Process>();
        foreach (var process in Process.GetProcesses())
        {
            try
            {
                string? executable = process.MainModule?.FileName;
                string? directory = Path.GetDirectoryName(executable);
                if (directory != null && directory.EndsWith(@"\app", StringComparison.OrdinalIgnoreCase) && directory.Contains(@"\OpenAI.Codex_", StringComparison.OrdinalIgnoreCase))
                    results.Add(process);
                else process.Dispose();
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { process.Dispose(); }
        }
        return results;
    }

    public static bool IsActiveAccount(string accountDirectory)
    {
        var processes = DesktopProcesses();
        try
        {
            if (processes.Count == 0) return false;
            string? local = Identity(Path.Combine(accountDirectory, "auth.json"));
            string? active = Identity(Path.Combine(DesktopDirectory, "auth.json"));
            return local != null && active != null && local == active;
        }
        finally { foreach (var process in processes) process.Dispose(); }
    }

    public static string? GetActiveAuthPath(string accountDirectory)
        => IsActiveAccount(accountDirectory) ? Path.Combine(DesktopDirectory, "auth.json") : null;

    private static async Task StopDesktopAsync(Action<string> progress)
    {
        var processes = DesktopProcesses();
        try
        {
            if (processes.Count == 0) { progress("Codex Desktop уже закрыт."); return; }
            progress("Закрываем Codex Desktop…");
            foreach (var process in processes)
            {
                try { if (!process.HasExited && process.MainWindowHandle != IntPtr.Zero) process.CloseMainWindow(); }
                catch (InvalidOperationException) { }
            }
            using (var grace = new CancellationTokenSource(TimeSpan.FromSeconds(4)))
            {
                try { await Task.WhenAll(processes.Select(process => process.WaitForExitAsync(grace.Token))); }
                catch (OperationCanceledException) { }
                catch (InvalidOperationException) { }
            }
            var remaining = processes.Where(process => { try { return !process.HasExited; } catch (InvalidOperationException) { return false; } }).ToList();
            if (remaining.Count > 0) progress("Завершаем фоновые процессы Codex Desktop…");
            foreach (var process in remaining)
            {
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception ex) { throw new InvalidOperationException("Не удалось завершить фоновый процесс Codex Desktop.", ex); }
            }
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try { await Task.WhenAll(remaining.Select(process => process.WaitForExitAsync(timeout.Token))); }
            catch (OperationCanceledException) { throw new InvalidOperationException("Фоновые процессы Codex Desktop не завершились."); }
            catch (InvalidOperationException) { }
        }
        finally { foreach (var process in processes) process.Dispose(); }

        var stillRunning = DesktopProcesses();
        try
        {
            if (stillRunning.Count > 0) throw new InvalidOperationException("Codex Desktop всё ещё запущен. Закройте его и повторите.");
        }
        finally { foreach (var process in stillRunning) process.Dispose(); }
    }

    public static async Task SwitchAsync(string accountDirectory, string accountsRoot, string backupRoot, Action<string> progress)
    {
        string source = Path.Combine(accountDirectory, "auth.json");
        if (!File.Exists(source) || Identity(source) == null)
            throw new InvalidOperationException("Сохранённая сессия недоступна. Добавьте аккаунт заново.");
        progress("Проверяем сохранённую сессию…");
        await StopDesktopAsync(progress);
        progress("Подготавливаем сохранённую сессию…");

        string destinationDirectory = DesktopDirectory;
        string destination = Path.Combine(destinationDirectory, "auth.json");
        string backup = Path.Combine(backupRoot, "auth-" + Guid.NewGuid().ToString("N") + ".json");
        string staging = Path.Combine(destinationDirectory, ".account-swapper-" + Guid.NewGuid().ToString("N") + ".tmp");
        bool hadPrevious = File.Exists(destination);
        bool replaced = false;
        byte[]? credentials = null;
        try
        {
            Directory.CreateDirectory(destinationDirectory);
            Directory.CreateDirectory(backupRoot);
            if (hadPrevious)
            {
                string? currentIdentity = Identity(destination);
                if (currentIdentity != null && Directory.Exists(accountsRoot))
                    foreach (string directory in Directory.EnumerateDirectories(accountsRoot))
                    {
                        if (!Guid.TryParseExact(Path.GetFileName(directory), "N", out _)) continue;
                        string stored = Path.Combine(directory, "auth.json");
                        if (Identity(stored) == currentIdentity) { File.Copy(destination, stored, true); break; }
                    }
            }
            credentials = await File.ReadAllBytesAsync(source);
            using (var auth = JsonDocument.Parse(credentials))
            {
                var tokens = auth.RootElement.GetProperty("tokens");
                foreach (string field in new[] { "id_token", "access_token", "refresh_token", "account_id" })
                    if (!tokens.TryGetProperty(field, out var value) || value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
                        throw new InvalidOperationException("Сохранённая сессия неполная. Добавьте аккаунт заново.");
            }
            await File.WriteAllBytesAsync(staging, credentials);
            if (hadPrevious)
            {
                File.Copy(destination, backup, false);
                progress("Резервная копия текущей сессии сохранена.");
            }
            File.Move(staging, destination, true);
            replaced = true;
            progress("Сессия заменена. Запускаем Codex Desktop…");
            LaunchDesktop();
            progress("Команда запуска выполнена.");
        }
        catch (Exception original)
        {
            if (replaced)
            {
                progress("Восстанавливаем прежнюю сессию…");
                try
                {
                    if (hadPrevious)
                    {
                        if (!File.Exists(backup)) throw new IOException("Резервная копия не найдена.");
                        File.Copy(backup, destination, true);
                    }
                    else if (File.Exists(destination)) File.Delete(destination);
                }
                catch (Exception restore) when (restore is IOException or UnauthorizedAccessException)
                {
                    throw new InvalidOperationException("Не удалось восстановить прежнюю сессию. Резервная копия сохранена в папке AccountSwapper\\desktop-backups.", restore);
                }
            }
            try { LaunchDesktop(); } catch (Exception) { }
            throw new InvalidOperationException("Не удалось переключить аккаунт: " + original.Message, original);
        }
        finally
        {
            if (credentials != null) Array.Clear(credentials);
            if (File.Exists(staging)) File.Delete(staging);
        }

    }
}

