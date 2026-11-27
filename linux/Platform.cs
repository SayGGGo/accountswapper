using System.Diagnostics;

namespace AccountSwapper;

internal static class CodexInstaller
{
    private static readonly SemaphoreSlim installLock = new(1, 1);
    private static string CliRoot => Path.Combine(Environment.GetEnvironmentVariable("XDG_DATA_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share"), "account-swapper", "codex-cli");

    public static async Task<string> EnsureInstalledAsync(Action<string> progress, CancellationToken cancellationToken)
    {
        await installLock.WaitAsync(cancellationToken);
        try
        {
            progress("Проверка OpenAI Codex…");
            var candidates = new List<string?> { Environment.GetEnvironmentVariable("ACCOUNT_SWAPPER_CODEX_EXE"), Path.Combine(CliRoot, "node_modules", ".bin", "codex"), "/usr/lib/chatgpt/resources/codex" };
            candidates.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Select(directory => Path.Combine(directory, "codex")));
            foreach (string? candidate in candidates.Distinct())
                if (!string.IsNullOrWhiteSpace(candidate) && await ValidAsync(candidate, cancellationToken)) return candidate;
            string? npm = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Select(directory => Path.Combine(directory, "npm")).FirstOrDefault(File.Exists);
            if (npm == null) throw new InvalidOperationException("Для установки Codex установите пакеты nodejs и npm, затем повторите.");
            Directory.CreateDirectory(CliRoot);
            progress("Установка официального OpenAI Codex…");
            var info = new ProcessStartInfo(npm) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
            foreach (string arg in new[] { "install", "--prefix", CliRoot, "--no-audit", "--no-fund", "@openai/codex@latest" }) info.ArgumentList.Add(arg);
            using var process = Process.Start(info) ?? throw new InvalidOperationException("Не удалось запустить npm.");
            var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var errors = process.StandardError.ReadToEndAsync(cancellationToken);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromMinutes(5));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { if (!process.HasExited) process.Kill(true); if (cancellationToken.IsCancellationRequested) throw; throw new TimeoutException("Время установки Codex истекло."); }
            if (process.ExitCode != 0) throw new InvalidOperationException("Не удалось установить Codex. Проверьте интернет и настройки npm. " + (await errors).Trim());
            string result = Path.Combine(CliRoot, "node_modules", ".bin", "codex");
            if (!await ValidAsync(result, cancellationToken)) throw new InvalidOperationException("Установленный Codex не запускается.");
            progress("OpenAI Codex готов.");
            return result;
        }
        finally { installLock.Release(); }
    }
    private static async Task<bool> ValidAsync(string candidate, CancellationToken cancellationToken)
    {
        if (!File.Exists(candidate)) return false;
        try
        {
            var info = new ProcessStartInfo(candidate) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            info.ArgumentList.Add("--version");
            using var process = Process.Start(info);
            if (process == null) return false;
            var output = process.StandardOutput.ReadToEndAsync(cancellationToken); _ = process.StandardError.ReadToEndAsync(cancellationToken);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken); timeout.CancelAfter(TimeSpan.FromSeconds(8));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { if (!process.HasExited) process.Kill(true); return false; }
            return process.ExitCode == 0 && (await output).Trim().StartsWith("codex-cli ", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { return false; }
    }
}
