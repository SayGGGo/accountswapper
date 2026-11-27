using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Text.Json;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Drawing.Drawing2D;

namespace AccountSwapper;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var instance = new Mutex(true, @"Local\AccountSwapper.SingleInstance", out bool firstInstance);
        using var activation = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\AccountSwapper.Activate");
        if (!firstInstance) { activation.Set(); return; }
        ApplicationConfiguration.Initialize();
        using var window = new MainWindow();
        using var stop = new CancellationTokenSource();
        int pendingActivation = 0;
        var listener = Task.Run(() =>
        {
            WaitHandle[] handles = { activation, stop.Token.WaitHandle };
            while (WaitHandle.WaitAny(handles) == 0)
            {
                try { if (window.IsHandleCreated && !window.IsDisposed) window.BeginInvoke(window.ActivateExisting); else Interlocked.Exchange(ref pendingActivation, 1); }
                catch (InvalidOperationException) { }
            }
        });
        window.Shown += (_, _) => { if (Interlocked.Exchange(ref pendingActivation, 0) != 0) window.ActivateExisting(); };
        try { Application.Run(window); }
        finally { stop.Cancel(); listener.GetAwaiter().GetResult(); }
    }
}

internal sealed class MainWindow : Form
{
    private WebView2 web = null!;
    private readonly Label startupLabel = new() { Dock = DockStyle.Fill, Text = "Account Swapper", TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.FromArgb(220, 220, 220), BackColor = Color.Black, Font = new Font("Segoe UI", 15, FontStyle.Regular) };
    private string? pendingAccountDirectory;
    private bool loginInProgress;
    private LoginWindow? activeLoginWindow;
    private readonly Dictionary<string, string> resetKeys = new();
    private readonly HashSet<string> accountOperations = new();
    private readonly System.Windows.Forms.Timer refreshTimer = new() { Interval = 5 * 60 * 1000 };
    private bool refreshAllRunning;
    private bool switchingDesktop;
    private bool transferInProgress;
    private bool expanded;
    private bool resizingAnimation;
    private JsonElement pendingAccount;
    private readonly string profileRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AccountSwapper");

    public MainWindow()
    {
        Text = "Account Swapper";
        FormBorderStyle = FormBorderStyle.None;
        Size = new Size(1000, 720);
        MinimumSize = new Size(450, 580);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.Black;
        Controls.Add(startupLabel);
        Shown += (_, _) => { Update(); BeginInvoke(() => InitializeAsync(null, EventArgs.Empty)); };
        Shown += (_, _) => BeginInvoke(EnsureStartMenuShortcut);
        Resize += (_, _) =>
        {
            UpdateWindowRegion();
            if (web?.CoreWebView2 != null) SendToPage(new { type = "window-state", maximized = expanded });
        };
        Shown += (_, _) => UpdateWindowRegion();
        refreshTimer.Tick += async (_, _) => await RefreshAllAccountsAsync();
        FormClosed += (_, _) => refreshTimer.Dispose();
    }

    public void ActivateExisting()
    {
        if (IsDisposed) return;
        if (WindowState == FormWindowState.Minimized) WindowState = expanded ? FormWindowState.Maximized : FormWindowState.Normal;
        Show(); Activate();
        SetForegroundWindow(Handle);
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr handle);

    private void EnsureStartMenuShortcut()
    {
        try
        {
            string? executable = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(executable) || !File.Exists(executable)) return;
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            if (string.IsNullOrWhiteSpace(programs)) return;
            string path = Path.Combine(programs, "Account Swapper.lnk");
            Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return;
            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic shortcut = shell.CreateShortcut(path);
            shortcut.TargetPath = executable;
            shortcut.WorkingDirectory = Path.GetDirectoryName(executable)!;
            shortcut.IconLocation = executable + ",0";
            shortcut.Description = "Account Swapper";
            shortcut.Save();
            Marshal.FinalReleaseComObject(shortcut);
            Marshal.FinalReleaseComObject(shell);
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException) { }
    }

    private Task ToggleExpandedAsync()
    {
        if (resizingAnimation || IsDisposed) return Task.CompletedTask;
        resizingAnimation = true;
        try
        {
            expanded = !expanded;
            WindowState = expanded ? FormWindowState.Maximized : FormWindowState.Normal;
            UpdateWindowRegion();
            if (web?.CoreWebView2 != null) SendToPage(new { type = "window-state", maximized = expanded });
        }
        finally { resizingAnimation = false; }
        return Task.CompletedTask;
    }

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();
    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

    private void UpdateWindowRegion()
    {
        Region? previous = Region;
        if (expanded) Region = null;
        else
        {
            const int diameter = 24;
            using var path = new GraphicsPath();
            path.AddArc(0, 0, diameter, diameter, 180, 90);
            path.AddArc(Width - diameter, 0, diameter, diameter, 270, 90);
            path.AddArc(Width - diameter, Height - diameter, diameter, diameter, 0, 90);
            path.AddArc(0, Height - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            Region = new Region(path);
        }
        previous?.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public NativePoint Reserved;
        public NativePoint MaxSize;
        public NativePoint MaxPosition;
        public NativePoint MinTrackSize;
        public NativePoint MaxTrackSize;
    }

    protected override void WndProc(ref Message message)
    {
        const int getMinMaxInfo = 0x24;
        if (message.Msg == getMinMaxInfo && message.LParam != IntPtr.Zero)
        {
            base.WndProc(ref message);
            var monitor = Screen.FromHandle(message.HWnd);
            var info = Marshal.PtrToStructure<MinMaxInfo>(message.LParam);
            info.MaxPosition.X = monitor.WorkingArea.Left - monitor.Bounds.Left;
            info.MaxPosition.Y = monitor.WorkingArea.Top - monitor.Bounds.Top;
            info.MaxSize.X = monitor.WorkingArea.Width;
            info.MaxSize.Y = monitor.WorkingArea.Height;
            Marshal.StructureToPtr(info, message.LParam, false);
            return;
        }
        const int hitTest = 0x84;
        if (message.Msg == hitTest && WindowState == FormWindowState.Normal && !expanded && !resizingAnimation)
        {
            var position = PointToClient(Cursor.Position);
            int edge = Math.Max(6, DeviceDpi * 8 / 96);
            bool left = position.X < edge, right = position.X >= ClientSize.Width - edge;
            bool top = position.Y < edge, bottom = position.Y >= ClientSize.Height - edge;
            int result = top && left ? 13 : top && right ? 14 : bottom && left ? 16 : bottom && right ? 17 : left ? 10 : right ? 11 : top ? 12 : bottom ? 15 : 0;
            if (result != 0) { message.Result = (IntPtr)result; return; }
        }
        base.WndProc(ref message);
    }

    private async void InitializeAsync(object? sender, EventArgs e)
    {
        try
        {
            web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.Black, Visible = false };
            Controls.Add(web);
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(profileRoot, "interface"));
            await web.EnsureCoreWebView2Async(environment);
            web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            var assets = Path.Combine(profileRoot, "assets");
            Directory.CreateDirectory(assets);
            using (var stream = typeof(MainWindow).Assembly.GetManifestResourceStream("AccountSwapper.index.html") ?? throw new InvalidOperationException("Интерфейс не найден."))
            using (var target = File.Create(Path.Combine(assets, "index.html"))) stream.CopyTo(target);
            web.CoreWebView2.SetVirtualHostNameToFolderMapping("app.local", assets, CoreWebView2HostResourceAccessKind.DenyCors);
            web.CoreWebView2.WebMessageReceived += async (_, args) =>
            {
                if (!Uri.TryCreate(args.Source, UriKind.Absolute, out var origin) || origin.Host != "app.local") return;
                try
                {
                    using var document = JsonDocument.Parse(args.WebMessageAsJson);
                    var data = document.RootElement;
                    string? type = data.GetProperty("type").GetString();
                    if (type == "window-drag")
                    {
                        if (WindowState == FormWindowState.Normal && !expanded && !resizingAnimation) { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); }
                    }
                    else if (type == "window-resize")
                    {
                        if (WindowState == FormWindowState.Normal && !expanded && !resizingAnimation) { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)17, IntPtr.Zero); }
                    }
                    else if (type == "window-minimize") WindowState = FormWindowState.Minimized;
                    else if (type == "window-maximize") await ToggleExpandedAsync();
                    else if (type == "window-close") Close();
                    else if (type == "export-accounts")
                        await TransferAccountsAsync(false);
                    else if (type == "import-accounts")
                        await TransferAccountsAsync(true);
                    else if (type == "open-login")
                        await BeginLoginAsync(data.GetProperty("email").GetString() ?? "", data.GetProperty("password").GetString() ?? "", data.GetProperty("secret").GetString() ?? "");
                    else if (type == "show-login")
                        activeLoginWindow?.Reveal();
                    else if (type == "refresh-account")
                        await RefreshAccountAsync(data.GetProperty("id").GetString() ?? "");
                    else if (type == "reset-account-limit")
                        await ResetAccountLimitAsync(data.GetProperty("id").GetString() ?? "", data.TryGetProperty("creditId", out var creditValue) && creditValue.ValueKind == JsonValueKind.String ? creditValue.GetString() : null);
                    else if (type == "switch-account")
                        await SwitchAccountAsync(data.GetProperty("id").GetString() ?? "", data.TryGetProperty("target", out var target) ? target.GetString() ?? "app" : "app");
                    else if (type == "delete-account")
                        DeleteAccount(data.GetProperty("id").GetString() ?? "");
                    else if (type == "confirm-account")
                        await ConfirmAccountAsync();
                    else if (type == "cancel-account")
                    {
                        if (pendingAccountDirectory != null) Directory.Delete(pendingAccountDirectory, true);
                        pendingAccountDirectory = null;
                        SendToPage(new { type = "account-cancelled" });
                    }
                }
                catch (Exception ex) { SendToPage(new { type = "login-error", message = ex.Message }); }
            };
            web.CoreWebView2.NavigationCompleted += (_, _) =>
            {
                web.Visible = true;
                web.BringToFront();
                startupLabel.Visible = false;
                string accountsRoot = Path.Combine(profileRoot, "accounts");
                var accounts = new List<object>();
                if (Directory.Exists(accountsRoot))
                    foreach (string file in Directory.EnumerateFiles(accountsRoot, "account.json", SearchOption.AllDirectories))
                        try
                        {
                            using var item = JsonDocument.Parse(File.ReadAllText(file));
                            string? id = Path.GetFileName(Path.GetDirectoryName(file));
                            if (Guid.TryParseExact(id, "N", out _)) accounts.Add(new { id, snapshot = item.RootElement.Clone() });
                        }
                        catch (Exception ex) when (ex is IOException or JsonException) { }
                SendToPage(new { type = "account-list", accounts });
                SendToPage(new { type = "window-state", maximized = expanded });
                refreshTimer.Start();
                _ = RefreshAllAccountsAsync();
            };
            web.Source = new Uri("https://app.local/index.html");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Ошибка WebView2", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
    private void SendToPage(object message) => web.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(message));

    private async Task BeginLoginAsync(string email, string password, string secret)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(secret)) throw new InvalidOperationException("Заполните email, пароль и ключ 2FA.");
        if (transferInProgress) throw new InvalidOperationException("Дождитесь завершения переноса аккаунтов.");
        if (loginInProgress) throw new InvalidOperationException("Вход уже выполняется.");
        loginInProgress = true;
        try
        {
        string directory = Path.Combine(profileRoot, "accounts", Guid.NewGuid().ToString("N"));
        SendToPage(new { type = "login-starting", message = "Проверка компонентов…" });
        using var server = await CodexServer.CreateAsync(directory, status => SendToPage(new { type = "login-starting", message = status }));
        SendToPage(new { type = "login-starting", message = "Запуск сервера авторизации…" });
        var (url, loginId) = await server.StartLoginAsync();
        SendToPage(new { type = "login-starting", message = "Ожидание завершения входа…" });
        using var cancelled = new CancellationTokenSource();
        using var window = new LoginWindow(directory, email, password, secret, url);
        window.PhoneVerificationRequired += () => SendToPage(new { type = "login-starting", message = "Требуется подтверждение телефона. Завершите его в открывшемся окне — затем подключение продолжится автоматически." });
        activeLoginWindow = window;
        window.FormClosed += (_, _) => cancelled.Cancel();
        window.Show(this);
        SendToPage(new { type = "login-window-available" });
        try
        {
            JsonElement account = await server.WaitForAccountAsync(loginId, cancelled.Token);
            window.Close();
            activeLoginWindow = null;
            SendToPage(new { type = "login-starting", message = "Аккаунт найден. Получаем лимиты…" });
            JsonElement snapshot = await server.ReadSnapshotAsync(account);
            pendingAccountDirectory = directory;
            pendingAccount = snapshot;
            SendToPage(new { type = "account-preview", snapshot });
        }
        catch (OperationCanceledException) { SendToPage(new { type = "login-cancelled" }); }
        }
        finally { activeLoginWindow = null; loginInProgress = false; }
    }

    private async Task ConfirmAccountAsync()
    {
        if (pendingAccountDirectory == null) throw new InvalidOperationException("Сначала завершите вход.");
        string id = Path.GetFileName(pendingAccountDirectory);
        string path = Path.Combine(pendingAccountDirectory, "account.json");
        await File.WriteAllTextAsync(path, pendingAccount.GetRawText());
        pendingAccountDirectory = null;
        SendToPage(new { type = "account-confirmed", id, snapshot = pendingAccount });
    }
    private async Task RefreshAccountAsync(string id, bool automatic = false)
    {
        if (!Guid.TryParseExact(id, "N", out _)) throw new InvalidOperationException("Некорректный идентификатор аккаунта.");
        string directory = Path.Combine(profileRoot, "accounts", id);
        if (!File.Exists(Path.Combine(directory, "account.json"))) throw new InvalidOperationException("Аккаунт не найден.");
        if (switchingDesktop || transferInProgress || !accountOperations.Add(id)) { if (!automatic) SendToPage(new { type = "account-refresh-error", id, message = "Дождитесь завершения операции с аккаунтом." }); return; }
        try
        {
            string? activeAuth = await Task.Run(() => CodexDesktopSwitcher.GetActiveAuthPath(directory));
            if (!automatic) SendToPage(new { type = "account-refreshing", id });
            string serverDirectory = activeAuth == null ? directory : Path.GetDirectoryName(activeAuth)!;
            using var server = await CodexServer.CreateAsync(serverDirectory, _ => { }, configureAuthStore: activeAuth == null);
            await server.InitializeAsync();
            JsonElement account = await server.ReadAccountAsync();
            JsonElement snapshot = await server.ReadSnapshotAsync(account);
            await File.WriteAllTextAsync(Path.Combine(directory, "account.json"), snapshot.GetRawText());
            SendToPage(new { type = "account-refreshed", id, snapshot });
        }
        catch (Exception ex) { SendToPage(new { type = "account-refresh-error", id, automatic, message = automatic ? "Не удалось обновить данные. Проверьте соединение или войдите заново." : ex.Message }); }
        finally { accountOperations.Remove(id); }
    }

    private async Task ResetAccountLimitAsync(string id, string? creditId)
    {
        if (!Guid.TryParseExact(id, "N", out _)) { SendToPage(new { type = "account-reset-error", id, message = "Некорректный идентификатор аккаунта." }); return; }
        string directory = Path.Combine(profileRoot, "accounts", id);
        if (!File.Exists(Path.Combine(directory, "account.json"))) { SendToPage(new { type = "account-reset-error", id, message = "Аккаунт не найден." }); return; }
        if (switchingDesktop || transferInProgress || !accountOperations.Add(id)) { SendToPage(new { type = "account-reset-error", id, message = "Дождитесь завершения операции с аккаунтом." }); return; }
        try
        {
            if (await Task.Run(() => CodexDesktopSwitcher.IsActiveAccount(directory))) throw new InvalidOperationException("Закройте Codex Desktop перед сбросом лимита этого аккаунта.");
            SendToPage(new { type = "account-resetting", id });
            using var server = await CodexServer.CreateAsync(directory, _ => { });
            await server.InitializeAsync();
            JsonElement account = await server.ReadAccountAsync();
            string operationKey = id + ":" + (creditId ?? "default");
            if (!resetKeys.TryGetValue(operationKey, out string? key))
                resetKeys[operationKey] = key = Guid.NewGuid().ToString();
            JsonElement result = await server.ResetLimitAsync(key, creditId);
            resetKeys.Remove(operationKey);
            string? outcome = result.TryGetProperty("outcome", out var value) ? value.GetString() : null;
            JsonElement snapshot = await server.ReadSnapshotAsync(account);
            await File.WriteAllTextAsync(Path.Combine(directory, "account.json"), snapshot.GetRawText());
            SendToPage(new { type = "account-reset-completed", id, snapshot, outcome });
        }
        catch (Exception ex) { SendToPage(new { type = "account-reset-error", id, message = ex.Message }); }
        finally { accountOperations.Remove(id); }
    }

    private async Task RefreshAllAccountsAsync()
    {
        if (refreshAllRunning || switchingDesktop || transferInProgress || IsDisposed) return;
        refreshAllRunning = true;
        try
        {
            string root = Path.Combine(profileRoot, "accounts");
            if (!Directory.Exists(root)) return;
            var directories = Directory.EnumerateDirectories(root).Where(directory => Guid.TryParseExact(Path.GetFileName(directory), "N", out _) && File.Exists(Path.Combine(directory, "account.json"))).ToArray();
            foreach (var group in directories.Chunk(3))
            {
                if (IsDisposed || switchingDesktop || transferInProgress) break;
                await Task.WhenAll(group.Select(directory => RefreshAccountAsync(Path.GetFileName(directory), true)));
            }
        }
        finally { refreshAllRunning = false; }
    }

    private async Task SwitchAccountAsync(string id, string target)
    {
        if (!Guid.TryParseExact(id, "N", out _)) { SendToPage(new { type = "account-switch-error", id, message = "Некорректный идентификатор аккаунта." }); return; }
        string root = Path.Combine(profileRoot, "accounts");
        string directory = Path.Combine(root, id);
        if (!File.Exists(Path.Combine(directory, "account.json"))) { SendToPage(new { type = "account-switch-error", id, message = "Аккаунт не найден." }); return; }
        if (switchingDesktop || transferInProgress || accountOperations.Count != 0) { SendToPage(new { type = "account-switch-error", id, message = "Дождитесь завершения обновления аккаунтов." }); return; }
        switchingDesktop = true;
        try
        {
            SendToPage(new { type = "account-switching", id });
            if (target == "cli") await CodexCliSwitcher.SwitchAsync(directory, Path.Combine(profileRoot, "desktop-backups"), status => SendToPage(new { type = "account-switch-progress", message = status }));
            else if (target == "app") await CodexDesktopSwitcher.SwitchAsync(directory, root, Path.Combine(profileRoot, "desktop-backups"), status => SendToPage(new { type = "account-switch-progress", message = status }));
            else throw new InvalidOperationException("Неизвестный вариант входа.");
            SendToPage(new { type = "account-switched", id, target });
        }
        catch (Exception ex) { SendToPage(new { type = "account-switch-error", id, message = ex.Message }); }
        finally { switchingDesktop = false; }
    }

    private async Task TransferAccountsAsync(bool importing)
    {
        if (transferInProgress || switchingDesktop || loginInProgress || accountOperations.Count != 0)
        {
            SendToPage(new { type = "transfer-error", message = "Дождитесь завершения текущей операции с аккаунтами." });
            return;
        }
        using FileDialog dialog = importing
            ? new OpenFileDialog { Title = "Импорт аккаунтов", Filter = "Архив Account Swapper (*.zip)|*.zip", CheckFileExists = true, Multiselect = false }
            : new SaveFileDialog { Title = "Экспорт аккаунтов", Filter = "Архив Account Swapper (*.zip)|*.zip", FileName = "account-swapper-backup.zip", AddExtension = true, DefaultExt = "zip", OverwritePrompt = true };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (transferInProgress || switchingDesktop || loginInProgress || accountOperations.Count != 0)
        {
            SendToPage(new { type = "transfer-error", message = "Дождитесь завершения текущей операции с аккаунтами." });
            return;
        }
        transferInProgress = true;
        SendToPage(new { type = "transfer-busy", busy = true });
        try
        {
            if (importing)
            {
                var result = await AccountTransfer.ImportAsync(profileRoot, dialog.FileName);
                string message = $"Импортировано: {result.Accounts.Count}" + (result.Skipped > 0 ? $", уже существуют: {result.Skipped}" : "");
                SendToPage(new { type = "transfer-complete", message, accounts = result.Accounts.Select(item => new { id = item.Id, snapshot = item.Snapshot }) });
                _ = RefreshAfterTransferAsync();
            }
            else
            {
                int count = await AccountTransfer.ExportAsync(Path.Combine(profileRoot, "accounts"), dialog.FileName);
                SendToPage(new { type = "transfer-complete", message = $"Экспортировано аккаунтов: {count}" });
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.IO.InvalidDataException or JsonException)
        {
            SendToPage(new { type = "transfer-error", message = ex.Message });
        }
        finally
        {
            transferInProgress = false;
            SendToPage(new { type = "transfer-busy", busy = false });
        }
    }

    private async Task RefreshAfterTransferAsync()
    {
        await Task.Yield();
        if (!IsDisposed) await RefreshAllAccountsAsync();
    }

    private void DeleteAccount(string id)
    {
        if (!Guid.TryParseExact(id, "N", out _)) { SendToPage(new { type = "account-delete-error", id, message = "Некорректный идентификатор аккаунта." }); return; }
        if (switchingDesktop || transferInProgress || accountOperations.Contains(id)) { SendToPage(new { type = "account-delete-error", id, message = "Дождитесь завершения операции с аккаунтом." }); return; }
        string accountsRoot = Path.GetFullPath(Path.Combine(profileRoot, "accounts"));
        string directory = Path.GetFullPath(Path.Combine(accountsRoot, id));
        if (!directory.StartsWith(accountsRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(Path.Combine(directory, "account.json")))
        {
            SendToPage(new { type = "account-delete-error", id, message = "Аккаунт не найден." });
            return;
        }
        try
        {
            Directory.Delete(directory, true);
            SendToPage(new { type = "account-deleted", id });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SendToPage(new { type = "account-delete-error", id, message = "Не удалось удалить локальные данные: " + ex.Message });
        }
    }

}

internal sealed class LoginWindow : Form
{
    public event Action? PhoneVerificationRequired;
    private bool phonePrompted;
    private readonly string accountDirectory;
    private readonly WebView2 web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.Black };

    private readonly string authUrl;
    private readonly string email;
    private readonly string password;
    private readonly string secret;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 1500 };
    private readonly System.Windows.Forms.Timer revealTimer = new() { Interval = 15000 };
    protected override bool ShowWithoutActivation => true;

    public LoginWindow(string accountDirectory, string email, string password, string secret, string authUrl)
    {
        this.accountDirectory = accountDirectory;
        this.authUrl = authUrl;
        this.email = email;
        this.password = password;
        this.secret = secret;
        FormClosed += (_, _) => { timer.Dispose(); revealTimer.Dispose(); };
        Opacity = 0;
        ShowInTaskbar = false;
        revealTimer.Tick += (_, _) => Reveal();
        Text = "Вход в ChatGPT";
        Size = new Size(480, 780);
        MinimumSize = new Size(400, 600);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.FromArgb(18, 18, 18);
        Controls.Add(web);
        Shown += InitializeAsync;
    }

    private async void InitializeAsync(object? sender, EventArgs e)
    {
        try
        {
            var profile = Path.Combine(accountDirectory, "browser");
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: profile);
            await web.EnsureCoreWebView2Async(environment);
            web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            web.CoreWebView2.NewWindowRequested += (_, args) =>
            {
                args.Handled = true;
                if (Uri.TryCreate(args.Uri, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
                    web.CoreWebView2.Navigate(uri.AbsoluteUri);
            };
            timer.Tick += async (_, _) => await FillLoginAsync();
            timer.Start();
            revealTimer.Start();
            web.Source = new Uri(authUrl);
        }
        catch (Exception ex)
        {
            Reveal();
            MessageBox.Show(this, ex.Message, "Ошибка входа", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
    public void Reveal()
    {
        if (IsDisposed) return;
        revealTimer.Stop();
        Opacity = 1;
        ShowInTaskbar = true;
        Activate();
    }

    private async Task FillLoginAsync()
    {
        if (web.CoreWebView2 == null || !Uri.TryCreate(web.Source?.ToString(), UriKind.Absolute, out var uri) || uri.Scheme != "https" || (uri.Host != "auth.openai.com" && uri.Host != "auth0.openai.com")) return;
        string script = AuthAutomation.CreateScript(email, password, secret);
        try
        {
            string result = await web.CoreWebView2.ExecuteScriptAsync(script);
            bool phoneRequired = result == "\"phone-required\"";
            if (phoneRequired && !phonePrompted) { phonePrompted = true; Reveal(); PhoneVerificationRequired?.Invoke(); }
            else if (!phoneRequired) phonePrompted = false;
        }
        catch (InvalidOperationException) { }
    }
}





