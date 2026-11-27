using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;

namespace AccountSwapper;

internal sealed class CodexServer : IDisposable
{
    private readonly Process process;
    private readonly string accountDirectory;
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonElement>> pending = new();
    private readonly TaskCompletionSource<JsonElement> loginCompleted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int nextId;

    private CodexServer(string accountDirectory, string exe, bool configureAuthStore)
    {
        this.accountDirectory = accountDirectory;
        Directory.CreateDirectory(accountDirectory);
        if (configureAuthStore) File.WriteAllText(Path.Combine(accountDirectory, "config.toml"), "cli_auth_credentials_store = \"file\"\n");
        var start = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new System.Text.UTF8Encoding(false),
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
            CreateNoWindow = true,
            WorkingDirectory = accountDirectory
        };
        start.ArgumentList.Add("app-server");
        start.Environment["CODEX_HOME"] = accountDirectory;
        start.Environment.Remove("OPENAI_API_KEY");
        start.Environment.Remove("CODEX_API_KEY");
        process = Process.Start(start) ?? throw new InvalidOperationException("Не удалось запустить Codex App Server.");
        _ = process.StandardError.ReadToEndAsync();
        _ = ReadMessagesAsync();
    }

    public static async Task<CodexServer> CreateAsync(string accountDirectory, Action<string> progress, CancellationToken cancellationToken = default, bool configureAuthStore = true)
    {
        string exe = await CodexInstaller.EnsureInstalledAsync(progress, cancellationToken);
        return new CodexServer(accountDirectory, exe, configureAuthStore);
    }

    private async Task ReadMessagesAsync()
    {
        try
        {
            while (await process.StandardOutput.ReadLineAsync() is { } line)
            {
                using var document = JsonDocument.Parse(line);
                var message = document.RootElement;
                if (message.TryGetProperty("id", out var id) && id.TryGetInt32(out int number) && pending.TryRemove(number, out var completion))
                {
                    if (message.TryGetProperty("error", out var error)) completion.TrySetException(new InvalidOperationException(error.ToString()));
                    else if (message.TryGetProperty("result", out var result)) completion.TrySetResult(result.Clone());
                }
                else if (message.TryGetProperty("method", out var method) && method.GetString() == "account/login/completed" && message.TryGetProperty("params", out var payload))
                    loginCompleted.TrySetResult(payload.Clone());
            }
            throw new IOException("Codex App Server завершился.");
        }
        catch (Exception ex)
        {
            foreach (var item in pending) item.Value.TrySetException(ex);
            loginCompleted.TrySetException(ex);
        }
    }

    private async Task<JsonElement> RequestAsync(string method, object parameters)
    {
        int id = Interlocked.Increment(ref nextId);
        var completion = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        pending[id] = completion;
        await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new { id, method, @params = parameters }));
        await process.StandardInput.FlushAsync();
        return await completion.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }

    public async Task<(string Url, string LoginId)> StartLoginAsync()
    {
        await InitializeAsync();
        var result = await RequestAsync("account/login/start", new { type = "chatgpt" });
        string url = result.GetProperty("authUrl").GetString() ?? throw new InvalidOperationException("Сервер не вернул ссылку входа.");
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || (uri.Host != "auth.openai.com" && uri.Host != "chatgpt.com"))
            throw new InvalidOperationException("Сервер вернул неизвестный адрес входа.");
        return (url, result.GetProperty("loginId").GetString() ?? "");
    }

    public async Task InitializeAsync()
    {
        await RequestAsync("initialize", new { clientInfo = new { name = "account_swapper", title = "Account Swapper", version = "1.0.0" } });
        await process.StandardInput.WriteLineAsync("{\"method\":\"initialized\"}");
        await process.StandardInput.FlushAsync();
    }

    public async Task<JsonElement> ReadAccountAsync()
    {
        var result = await RequestAsync("account/read", new { refreshToken = false });
        if (!result.TryGetProperty("account", out var account) || account.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("Сессия аккаунта недоступна. Подключите его заново.");
        return account.Clone();
    }

    public async Task<JsonElement> ReadSnapshotAsync(JsonElement account)
    {
        JsonElement? limits = null;
        JsonElement? usage = null;
        string? limitsError = null;
        string? usageError = null;
        try { limits = await RequestAsync("account/rateLimits/read", new { }); }
        catch (Exception ex) { limitsError = ex.Message; }
        try { usage = await RequestAsync("account/usage/read", new { }); }
        catch (Exception ex) { usageError = ex.Message; }
        JsonElement? subscription = ReadSubscriptionClaims(account);
        return JsonSerializer.SerializeToElement(new { account, limits, usage, limitsError, usageError, subscription, fetchedAt = DateTimeOffset.UtcNow });
    }

    public Task<JsonElement> ResetLimitAsync(string idempotencyKey, string? creditId)
        => creditId == null
            ? RequestAsync("account/rateLimitResetCredit/consume", new { idempotencyKey })
            : RequestAsync("account/rateLimitResetCredit/consume", new { idempotencyKey, creditId });

    private JsonElement? ReadSubscriptionClaims(JsonElement account)
    {
        try
        {
            string path = Path.Combine(accountDirectory, "auth.json");
            if (!File.Exists(path)) return null;
            using var auth = JsonDocument.Parse(File.ReadAllText(path));
            var tokens = auth.RootElement.GetProperty("tokens");
            string token = tokens.GetProperty("id_token").GetString() ?? "";
            var parts = token.Split('.');
            if (parts.Length != 3) return null;
            string payload = parts[1].Replace('-', '+').Replace('_', '/');
            payload = payload.PadRight((payload.Length + 3) / 4 * 4, '=');
            using var claims = JsonDocument.Parse(Convert.FromBase64String(payload));
            if (!claims.RootElement.TryGetProperty("https://api.openai.com/auth", out var details)) return null;
            string? plan = details.TryGetProperty("chatgpt_plan_type", out var planValue) && planValue.ValueKind == JsonValueKind.String ? planValue.GetString() : null;
            string? accountPlan = account.TryGetProperty("planType", out var ap) && ap.ValueKind == JsonValueKind.String ? ap.GetString() : null;
            if (plan == null || accountPlan == null || !string.Equals(plan, accountPlan, StringComparison.OrdinalIgnoreCase)) return null;
            string? savedId = tokens.TryGetProperty("account_id", out var aid) && aid.ValueKind == JsonValueKind.String ? aid.GetString() : null;
            string? claimId = details.TryGetProperty("chatgpt_account_id", out var cid) && cid.ValueKind == JsonValueKind.String ? cid.GetString() : null;
            if (string.IsNullOrWhiteSpace(savedId) || string.IsNullOrWhiteSpace(claimId) || savedId != claimId) return null;
            string? start = details.TryGetProperty("chatgpt_subscription_active_start", out var startValue) && startValue.ValueKind == JsonValueKind.String ? startValue.GetString() : null;
            string? until = details.TryGetProperty("chatgpt_subscription_active_until", out var untilValue) && untilValue.ValueKind == JsonValueKind.String ? untilValue.GetString() : null;
            string? displayName = claims.RootElement.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String ? name.GetString() : null;
            long? issuedAt = claims.RootElement.TryGetProperty("iat", out var issued) && issued.TryGetInt64(out long timestamp) ? timestamp : null;
            return JsonSerializer.SerializeToElement(new { activeStart = start, activeUntil = until, displayName, issuedAt, source = "login_snapshot" });
        }
        catch (Exception ex) when (ex is IOException or JsonException or FormatException or InvalidOperationException or KeyNotFoundException) { return null; }
    }

    public async Task<JsonElement> WaitForAccountAsync(string loginId, CancellationToken cancellationToken)
    {
        var result = await loginCompleted.Task.WaitAsync(cancellationToken);
        if (result.GetProperty("loginId").GetString() != loginId || !result.GetProperty("success").GetBoolean())
            throw new InvalidOperationException(result.TryGetProperty("error", out var error) ? error.ToString() : "Вход не завершён.");
        return await ReadAccountAsync();
    }

    public void Dispose()
    {
        try { if (!process.HasExited) process.Kill(true); } catch (InvalidOperationException) { }
        process.Dispose();
    }
}




