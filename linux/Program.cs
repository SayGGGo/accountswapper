using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace AccountSwapper;

internal static class Native
{
    private const string Gtk = "libgtk-3.so.0", GObject = "libgobject-2.0.so.0", Glib = "libglib-2.0.so.0", WebKit = "libwebkit2gtk-4.1.so.0", Jsc = "libjavascriptcoregtk-4.1.so.0";
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void Signal(IntPtr sender, IntPtr argument, IntPtr userData);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void SimpleSignal(IntPtr sender, IntPtr userData);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int Source(IntPtr data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int ContextMenuSignal(IntPtr view, IntPtr menu, IntPtr eventPtr, IntPtr hitTestResult, IntPtr userData);
    [DllImport("libc", SetLastError = true)] public static extern int access([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int mode);
    [DllImport(Gtk)] public static extern void gtk_init(IntPtr argc, IntPtr argv);
    [DllImport(Gtk)] public static extern void gtk_main();
    [DllImport(Gtk)] public static extern void gtk_main_quit();
    [DllImport(Gtk)] public static extern IntPtr gtk_window_new(int type);
    [DllImport(Gtk)] public static extern void gtk_window_set_title(IntPtr window, [MarshalAs(UnmanagedType.LPUTF8Str)] string title);
    [DllImport(Gtk)] public static extern void gtk_window_set_default_size(IntPtr window, int width, int height);
    [DllImport(Gtk)] public static extern void gtk_window_set_decorated(IntPtr window, bool setting);
    [DllImport(Gtk)] public static extern void gtk_window_set_position(IntPtr window, int position);
    [DllImport(Gtk)] public static extern void gtk_window_iconify(IntPtr window);
    [DllImport(Gtk)] public static extern void gtk_window_maximize(IntPtr window);
    [DllImport(Gtk)] public static extern void gtk_window_unmaximize(IntPtr window);
    [DllImport(Gtk)] public static extern void gtk_window_close(IntPtr window);
    [DllImport(Gtk)] public static extern void gtk_window_set_transient_for(IntPtr window, IntPtr parent);
    [DllImport(Gtk)] public static extern void gtk_window_present(IntPtr window);
    [DllImport(Gtk)] public static extern void gtk_widget_set_opacity(IntPtr widget, double opacity);
    [DllImport(Gtk)] public static extern void gtk_window_begin_move_drag(IntPtr window, int button, int rootX, int rootY, uint timestamp);
    [DllImport(Gtk)] public static extern void gtk_window_begin_resize_drag(IntPtr window, int edge, int button, int rootX, int rootY, uint timestamp);
    [DllImport(Gtk)] public static extern uint gtk_get_current_event_time();
    [DllImport(Gtk)] public static extern void gtk_container_add(IntPtr container, IntPtr widget);
    [DllImport(Gtk)] public static extern void gtk_widget_show_all(IntPtr widget);
    [DllImport(Gtk)] public static extern void gtk_widget_destroy(IntPtr widget);
    [DllImport(Gtk)] public static extern IntPtr gtk_file_chooser_dialog_new([MarshalAs(UnmanagedType.LPUTF8Str)] string title, IntPtr parent, int action, IntPtr firstButton);
    [DllImport(Gtk)] public static extern void gtk_dialog_add_button(IntPtr dialog, [MarshalAs(UnmanagedType.LPUTF8Str)] string text, int response);
    [DllImport(Gtk)] public static extern int gtk_dialog_run(IntPtr dialog);
    [DllImport(Gtk)] public static extern IntPtr gtk_file_chooser_get_filename(IntPtr chooser);
    [DllImport(Gtk)] public static extern void gtk_file_chooser_set_current_name(IntPtr chooser, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Gtk)] public static extern void gtk_file_chooser_set_do_overwrite_confirmation(IntPtr chooser, bool enabled);
    [DllImport(GObject)] public static extern void g_object_unref(IntPtr obj);
    [DllImport(GObject)] public static extern ulong g_signal_connect_data(IntPtr instance, [MarshalAs(UnmanagedType.LPUTF8Str)] string signal, Delegate callback, IntPtr data, IntPtr destroy, int flags);
    [DllImport(Glib)] public static extern uint g_idle_add(Source callback, IntPtr data);
    [DllImport(Glib)] public static extern uint g_timeout_add_seconds(uint interval, Source callback, IntPtr data);
    [DllImport(Glib)] public static extern void g_free(IntPtr pointer);
    [DllImport(Glib)] public static extern void g_error_free(IntPtr error);
    [DllImport(Glib)] public static extern bool g_source_remove(uint tag);
    [DllImport(WebKit)] public static extern IntPtr webkit_user_content_manager_new();
    [DllImport(WebKit)] public static extern bool webkit_user_content_manager_register_script_message_handler(IntPtr manager, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(WebKit)] public static extern IntPtr webkit_user_script_new([MarshalAs(UnmanagedType.LPUTF8Str)] string source, int frames, int time, IntPtr allowList, IntPtr blockList);
    [DllImport(WebKit)] public static extern void webkit_user_content_manager_add_script(IntPtr manager, IntPtr script);
    [DllImport(WebKit)] public static extern IntPtr webkit_web_view_new_with_user_content_manager(IntPtr manager);
    [DllImport(WebKit)] public static extern IntPtr webkit_web_context_new_ephemeral();
    [DllImport(WebKit)] public static extern IntPtr webkit_web_view_new_with_context(IntPtr context);
    [DllImport(WebKit)] public static extern void webkit_web_view_load_uri(IntPtr webview, [MarshalAs(UnmanagedType.LPUTF8Str)] string uri);
    [DllImport(WebKit)] public static extern IntPtr webkit_web_view_get_uri(IntPtr webview);
    [DllImport(WebKit)] public static extern void webkit_web_view_load_html(IntPtr webview, [MarshalAs(UnmanagedType.LPUTF8Str)] string html, [MarshalAs(UnmanagedType.LPUTF8Str)] string baseUri);
    [DllImport(WebKit)] public static extern void webkit_web_view_evaluate_javascript(IntPtr webview, [MarshalAs(UnmanagedType.LPUTF8Str)] string script, long length, IntPtr world, IntPtr source, IntPtr cancellable, IntPtr callback, IntPtr userData);
    [DllImport(WebKit)] public static extern IntPtr webkit_web_view_evaluate_javascript_finish(IntPtr webview, IntPtr result, out IntPtr error);
    [DllImport(WebKit)] public static extern IntPtr webkit_javascript_result_get_js_value(IntPtr result);
    [DllImport(Jsc)] public static extern IntPtr jsc_value_to_string(IntPtr value);
    [DllImport("libgdk-3.so.0")] public static extern IntPtr gdk_display_get_default();
    [DllImport("libgdk-3.so.0")] public static extern IntPtr gdk_display_get_default_seat(IntPtr display);
    [DllImport("libgdk-3.so.0")] public static extern IntPtr gdk_seat_get_pointer(IntPtr seat);
    [DllImport("libgdk-3.so.0")] public static extern void gdk_device_get_position(IntPtr device, IntPtr screen, out int x, out int y);
}

internal sealed class LinuxApp
{
    private readonly string root = Path.Combine(Environment.GetEnvironmentVariable("XDG_DATA_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share"), "account-swapper");
    private string Accounts => Path.Combine(root, "accounts");
    private readonly ConcurrentDictionary<string, SemaphoreSlim> locks = new();
    private readonly Dictionary<string, string> resetKeys = new();
    private readonly List<Delegate> callbacks = new();
    private readonly Native.ContextMenuSignal suppressContextMenu = (_, _, _, _, _) => 1;
    private IntPtr window, view;
    private bool maximized;
    private IntPtr loginWindow;
    private CancellationTokenSource? loginCancellation;
    private int loginRunning;
    private int refreshAllRunning;
    private (string Directory, JsonElement Snapshot)? pending;

    public void Run()
    {
        Directory.CreateDirectory(Accounts);
        EnsureApplicationEntry();
        ConfigureGraphics();
        Native.gtk_init(IntPtr.Zero, IntPtr.Zero);
        window = Native.gtk_window_new(0);
        Native.gtk_window_set_title(window, "Account Swapper"); Native.gtk_window_set_default_size(window, 1000, 720);
        Native.gtk_window_set_decorated(window, false); Native.gtk_window_set_position(window, 1);
        var manager = Native.webkit_user_content_manager_new();
        Native.webkit_user_content_manager_register_script_message_handler(manager, "native");
        Native.Signal message = OnMessage; callbacks.Add(message);
        Native.g_signal_connect_data(manager, "script-message-received::native", message, IntPtr.Zero, IntPtr.Zero, 0);
        const string bridge = "window.__accountSwapperPlatform='linux';window.chrome=window.chrome||{};(()=>{const listeners=[];window.chrome.webview={postMessage:m=>window.webkit.messageHandlers.native.postMessage(JSON.stringify(m)),addEventListener:(t,f)=>{if(t==='message')listeners.push(f)}};window.__nativeMessage=m=>listeners.forEach(f=>f({data:m}));})();";
        var script = Native.webkit_user_script_new(bridge, 0, 0, IntPtr.Zero, IntPtr.Zero);
        Native.webkit_user_content_manager_add_script(manager, script);
        view = Native.webkit_web_view_new_with_user_content_manager(manager);
        Native.g_signal_connect_data(view, "context-menu", suppressContextMenu, IntPtr.Zero, IntPtr.Zero, 0);
        Native.Signal loaded = OnLoaded; callbacks.Add(loaded);
        Native.g_signal_connect_data(view, "load-changed", loaded, IntPtr.Zero, IntPtr.Zero, 0);
        Native.SimpleSignal closed = (_, _) => Native.gtk_main_quit(); callbacks.Add(closed);
        Native.g_signal_connect_data(window, "destroy", closed, IntPtr.Zero, IntPtr.Zero, 0);
        Native.gtk_container_add(window, view);
        using var stream = typeof(LinuxApp).Assembly.GetManifestResourceStream("AccountSwapper.index.html") ?? throw new InvalidOperationException("Интерфейс не найден.");
        using var reader = new StreamReader(stream);
        Native.webkit_web_view_load_html(view, reader.ReadToEnd(), "file:///");
        Native.gtk_widget_show_all(window);
        Native.Source refresh = data => { _ = RefreshAllAsync(); return 1; };
        callbacks.Add(refresh);
        Native.g_timeout_add_seconds(300, refresh, IntPtr.Zero);
        Native.gtk_main();
    }

    private static void ConfigureGraphics()
    {
        bool wsl = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WSL_INTEROP")) || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WSL_DISTRO_NAME"));
        bool gpuAccessible = false;
        try
        {
            if (Directory.Exists("/dev/dri"))
                gpuAccessible = Directory.EnumerateFiles("/dev/dri", "renderD*").Any(device => Native.access(device, 6) == 0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        if (!wsl && gpuAccessible) return;
        foreach (var (name, value) in new[] { ("LIBGL_ALWAYS_SOFTWARE", "1"), ("WEBKIT_DISABLE_DMABUF_RENDERER", "1"), ("WEBKIT_DISABLE_COMPOSITING_MODE", "1") })
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name))) Environment.SetEnvironmentVariable(name, value);
    }

    private void EnsureApplicationEntry()
    {
        try
        {
            string? executable = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(executable) || Path.GetFileName(executable) == "dotnet") return;
            string appDirectory = Path.Combine(root, "app");
            Directory.CreateDirectory(appDirectory);
            string target = Path.Combine(appDirectory, "AccountSwapper");
            if (!string.Equals(Path.GetFullPath(executable), Path.GetFullPath(target), StringComparison.Ordinal))
            {
                string staging = Path.Combine(appDirectory, ".account-swapper-" + Guid.NewGuid().ToString("N"));
                try
                {
                    File.Copy(executable, staging);
                    if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(staging, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                    File.Move(staging, target, true);
                }
                finally { if (File.Exists(staging)) File.Delete(staging); }
            }
            string dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
            string iconDirectory = Path.Combine(dataHome, "icons", "hicolor", "256x256", "apps");
            string menuDirectory = Path.Combine(dataHome, "applications");
            Directory.CreateDirectory(iconDirectory); Directory.CreateDirectory(menuDirectory);
            using (var source = typeof(LinuxApp).Assembly.GetManifestResourceStream("AccountSwapper.icon.png"))
                if (source != null) using (var destination = File.Create(Path.Combine(iconDirectory, "account-swapper.png"))) source.CopyTo(destination);
            string quotedPath = target.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("%", "%%");
            string content = "[Desktop Entry]\nType=Application\nName=Account Swapper\nComment=Управление аккаунтами Codex\nExec=\"" + quotedPath + "\"\nIcon=account-swapper\nTerminal=false\nCategories=Utility;\nStartupNotify=true\n";
            File.WriteAllText(Path.Combine(menuDirectory, "account-swapper.desktop"), content);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Console.Error.WriteLine("Не удалось добавить ярлык в меню: " + ex.Message); }
    }

    private void Dispatch(Action action)
    {
        Native.Source? callback = null;
        callback = _ => { try { action(); } finally { lock (callbacks) callbacks.Remove(callback!); } return 0; };
        lock (callbacks) callbacks.Add(callback);
        Native.g_idle_add(callback, IntPtr.Zero);
    }

    private void Emit(object message)
    {
        string script = "window.__nativeMessage(" + JsonSerializer.Serialize(message) + ")";
        Dispatch(() => Native.webkit_web_view_evaluate_javascript(view, script, -1, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero));
    }

    private void OnLoaded(IntPtr sender, IntPtr phase, IntPtr unused)
    {
        if (phase.ToInt32() != 3) return;
        var accounts = new List<object>();
        foreach (string directory in Directory.EnumerateDirectories(Accounts))
        {
            string id = Path.GetFileName(directory), file = Path.Combine(directory, "account.json");
            if (!Guid.TryParseExact(id, "N", out _) || !File.Exists(file)) continue;
            try { using var json = JsonDocument.Parse(File.ReadAllBytes(file)); accounts.Add(new { id, snapshot = json.RootElement.Clone() }); }
            catch (Exception ex) when (ex is IOException or JsonException) { }
        }
        Emit(new { type = "account-list", accounts });
        _ = RefreshAllAsync();
    }

    private static string Value(JsonElement element, string name) => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
    private void OnMessage(IntPtr sender, IntPtr result, IntPtr unused)
    {
        IntPtr text = Native.jsc_value_to_string(Native.webkit_javascript_result_get_js_value(result));
        try
        {
            using var json = JsonDocument.Parse(Marshal.PtrToStringUTF8(text) ?? "{}");
            var data = json.RootElement; string type = Value(data, "type"), id = Value(data, "id");
            switch (type)
            {
                case "window-close": Native.gtk_window_close(window); break;
                case "window-minimize": Native.gtk_window_iconify(window); break;
                case "window-maximize": maximized = !maximized; if (maximized) Native.gtk_window_maximize(window); else Native.gtk_window_unmaximize(window); Emit(new { type = "window-state", maximized }); break;
                case "window-drag": case "window-resize":
                    var pointer = Native.gdk_seat_get_pointer(Native.gdk_display_get_default_seat(Native.gdk_display_get_default()));
                    Native.gdk_device_get_position(pointer, IntPtr.Zero, out int x, out int y);
                    if (type == "window-drag") Native.gtk_window_begin_move_drag(window, 1, x, y, Native.gtk_get_current_event_time());
                    else Native.gtk_window_begin_resize_drag(window, 7, 1, x, y, Native.gtk_get_current_event_time());
                    break;
                case "open-login": _ = LoginAsync(Value(data, "email"), Value(data, "password"), Value(data, "secret")); break;
                case "show-login": RevealLogin(); break;
                case "confirm-account": _ = ConfirmAsync(); break;
                case "cancel-account": Cancel(); break;
                case "refresh-account": _ = RefreshAsync(id, false); break;
                case "reset-account-limit": _ = ResetAsync(id, Value(data, "creditId")); break;
                case "delete-account": Delete(id); break;
                case "switch-account": _ = SwitchAsync(id, Value(data, "target")); break;
                case "import-accounts": Transfer(true); break;
                case "export-accounts": Transfer(false); break;
            }
        }
        catch (Exception ex) { Emit(new { type = "login-error", message = ex.Message }); }
        finally { if (text != IntPtr.Zero) Native.g_free(text); }
    }

    private string DirectoryFor(string id)
    {
        if (!Guid.TryParseExact(id, "N", out _)) throw new InvalidOperationException("Некорректный аккаунт.");
        return Path.Combine(Accounts, id);
    }
    private async Task LoginAsync(string email, string password, string secret)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(secret)) { Emit(new { type = "login-error", message = "Заполните email, пароль и ключ 2FA." }); return; }
        if (Interlocked.Exchange(ref loginRunning, 1) != 0) return;
        string directory = Path.Combine(Accounts, Guid.NewGuid().ToString("N"));
        try
        {
            Emit(new { type = "login-starting", message = "Запуск Codex App Server…" });
            using var server = await CodexServer.CreateAsync(directory, message => Emit(new { type = "login-starting", message }));
            var (url, loginId) = await server.StartLoginAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(15));
            loginCancellation = timeout;
            var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Dispatch(() =>
            {
                try { OpenLoginWindow(url, email, password, secret, timeout); opened.SetResult(); }
                catch (Exception ex) { opened.SetException(ex); }
            });
            await opened.Task;
            Emit(new { type = "login-window-available" });
            Emit(new { type = "login-starting", message = "Выполняется вход в аккаунт…" });
            var account = await server.WaitForAccountAsync(loginId, timeout.Token);
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Dispatch(() => { if (loginWindow != IntPtr.Zero) Native.gtk_widget_destroy(loginWindow); closed.SetResult(); });
            await closed.Task;
            var snapshot = await server.ReadSnapshotAsync(account);
            pending = (directory, snapshot);
            Emit(new { type = "account-preview", snapshot });
        }
        catch (Exception ex)
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
            Emit(new { type = "login-error", message = ex is OperationCanceledException ? "Время входа истекло." : ex.Message });
        }
        finally
        {
            loginCancellation = null;
            Dispatch(() => { if (loginWindow != IntPtr.Zero) Native.gtk_widget_destroy(loginWindow); });
            Interlocked.Exchange(ref loginRunning, 0);
        }
    }
    private void RevealLogin()
    {
        if (loginWindow == IntPtr.Zero) return;
        Native.gtk_widget_set_opacity(loginWindow, 1);
        Native.gtk_window_present(loginWindow);
    }
    private void OpenLoginWindow(string url, string email, string password, string secret, CancellationTokenSource cancellation)
    {
        loginWindow = Native.gtk_window_new(0);
        Native.gtk_window_set_title(loginWindow, "Вход в ChatGPT");
        Native.gtk_window_set_default_size(loginWindow, 480, 780);
        Native.gtk_window_set_transient_for(loginWindow, window);
        Native.gtk_window_set_position(loginWindow, 1);
        IntPtr context = Native.webkit_web_context_new_ephemeral();
        IntPtr loginView = Native.webkit_web_view_new_with_context(context);
        Native.g_signal_connect_data(loginView, "context-menu", suppressContextMenu, IntPtr.Zero, IntPtr.Zero, 0);
        Native.gtk_container_add(loginWindow, loginView);
        uint fillTimer = 0, revealTimer = 0;
        Native.SimpleSignal destroyed = (_, _) =>
        {
            loginWindow = IntPtr.Zero;
            if (fillTimer != 0) Native.g_source_remove(fillTimer);
            if (revealTimer != 0) Native.g_source_remove(revealTimer);
            try { cancellation.Cancel(); } catch (ObjectDisposedException) { }
        };
        callbacks.Add(destroyed);
        Native.g_signal_connect_data(loginWindow, "destroy", destroyed, IntPtr.Zero, IntPtr.Zero, 0);
        bool phonePrompted = false;
        Native.Signal evaluated = (sender, result, _) =>
        {
            IntPtr error = IntPtr.Zero, value = IntPtr.Zero, text = IntPtr.Zero;
            try
            {
                value = Native.webkit_web_view_evaluate_javascript_finish(sender, result, out error);
                if (value == IntPtr.Zero) return;
                text = Native.jsc_value_to_string(value);
                bool phoneRequired = Marshal.PtrToStringUTF8(text) == "phone-required";
                if (phoneRequired && !phonePrompted && loginWindow != IntPtr.Zero)
                {
                    phonePrompted = true; RevealLogin();
                    Emit(new { type = "login-starting", message = "Требуется подтверждение телефона. Завершите его в открывшемся окне — затем подключение продолжится автоматически." });
                }
                else if (!phoneRequired) phonePrompted = false;
            }
            finally { if (text != IntPtr.Zero) Native.g_free(text); if (value != IntPtr.Zero) Native.g_object_unref(value); if (error != IntPtr.Zero) Native.g_error_free(error); }
        };
        callbacks.Add(evaluated);
        Native.Source fill = _ =>
        {
            string? current = Marshal.PtrToStringUTF8(Native.webkit_web_view_get_uri(loginView));
            if (Uri.TryCreate(current, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && (uri.Host == "auth.openai.com" || uri.Host == "auth0.openai.com"))
                Native.webkit_web_view_evaluate_javascript(loginView, AuthAutomation.CreateScript(email, password, secret), -1, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, Marshal.GetFunctionPointerForDelegate(evaluated), IntPtr.Zero);
            return 1;
        };
        Native.Source reveal = _ => { revealTimer = 0; RevealLogin(); return 0; };
        callbacks.Add(fill); callbacks.Add(reveal);
        Native.gtk_widget_set_opacity(loginWindow, 0);
        Native.gtk_widget_show_all(loginWindow);
        Native.webkit_web_view_load_uri(loginView, url);
        fillTimer = Native.g_timeout_add_seconds(1, fill, IntPtr.Zero);
        revealTimer = Native.g_timeout_add_seconds(15, reveal, IntPtr.Zero);
    }
    private async Task ConfirmAsync()
    {
        if (pending is not { } item) return;
        try
        {
            await File.WriteAllTextAsync(Path.Combine(item.Directory, "account.json"), item.Snapshot.GetRawText());
            pending = null;
            Emit(new { type = "account-confirmed", id = Path.GetFileName(item.Directory), snapshot = item.Snapshot });
        }
        catch (Exception ex) { Emit(new { type = "login-error", message = ex.Message }); }
    }
    private void Cancel()
    {
        if (pending is { } item && Directory.Exists(item.Directory)) Directory.Delete(item.Directory, true);
        pending = null; Emit(new { type = "account-cancelled" });
    }
    private async Task RefreshAllAsync()
    {
        if (Interlocked.Exchange(ref refreshAllRunning, 1) != 0) return;
        try
        {
            var directories = Directory.EnumerateDirectories(Accounts).Where(directory => Guid.TryParseExact(Path.GetFileName(directory), "N", out _) && File.Exists(Path.Combine(directory, "account.json"))).ToArray();
            foreach (var group in directories.Chunk(3))
                await Task.WhenAll(group.Select(directory => RefreshAsync(Path.GetFileName(directory), true)));
        }
        finally { Volatile.Write(ref refreshAllRunning, 0); }
    }
    private async Task RefreshAsync(string id, bool automatic)
    {
        var gate = locks.GetOrAdd(id, _ => new SemaphoreSlim(1, 1));
        if (!await gate.WaitAsync(0)) return;
        try
        {
            string directory = DirectoryFor(id);
            if (!File.Exists(Path.Combine(directory, "account.json"))) throw new InvalidOperationException("Аккаунт не найден.");
            string? activeAuth = CodexDesktopSwitcher.GetActiveAuthPath(directory);
            if (!automatic) Emit(new { type = "account-refreshing", id });
            string serverDirectory = activeAuth == null ? directory : Path.GetDirectoryName(activeAuth)!;
            using var server = await CodexServer.CreateAsync(serverDirectory, _ => { }, configureAuthStore: activeAuth == null);
            await server.InitializeAsync();
            var account = await server.ReadAccountAsync(); var snapshot = await server.ReadSnapshotAsync(account);
            await File.WriteAllTextAsync(Path.Combine(directory, "account.json"), snapshot.GetRawText());
            Emit(new { type = "account-refreshed", id, snapshot });
        }
        catch (Exception ex) { Emit(new { type = "account-refresh-error", id, automatic, message = ex.Message }); }
        finally { gate.Release(); }
    }
    private async Task ResetAsync(string id, string creditId)
    {
        var gate = locks.GetOrAdd(id, _ => new SemaphoreSlim(1, 1));
        if (!await gate.WaitAsync(0)) { Emit(new { type = "account-reset-error", id, message = "Дождитесь обновления аккаунта." }); return; }
        try
        {
            string directory = DirectoryFor(id);
            if (!File.Exists(Path.Combine(directory, "account.json"))) throw new InvalidOperationException("Аккаунт не найден.");
            if (CodexDesktopSwitcher.IsActiveAccount(directory)) throw new InvalidOperationException("Закройте ChatGPT Desktop перед обновлением лимита.");
            Emit(new { type = "account-resetting", id });
            using var server = await CodexServer.CreateAsync(directory, _ => { }); await server.InitializeAsync();
            var account = await server.ReadAccountAsync();
            string keyId = id + ":" + creditId;
            string key; lock (resetKeys) { if (!resetKeys.TryGetValue(keyId, out key!)) resetKeys[keyId] = key = Guid.NewGuid().ToString(); }
            var outcome = await server.ResetLimitAsync(key, string.IsNullOrWhiteSpace(creditId) ? null : creditId);
            lock (resetKeys) resetKeys.Remove(keyId);
            var snapshot = await server.ReadSnapshotAsync(account);
            await File.WriteAllTextAsync(Path.Combine(directory, "account.json"), snapshot.GetRawText());
            Emit(new { type = "account-reset-completed", id, snapshot, outcome = Value(outcome, "outcome") });
        }
        catch (Exception ex) { Emit(new { type = "account-reset-error", id, message = ex.Message }); }
        finally { gate.Release(); }
    }
    private async Task SwitchAsync(string id, string target)
    {
        var gate = locks.GetOrAdd(id, _ => new SemaphoreSlim(1, 1));
        if (!await gate.WaitAsync(0)) { Emit(new { type = "account-switch-error", id, message = "Дождитесь обновления аккаунта." }); return; }
        try
        {
            string directory = DirectoryFor(id);
            string source = Path.Combine(directory, "auth.json");
            if (!File.Exists(Path.Combine(directory, "account.json")) || !File.Exists(source)) throw new InvalidOperationException("Сохранённая сессия не найдена.");
            Emit(new { type = "account-switching", id });
            Emit(new { type = "account-switch-progress", message = "Проверяем сохранённую сессию…" });
            using (var server = await CodexServer.CreateAsync(directory, _ => { }))
            {
                await server.InitializeAsync();
                await server.ReadAccountAsync();
            }
            if (target == "cli") await CodexCliSwitcher.SwitchAsync(directory, Path.Combine(root, "desktop-backups"), message => Emit(new { type = "account-switch-progress", message }));
            else if (target == "app" || target == "") await CodexDesktopSwitcher.SwitchAsync(directory, Accounts, Path.Combine(root, "desktop-backups"), message => Emit(new { type = "account-switch-progress", message }));
            else throw new InvalidOperationException("Неизвестный вариант входа.");
            Emit(new { type = "account-switched", id, target });
        }
        catch (Exception ex) { Emit(new { type = "account-switch-error", id, message = ex.Message }); }
        finally { gate.Release(); }
    }

    private void Delete(string id)
    {
        var gate = locks.GetOrAdd(id, _ => new SemaphoreSlim(1, 1));
        if (!gate.Wait(0)) { Emit(new { type = "account-delete-error", id, message = "Дождитесь обновления аккаунта." }); return; }
        try
        {
            string directory = DirectoryFor(id);
            if (!File.Exists(Path.Combine(directory, "account.json"))) throw new InvalidOperationException("Аккаунт не найден.");
            Directory.Delete(directory, true); Emit(new { type = "account-deleted", id });
        }
        catch (Exception ex) { Emit(new { type = "account-delete-error", id, message = ex.Message }); }
        finally { gate.Release(); }
    }
    private void Transfer(bool importing)
    {
        IntPtr dialog = Native.gtk_file_chooser_dialog_new(importing ? "Импорт аккаунтов" : "Экспорт аккаунтов", window, importing ? 0 : 1, IntPtr.Zero);
        Native.gtk_dialog_add_button(dialog, "Отмена", -6);
        Native.gtk_dialog_add_button(dialog, importing ? "Открыть" : "Сохранить", -3);
        if (!importing) { Native.gtk_file_chooser_set_current_name(dialog, "account-swapper-backup.zip"); Native.gtk_file_chooser_set_do_overwrite_confirmation(dialog, true); }
        int response = Native.gtk_dialog_run(dialog);
        IntPtr filename = response == -3 ? Native.gtk_file_chooser_get_filename(dialog) : IntPtr.Zero;
        string? path = filename == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(filename);
        if (filename != IntPtr.Zero) Native.g_free(filename);
        Native.gtk_widget_destroy(dialog);
        if (path != null) _ = TransferAsync(importing, path);
    }
    private async Task TransferAsync(bool importing, string path)
    {
        Emit(new { type = "transfer-busy", busy = true });
        try
        {
            if (importing)
            {
                var result = await AccountTransfer.ImportAsync(root, path);
                Emit(new { type = "transfer-complete", message = $"Импортировано: {result.Accounts.Count}, уже существуют: {result.Skipped}", accounts = result.Accounts.Select(item => new { id = item.Id, snapshot = item.Snapshot }) });
                _ = RefreshAllAsync();
            }
            else
            {
                int count = await AccountTransfer.ExportAsync(Accounts, path);
                Emit(new { type = "transfer-complete", message = $"Экспортировано аккаунтов: {count}" });
            }
        }
        catch (Exception ex) { Emit(new { type = "transfer-error", message = ex.Message }); }
        finally { Emit(new { type = "transfer-busy", busy = false }); }
    }
}

internal static class Program
{
    private static void Main() => new LinuxApp().Run();
}

