using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace AccountSwapper;

internal sealed record ImportedAccount(string Id, JsonElement Snapshot);
internal sealed record ImportResult(IReadOnlyList<ImportedAccount> Accounts, int Skipped);

internal static class AccountTransfer
{
    private const int MaxAccounts = 1000;
    private const int MaxJsonBytes = 2 * 1024 * 1024;
    private const long MaxTotalBytes = 64L * 1024 * 1024;

    public static async Task<int> ExportAsync(string accountsRoot, string destination)
    {
        if (!Directory.Exists(accountsRoot)) throw new InvalidOperationException("Нет сохранённых аккаунтов для экспорта.");
        var accounts = new List<(string Id, byte[] Snapshot, byte[] Auth)>();
        long totalBytes = 0;
        foreach (string directory in Directory.EnumerateDirectories(accountsRoot))
        {
            string id = Path.GetFileName(directory);
            if (!Guid.TryParseExact(id, "N", out _) || (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) continue;
            string snapshotPath = Path.Combine(directory, "account.json");
            string authPath = Path.Combine(directory, "auth.json");
            if (!File.Exists(snapshotPath) || !File.Exists(authPath)) continue;
            if ((File.GetAttributes(snapshotPath) & FileAttributes.ReparsePoint) != 0 || (File.GetAttributes(authPath) & FileAttributes.ReparsePoint) != 0) continue;
            string activeAuth = CodexDesktopSwitcher.GetActiveAuthPath(directory) ?? authPath;
            byte[] snapshot = await ReadFileAsync(snapshotPath);
            byte[] auth = await ReadFileAsync(activeAuth);
            ValidateAccount(snapshot, auth);
            totalBytes += snapshot.LongLength + auth.LongLength;
            if (totalBytes > MaxTotalBytes) throw new InvalidOperationException("Общий размер данных аккаунтов слишком велик.");
            accounts.Add((id, snapshot, auth));
            if (accounts.Count > MaxAccounts) throw new InvalidOperationException("Слишком много аккаунтов для экспорта.");
        }
        if (accounts.Count == 0) throw new InvalidOperationException("Нет сохранённых аккаунтов с сессиями для экспорта.");
        string folder = Path.GetDirectoryName(Path.GetFullPath(destination)) ?? throw new InvalidOperationException("Не удалось определить папку экспорта.");
        string temporary = Path.Combine(folder, ".account-swapper-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, true))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: false))
            {
                await WriteEntryAsync(archive, "manifest.json", Encoding.UTF8.GetBytes("{\"format\":\"AccountSwapper\",\"version\":1}"));
                foreach (var account in accounts)
                {
                    await WriteEntryAsync(archive, $"accounts/{account.Id}/account.json", account.Snapshot);
                    await WriteEntryAsync(archive, $"accounts/{account.Id}/auth.json", account.Auth);
                }
            }
            File.Move(temporary, destination, true);
            return accounts.Count;
        }
        finally
        {
            foreach (var account in accounts) Array.Clear(account.Auth);
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    public static async Task<ImportResult> ImportAsync(string profileRoot, string source)
    {
        string accountsRoot = Path.GetFullPath(Path.Combine(profileRoot, "accounts"));
        string staging = Path.GetFullPath(Path.Combine(profileRoot, "import-" + Guid.NewGuid().ToString("N")));
        string profile = Path.GetFullPath(profileRoot);
        if (!staging.StartsWith(profile + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Некорректная папка импорта.");
        var added = new List<ImportedAccount>();
        var movedDirectories = new List<string>();
        int skipped = 0;
        Directory.CreateDirectory(staging);
        try
        {
            using var archive = ZipFile.OpenRead(source);
            if (archive.Entries.Count > MaxAccounts * 2 + 1) throw new InvalidOperationException("В архиве слишком много файлов.");
            if (archive.Entries.Sum(entry => entry.Length) > MaxTotalBytes) throw new InvalidOperationException("Общий размер данных в архиве слишком велик.");
            var manifestEntries = archive.Entries.Where(entry => entry.FullName == "manifest.json").ToArray();
            if (manifestEntries.Length != 1) throw new InvalidOperationException("В архиве отсутствует описание Account Swapper.");
            using (var manifest = JsonDocument.Parse(await ReadEntryAsync(manifestEntries[0])))
                if (!manifest.RootElement.TryGetProperty("format", out var format) || format.GetString() != "AccountSwapper" || !manifest.RootElement.TryGetProperty("version", out var version) || !version.TryGetInt32(out int number) || number != 1)
                    throw new InvalidOperationException("Этот формат файла не поддерживается.");

            var files = new Dictionary<string, (ZipArchiveEntry? Snapshot, ZipArchiveEntry? Auth)>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in archive.Entries)
            {
                if (entry.FullName == "manifest.json") continue;
                string[] parts = entry.FullName.Split('/');
                if (parts.Length != 3 || parts[0] != "accounts" || !Guid.TryParseExact(parts[1], "N", out _) || (parts[2] != "account.json" && parts[2] != "auth.json"))
                    throw new InvalidOperationException("Архив содержит неподдерживаемые файлы.");
                files.TryGetValue(parts[1], out var pair);
                if (parts[2] == "account.json")
                {
                    if (pair.Snapshot != null) throw new InvalidOperationException("В архиве повторяется файл аккаунта.");
                    pair.Snapshot = entry;
                }
                else
                {
                    if (pair.Auth != null) throw new InvalidOperationException("В архиве повторяется файл сессии.");
                    pair.Auth = entry;
                }
                files[parts[1]] = pair;
            }
            if (files.Count == 0) throw new InvalidOperationException("В архиве нет аккаунтов.");
            Directory.CreateDirectory(accountsRoot);
            foreach (var (id, pair) in files)
            {
                if (pair.Snapshot == null || pair.Auth == null) throw new InvalidOperationException("В архиве отсутствуют данные аккаунта или сессии.");
                byte[] snapshotBytes = await ReadEntryAsync(pair.Snapshot);
                byte[] authBytes = await ReadEntryAsync(pair.Auth);
                try
                {
                    ValidateAccount(snapshotBytes, authBytes);
                    string stagedDirectory = Path.Combine(staging, id);
                    Directory.CreateDirectory(stagedDirectory);
                    await File.WriteAllBytesAsync(Path.Combine(stagedDirectory, "account.json"), snapshotBytes);
                    string sessionFile = Path.Combine(stagedDirectory, "auth.json");
                    await File.WriteAllBytesAsync(sessionFile, authBytes);
                    if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(sessionFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                }
                finally { Array.Clear(authBytes); }
            }
            foreach (string stagedDirectory in Directory.EnumerateDirectories(staging))
            {
                string id = Path.GetFileName(stagedDirectory);
                string target = Path.GetFullPath(Path.Combine(accountsRoot, id));
                if (!target.StartsWith(accountsRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Некорректный путь аккаунта.");
                if (Directory.Exists(target) || File.Exists(target)) { skipped++; continue; }
                using var snapshot = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(stagedDirectory, "account.json")));
                Directory.Move(stagedDirectory, target);
                movedDirectories.Add(target);
                added.Add(new ImportedAccount(id, snapshot.RootElement.Clone()));
            }
            return new ImportResult(added, skipped);
        }
        catch
        {
            foreach (string directory in movedDirectories)
                if (directory.StartsWith(accountsRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && Directory.Exists(directory)) Directory.Delete(directory, true);
            throw;
        }
        finally { if (Directory.Exists(staging)) Directory.Delete(staging, true); }
    }

    private static async Task<byte[]> ReadFileAsync(string path)
    {
        var info = new FileInfo(path);
        if (info.Length > MaxJsonBytes) throw new InvalidOperationException("Файл аккаунта слишком велик.");
        return await File.ReadAllBytesAsync(path);
    }

    private static async Task<byte[]> ReadEntryAsync(ZipArchiveEntry entry)
    {
        if (entry.Length > MaxJsonBytes) throw new InvalidOperationException("Файл аккаунта в архиве слишком велик.");
        await using var source = entry.Open();
        using var memory = new MemoryStream();
        byte[] buffer = new byte[8192];
        int read;
        while ((read = await source.ReadAsync(buffer)) > 0)
        {
            if (memory.Length + read > MaxJsonBytes) throw new InvalidOperationException("Файл аккаунта в архиве слишком велик.");
            await memory.WriteAsync(buffer.AsMemory(0, read));
        }
        return memory.ToArray();
    }

    private static async Task WriteEntryAsync(ZipArchive archive, string name, byte[] data)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        await using var stream = entry.Open();
        await stream.WriteAsync(data);
    }

    private static void ValidateAccount(byte[] snapshot, byte[] auth)
    {
        try
        {
            using var account = JsonDocument.Parse(snapshot);
            if (account.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidOperationException();
            JsonElement profile = account.RootElement;
            if (profile.TryGetProperty("account", out var nested)) profile = nested;
            if (profile.ValueKind != JsonValueKind.Object || !profile.TryGetProperty("type", out var kind) || kind.ValueKind != JsonValueKind.String || kind.GetString() != "chatgpt") throw new InvalidOperationException();
            using var session = JsonDocument.Parse(auth);
            var tokens = session.RootElement.GetProperty("tokens");
            foreach (string field in new[] { "id_token", "access_token", "refresh_token", "account_id" })
                if (!tokens.TryGetProperty(field, out var value) || value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString())) throw new InvalidOperationException();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
        { throw new InvalidOperationException("Данные аккаунта или сессии имеют неверный формат.", ex); }
    }
}
