using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using MySsh.Services;

namespace MySsh.Controls;

/// <summary>Итог подключения терминальной сессии для вкладки.</summary>
public readonly record struct TerminalConnectResult(bool Success, string? ErrorMessage)
{
    public static TerminalConnectResult Ok() => new(true, null);
    public static TerminalConnectResult Fail(string message) => new(false, message);
}

/// <summary>
/// Общая основа вкладки терминальной сессии: панель статуса + xterm.js в WebView2.
/// Наследники создают конкретную сессию (SSH или COM-порт) и выполняют подключение.
/// </summary>
public abstract class TerminalSessionTabControl : UserControl, IDisposable, IThemeAware
{
    private readonly WebView2 _webView = new();
    private readonly TerminalBridge _bridge;
    private readonly Panel _topBar = new();
    private readonly Label _lblStatus = new();
    private readonly Label _sessionBadge = new();
    private readonly FlatButton _btnReconnect = new()
    {
        Text = "Повторить",
        Glyph = Ui.GlyphRefresh,
        Variant = ButtonVariant.Primary,
        CornerRadius = 8,
        Width = 128,
        Height = 30,
        BoldText = true
    };

    private readonly string _connectingText;
    private readonly string _connectedText;

    private ITerminalSession? _session;
    private CancellationTokenSource? _connectCts;
    private bool _webInitialized;
    private bool _connecting;
    private bool _disposed;
    private StatusTone _statusTone = StatusTone.Muted;

    public event EventHandler<string>? StatusChanged;

    protected TerminalSessionTabControl(string badge, string connectingText, string connectedText)
    {
        _connectingText = connectingText;
        _connectedText = connectedText;

        _bridge = new TerminalBridge(this);
        _bridge.Disconnected += OnSessionDisconnected;

        AutoScaleMode = AutoScaleMode.None;
        Dock = DockStyle.Fill;
        BackColor = Theme.WindowBack;
        ForeColor = Theme.TextPrimary;
        Font = new Font("Segoe UI", 9.5f);
        Padding = new Padding(0);

        ConfigureTopBar(badge);

        _webView.Dock = DockStyle.Fill;
        _webView.DefaultBackgroundColor = Theme.TerminalBack;

        // В WinForms элемент с Dock.Fill добавляется в Controls ПЕРВЫМ,
        // а элементы с Dock.Top/Bottom — ПОСЛЕ него, иначе они перекрываются.
        Controls.Add(_webView);
        Controls.Add(_topBar);

        ApplyDpiLayout();
        Load += async (_, _) => await StartOrReconnectAsync();
    }

    protected abstract ITerminalSession CreateSession();

    protected abstract Task<TerminalConnectResult> ConnectSessionAsync(
        ITerminalSession session,
        CancellationToken token);

    protected virtual void OnSessionDisconnectedCore(string reason)
    {
    }

    private void ApplyDpiLayout()
    {
        _topBar.Height = Ui.Scale(this, 42);
        _topBar.Padding = new Padding(
            Ui.Scale(this, 12),
            Ui.Scale(this, 6),
            Ui.Scale(this, 10),
            Ui.Scale(this, 6));
        _sessionBadge.Width = Ui.Scale(this, 96);
        _btnReconnect.Width = Ui.Scale(this, 128);
        _btnReconnect.Height = Ui.Scale(this, 30);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyDpiLayout();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        ApplyDpiLayout();
        Invalidate(true);
    }

    private void ConfigureTopBar(string badge)
    {
        _topBar.Dock = DockStyle.Top;
        _topBar.Height = Ui.Scale(this, 42);
        _topBar.BackColor = Theme.PanelBack;
        _topBar.Padding = new Padding(
            Ui.Scale(this, 12),
            Ui.Scale(this, 6),
            Ui.Scale(this, 10),
            Ui.Scale(this, 6));

        _lblStatus.Dock = DockStyle.Fill;
        _lblStatus.TextAlign = ContentAlignment.MiddleLeft;
        _lblStatus.ForeColor = Theme.TextMuted;
        _lblStatus.AutoEllipsis = true;
        _lblStatus.Text = _connectingText;

        _btnReconnect.Dock = DockStyle.Right;
        _btnReconnect.Visible = false;
        _btnReconnect.Click += async (_, _) => await StartOrReconnectAsync();

        _sessionBadge.Dock = DockStyle.Right;
        _sessionBadge.Width = Ui.Scale(this, 96);
        _sessionBadge.TextAlign = ContentAlignment.MiddleCenter;
        _sessionBadge.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        _sessionBadge.Text = badge;
        _sessionBadge.ForeColor = Theme.Accent;

        _topBar.Controls.Add(_lblStatus);
        _topBar.Controls.Add(_sessionBadge);
        _topBar.Controls.Add(_btnReconnect);
    }

    public void ApplyTheme()
    {
        if (IsDisposed) return;

        BackColor = Theme.WindowBack;
        ForeColor = Theme.TextPrimary;
        _topBar.BackColor = Theme.PanelBack;
        _sessionBadge.ForeColor = Theme.Accent;
        _lblStatus.ForeColor = Theme.StatusColor(_statusTone);
        _webView.DefaultBackgroundColor = Theme.TerminalBack;
        ApplyTerminalTheme();
    }

    private void ApplyTerminalTheme()
    {
        if (_disposed || _webView.CoreWebView2 is null)
            return;

        string bg = JsonSerializer.Serialize(ColorTranslator.ToHtml(Theme.TerminalBack));
        string fg = JsonSerializer.Serialize(ColorTranslator.ToHtml(Theme.TerminalFore));
        string cursor = JsonSerializer.Serialize(ColorTranslator.ToHtml(Theme.TerminalCursor));
        string selection = JsonSerializer.Serialize(ColorTranslator.ToHtml(Theme.TerminalSelection));
        string js = $"window.__mySshSetTheme && window.__mySshSetTheme(" +
                    $"{bg}, {fg}, {cursor}, {selection}, {(Theme.IsDark ? "true" : "false")});";
        _ = _webView.CoreWebView2.ExecuteScriptAsync(js);
    }

    /// <summary>
    /// Передать фокус ввода в xterm.js. Одного WebView2.Focus() мало:
    /// клавиатуру принимает внутренняя область Chromium, а xterm — свою textarea.
    /// </summary>
    public void FocusTerminal()
    {
        if (_disposed || IsDisposed || !Visible || !_webView.IsHandleCreated || !_webView.Visible)
            return;

        _webView.Focus();
        if (_webView.CoreWebView2 is { } core)
            _ = core.ExecuteScriptAsync("window.__mySshFocus && window.__mySshFocus();");
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible && IsHandleCreated && !IsDisposed && !_disposed)
        {
            try
            {
                BeginInvoke(FocusTerminal);
            }
            catch (InvalidOperationException)
            {
                // Контрол уже скрывается/уничтожается.
            }
        }
    }

    private async Task StartOrReconnectAsync()
    {
        if (_disposed || _connecting) return;
        _connecting = true;

        SetStatus(_connectingText, StatusTone.Muted, showReconnect: false);

        if (!_webInitialized)
        {
            _webInitialized = true;
            if (!await EnsureWebViewReadyAsync())
            {
                _connecting = false;
                return;
            }
        }

        ReplaceSession();
        var session = CreateSession();
        _session = session;
        _bridge.BindSession(session);

        _connectCts?.Cancel();
        _connectCts?.Dispose();
        _connectCts = new CancellationTokenSource();

        _bridge.ShowInfo(_connectingText);

        TerminalConnectResult result;
        try
        {
            result = await ConnectSessionAsync(session, _connectCts.Token);
        }
        catch (Exception ex)
        {
            result = TerminalConnectResult.Fail(ex.Message);
        }

        _connecting = false;

        if (_disposed || _session != session)
            return;

        if (result.Success)
        {
            SetStatus(_connectedText, StatusTone.Normal, showReconnect: false);
            _ = _webView.CoreWebView2?.ExecuteScriptAsync(
                "window.__mySshForceResize && window.__mySshForceResize();");
            BeginInvoke(FocusTerminal);
        }
        else
        {
            string errorText = result.ErrorMessage ?? "Не удалось установить соединение.";
            _bridge.ShowInfo("Ошибка подключения: " + errorText);
            SetStatus("Ошибка: " + errorText, StatusTone.Danger, showReconnect: true);
        }
    }

    private async Task<bool> EnsureWebViewReadyAsync()
    {
        try
        {
            _ = CoreWebView2Environment.GetAvailableBrowserVersionString();
        }
        catch (WebView2RuntimeNotFoundException)
        {
            ShowFatal("Не установлен компонент WebView2 Runtime.\n" +
                      "Установите его: https://developer.microsoft.com/microsoft-edge/webview2/");
            return false;
        }

        try
        {
            var options = new CoreWebView2EnvironmentOptions
            {
                AdditionalBrowserArguments =
                    "--disable-background-networking " +
                    "--disable-component-update " +
                    "--disable-features=msSmartScreenProtection,Translate"
            };

            string userDataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MySsh",
                "WebView2Data");

            var env = await CoreWebView2Environment.CreateAsync(
                browserExecutableFolder: null,
                userDataFolder: userDataDir,
                options: options);

            await _webView.EnsureCoreWebView2Async(env);
        }
        catch (Exception ex)
        {
            ShowFatal("Не удалось запустить WebView2:\n" + ex.Message);
            return false;
        }

        var core = _webView.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.Settings.IsPinchZoomEnabled = false;
        core.Settings.IsSwipeNavigationEnabled = false;
        core.NavigationCompleted += (_, _) => ApplyTerminalTheme();

        _bridge.Attach(core);

        string webDir = Path.Combine(AppContext.BaseDirectory, "Assets", "web");
        string htmlPath = Path.Combine(webDir, "terminal.html");

        if (!File.Exists(htmlPath))
        {
            ShowFatal("Не найдены файлы терминала:\n" + htmlPath);
            return false;
        }

        core.SetVirtualHostNameToFolderMapping(
            "myssh.local", webDir, CoreWebView2HostResourceAccessKind.Allow);

        core.Navigate("https://myssh.local/terminal.html");
        return true;
    }

    private void OnSessionDisconnected(object? sender, string reason)
    {
        if (_disposed) return;
        SetStatus("Отключено: " + reason, StatusTone.Danger, showReconnect: true);
        OnSessionDisconnectedCore(reason);
    }

    protected void SetStatus(string text, StatusTone tone, bool showReconnect)
    {
        if (_disposed || IsDisposed) return;

        if (InvokeRequired)
        {
            BeginInvoke(() => SetStatus(text, tone, showReconnect));
            return;
        }

        _statusTone = tone;
        _lblStatus.Text = text;
        _lblStatus.ForeColor = Theme.StatusColor(tone);
        _btnReconnect.Visible = showReconnect;
        StatusChanged?.Invoke(this, text);
    }

    private void ReplaceSession()
    {
        _bridge.UnbindSession();
        _session?.Dispose();
        _session = null;
    }

    private void ShowFatal(string message)
    {
        _webView.Visible = false;
        SetStatus("Ошибка терминала", StatusTone.Danger, showReconnect: false);

        var label = new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = Theme.Danger,
            BackColor = Theme.WindowBack,
            Padding = new Padding(Ui.Scale(this, 20)),
            Text = message
        };
        Controls.Add(label);
        label.BringToFront();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            try { _connectCts?.Cancel(); } catch { /* ignore */ }
            _connectCts?.Dispose();
            _bridge.Disconnected -= OnSessionDisconnected;
            _bridge.Dispose();
            _session?.Dispose();
            _session = null;
            _webView.Dispose();
        }
        base.Dispose(disposing);
    }
}
