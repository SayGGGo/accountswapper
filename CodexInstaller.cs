using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace AccountSwapper;

internal static class CodexInstaller
{
    private static readonly string RuntimeDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AccountSwapper", "runtime");
    private static readonly string InstalledExe = Path.Combine(RuntimeDirectory, "codex.exe");

    public static async Task<string> EnsureInstalledAsync(Action<string> progress, CancellationToken cancellationToken)
    {
        progress("Проверка установленного OpenAI Codex…");
        string? appExe = await FindDesktopCodexAsync(cancellationToken);
        if (appExe != null && await IsWorkingCodexAsync(appExe, cancellationToken))
        {
            progress("Найден Codex из установленного приложения.");
            return appExe;
        }
        foreach (string path in CandidatePaths())
        {
            if (!await IsWorkingCodexAsync(path, cancellationToken)) continue;
            progress("Рабочий OpenAI Codex найден.");
            return path;
        }

        if (!Environment.Is64BitOperatingSystem || System.Runtime.InteropServices.RuntimeInformation.OSArchitecture != System.Runtime.InteropServices.Architecture.X64)
            throw new InvalidOperationException("Автоматическая установка пока поддерживает Windows x64.");

        progress("Установка OpenAI Codex…");
        Directory.CreateDirectory(RuntimeDirectory);
        using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("AccountSwapper", "1.0"));
        progress("Получение информации об официальном релизе…");
        using var metadata = JsonDocument.Parse(await client.GetStringAsync("https://api.github.com/repos/openai/codex/releases/latest", cancellationToken));
        JsonElement asset = default;
        foreach (var item in metadata.RootElement.GetProperty("assets").EnumerateArray())
            if (item.GetProperty("name").GetString() == "codex-x86_64-pc-windows-msvc.exe.tar.gz") { asset = item; break; }
        if (asset.ValueKind == JsonValueKind.Undefined) throw new InvalidOperationException("Официальный релиз Codex для Windows x64 не найден.");
        string url = asset.GetProperty("browser_download_url").GetString() ?? "";
        string digest = asset.TryGetProperty("digest", out var d) ? d.GetString() ?? "" : "";
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https" || uri.Host != "github.com" || !uri.AbsolutePath.StartsWith("/openai/codex/releases/download/", StringComparison.Ordinal) || !digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Не удалось проверить источник или контрольную сумму Codex.");

        string tag = metadata.RootElement.GetProperty("tag_name").GetString() ?? "";
        string version = tag.StartsWith("rust-v", StringComparison.Ordinal) ? tag[6..] : "";
        if (version.Length == 0 || version.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '.' or '-')))
            throw new InvalidOperationException("Некорректная версия релиза Codex.");
        var sources = new[] { new Uri($"https://releases.openai.com/codex/releases/{version}/codex-x86_64-pc-windows-msvc.exe.tar.gz"), uri };
        string temporary = Path.Combine(RuntimeDirectory, "codex-download-" + Guid.NewGuid().ToString("N") + ".tmp");
        string temporaryExe = Path.Combine(RuntimeDirectory, "codex-extract-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            Exception? lastError = null;
            bool downloaded = false;
            for (int i = 0; i < sources.Length; i++)
            {
                try
                {
                    progress(i == 0 ? "Загрузка из OpenAI…" : "Повторная загрузка через GitHub…");
                    await DownloadWithRangesAsync(client, sources[i], temporary, progress, cancellationToken);
                    progress("Проверка контрольной суммы…");
                    await using var input = File.OpenRead(temporary);
                    string actual = Convert.ToHexString(await SHA256.HashDataAsync(input, cancellationToken));
                    if (!actual.Equals(digest[7..], StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Контрольная сумма архива не совпала.");
                    downloaded = true;
                    break;
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or TimeoutException or InvalidOperationException)
                {
                    lastError = ex;
                    progress("Источник недоступен: " + ex.Message);
                }
            }
            if (!downloaded) throw new InvalidOperationException("Не удалось загрузить Codex ни с одного источника. " + lastError?.Message, lastError);
            progress("Распаковка Codex…");
            await using (var archive = File.OpenRead(temporary))
            await using (var gzip = new System.IO.Compression.GZipStream(archive, System.IO.Compression.CompressionMode.Decompress))
            using (var tar = new System.Formats.Tar.TarReader(gzip))
            {
                System.Formats.Tar.TarEntry? entry;
                bool found = false;
                while ((entry = await tar.GetNextEntryAsync(cancellationToken: cancellationToken)) != null)
                {
                    if (Path.GetFileName(entry.Name) != "codex-x86_64-pc-windows-msvc.exe" || entry.DataStream == null) continue;
                    if (found) throw new InvalidOperationException("В архиве обнаружено несколько файлов Codex.");
                    found = true;
                    await using var destination = new FileStream(temporaryExe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
                    await entry.DataStream.CopyToAsync(destination, cancellationToken);
                }
                if (!found) throw new InvalidOperationException("Исполняемый файл Codex не найден в архиве.");
            }
            progress("Проверка запуска Codex…");
            if (!await IsWorkingCodexAsync(temporaryExe, cancellationToken)) throw new InvalidOperationException("Загруженный Codex не запускается.");
            File.Move(temporaryExe, InstalledExe, true);
            progress("OpenAI Codex готов к работе.");
            return InstalledExe;
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
            if (File.Exists(temporaryExe)) File.Delete(temporaryExe);
        }
    }

    private static async Task DownloadWithRangesAsync(HttpClient client, Uri uri, string destinationPath, Action<string> progress, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Range = new RangeHeaderValue(0, 0);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            long total = response.Content.Headers.ContentRange?.Length ?? 0;
            if (response.StatusCode != System.Net.HttpStatusCode.PartialContent || total < 6 * 1024 * 1024)
            {
                progress("Сервер не поддерживает параллельную загрузку. Используется обычная загрузка.");
                await DownloadAsync(client, uri, destinationPath, progress, cancellationToken);
                return;
            }
            progress("Ускоренная загрузка: 6 потоков.");
            await using var destination = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.Read, 1, FileOptions.Asynchronous | FileOptions.RandomAccess);
            destination.SetLength(total);
            long completed = 0;
            long lastReported = 0;
            const int count = 6;
            async Task DownloadPartAsync(long first, long last)
            {
                using var partRequest = new HttpRequestMessage(HttpMethod.Get, uri);
                partRequest.Headers.Range = new RangeHeaderValue(first, last);
                using var headerTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                headerTimeout.CancelAfter(TimeSpan.FromSeconds(30));
                HttpResponseMessage partResponse;
                try { partResponse = await client.SendAsync(partRequest, HttpCompletionOption.ResponseHeadersRead, headerTimeout.Token); }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { throw new TimeoutException("Сервер не ответил за 30 секунд."); }
                using (partResponse)
                {
                    var contentRange = partResponse.Content.Headers.ContentRange;
                    if (partResponse.StatusCode != System.Net.HttpStatusCode.PartialContent || contentRange?.From != first || contentRange.To != last || contentRange.Length != total)
                        throw new IOException("Сервер не подтвердил диапазон файла.");
                    await using var stream = await partResponse.Content.ReadAsStreamAsync(cancellationToken);
                    byte[] buffer = new byte[81920];
                    long offset = first;
                    while (offset <= last)
                    {
                        using var readTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                        readTimeout.CancelAfter(TimeSpan.FromSeconds(30));
                        int read;
                        try { read = await stream.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, last - offset + 1)), readTimeout.Token); }
                        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { throw new TimeoutException("Загрузка остановилась более чем на 30 секунд."); }
                        if (read == 0) throw new IOException("Загрузка части файла прервалась.");
                        await RandomAccess.WriteAsync(destination.SafeFileHandle, buffer.AsMemory(0, read), offset, cancellationToken);
                        offset += read;
                        long current = Interlocked.Add(ref completed, read);
                        long previous = Interlocked.Read(ref lastReported);
                        if ((current - previous >= 1_048_576 || current == total) && Interlocked.CompareExchange(ref lastReported, current, previous) == previous)
                            progress($"Загружено {current / 1048576.0:F1} МБ из {total / 1048576.0:F1} МБ ({current * 100 / total}%)");
                    }
                }
            }
            var tasks = new List<Task>();
            for (int i = 0; i < count; i++)
            {
                long first = total * i / count;
                long last = total * (i + 1) / count - 1;
                tasks.Add(DownloadPartAsync(first, last));
            }
            await Task.WhenAll(tasks);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("Сервер не ответил за 15 секунд.");
        }
    }

    private static async Task DownloadAsync(HttpClient client, Uri uri, string destinationPath, Action<string> progress, CancellationToken cancellationToken)
    {
        using var headerTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        headerTimeout.CancelAfter(TimeSpan.FromSeconds(30));
        HttpResponseMessage response;
        try { response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, headerTimeout.Token); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { throw new TimeoutException("Сервер не ответил за 30 секунд."); }
        using (response)
        {
            response.EnsureSuccessStatusCode();
            await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
            await using var destination = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);
            byte[] buffer = new byte[81920];
            long total = response.Content.Headers.ContentLength ?? 0;
            long downloaded = 0;
            long lastReported = -1_048_576;
            while (true)
            {
                using var readTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                readTimeout.CancelAfter(TimeSpan.FromSeconds(30));
                int read;
                try { read = await source.ReadAsync(buffer, readTimeout.Token); }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { throw new TimeoutException("Загрузка остановилась более чем на 30 секунд."); }
                if (read == 0) break;
                await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                downloaded += read;
                if (downloaded - lastReported >= 1_048_576 || (total > 0 && downloaded == total))
                {
                    lastReported = downloaded;
                    string size = $"{downloaded / 1048576.0:F1} МБ";
                    progress(total > 0 ? $"Загружено {size} из {total / 1048576.0:F1} МБ ({downloaded * 100 / total}%)" : $"Загружено {size}");
                }
            }
            if (total > 0 && downloaded != total) throw new IOException("Загрузка оборвалась до получения всего файла.");
        }
    }

    private static async Task<string?> FindDesktopCodexAsync(CancellationToken cancellationToken)
    {
        try
        {
            var start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe")) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
            start.ArgumentList.Add("-NoProfile");
            start.ArgumentList.Add("-NonInteractive");
            start.ArgumentList.Add("-Command");
            start.ArgumentList.Add("$p = Get-AppxPackage -Name OpenAI.Codex -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty InstallLocation; if ($p) { Join-Path $p 'app/resources/codex.exe' }");
            using var process = Process.Start(start);
            if (process == null) return null;
            var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            _ = process.StandardError.ReadToEndAsync(cancellationToken);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { process.Kill(true); return null; }
            string path = (await output).Trim();
            return File.Exists(path) ? path : null;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException) { return null; }
    }

    private static IEnumerable<string> CandidatePaths()
    {
        string? configured = Environment.GetEnvironmentVariable("ACCOUNT_SWAPPER_CODEX_EXE");
        if (!string.IsNullOrWhiteSpace(configured)) yield return configured;
        yield return InstalledExe;
        foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            yield return Path.Combine(directory.Trim(), "codex.exe");
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        yield return Path.Combine(appData, "npm", "node_modules", "@openai", "codex", "node_modules", "@openai", "codex-win32-x64", "vendor", "x86_64-pc-windows-msvc", "bin", "codex.exe");
    }

    private static async Task<bool> IsWorkingCodexAsync(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path)) return false;
        try
        {
            var start = new ProcessStartInfo(path) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
            start.ArgumentList.Add("--version");
            using var process = Process.Start(start);
            if (process == null) return false;
            var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var errors = process.StandardError.ReadToEndAsync(cancellationToken);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { process.Kill(true); return false; }
            return process.ExitCode == 0 && (await output).StartsWith("codex-cli ", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException) { return false; }
    }
}

