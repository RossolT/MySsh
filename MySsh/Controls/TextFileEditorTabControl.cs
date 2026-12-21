using System.Text.RegularExpressions;
using FastColoredTextBoxNS;
using MySsh.Services;

namespace MySsh.Controls;

/// <summary>Вкладка редактирования удалённого текстового файла по SFTP.</summary>
public sealed class TextFileEditorTabControl : UserControl, IDisposable, IThemeAware
{
    private static readonly Regex HashCommentRegex = new(@"#[^\r\n]*", RegexOptions.Compiled);
    private static readonly Regex QuotedStringRegex = new(@"""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*'", RegexOptions.Compiled);
    private static readonly Regex NumberRegex = new(@"\b\d+(?:\.\d+)?\b", RegexOptions.Compiled);
    private static readonly Regex IniKeyRegex = new(@"^[ \t]*[A-Za-z0-9_.-]+(?=[ \t]*=)", RegexOptions.Multiline | RegexOptions.Compiled);
    private static readonly Regex JsonKeyRegex = new(@"""(?:\\.|[^""\\])*""(?=\s*:)", RegexOptions.Compiled);
    private static readonly Regex ShellKeywordRegex = new(
        @"\b(?:if|then|else|elif|fi|for|while|do|done|case|esac|function|in|export|local|return|exit)\b",
        RegexOptions.Compiled);

    // Стили подсветки создаются под текущую тему и перекрашиваются при её смене.
    private readonly TextStyle _commentStyle = MakeStyle(Theme.EditorComment, FontStyle.Italic);
    private readonly TextStyle _stringStyle = MakeStyle(Theme.EditorString);
    private readonly TextStyle _numberStyle = MakeStyle(Theme.EditorNumber);
    private readonly TextStyle _keywordStyle = MakeStyle(Theme.EditorKeyword);
    private readonly TextStyle _keyStyle = MakeStyle(Theme.EditorKey);
    private readonly TextStyle _typeStyle = MakeStyle(Theme.EditorType);
    private readonly TextStyle _functionStyle = MakeStyle(Theme.EditorFunction);
    private readonly TextStyle _variableStyle = MakeStyle(Theme.EditorVariable);
    private readonly TextStyle _bracketStyle = MakeStyle(Theme.EditorBracket);
    private readonly List<Brush> _retiredBrushes = [];

    private readonly string _remotePath;
    private readonly string _extension;
    private readonly Func<string, CancellationToken, Task<SftpOperationResult>> _saveContentAsync;
    private readonly Action<TextFileEditorTabControl>? _closeTabAction;

    private readonly Panel _topBar = new();
    private readonly Label _lblStatus = new();
    private readonly FlowLayoutPanel _actionsPanel = new();
    private readonly FlatButton _btnSave = new() { Text = "Сохранить", Width = 130, Height = 32 };
    private readonly FlatButton _btnWrap = new() { Text = "Перенос: вкл", Width = 152, Height = 32 };
    private readonly FlatButton _btnClose = new() { Text = "Закрыть", Width = 114, Height = 32 };

    private readonly FastColoredTextBox _editor = new();
    private ContextMenuStrip? _editorContextMenu;

    private string _lastSavedText;
    private bool _isSaving;
    private bool _disposed;
    private StatusTone _statusTone = StatusTone.Muted;

    public event EventHandler<string>? StatusChanged;
    public event EventHandler? FileSaved;

    private static TextStyle MakeStyle(Color color, FontStyle style = FontStyle.Regular) =>
        new(new SolidBrush(color), null, style);

    public TextFileEditorTabControl(
        string remotePath,
        string initialContent,
        Func<string, CancellationToken, Task<SftpOperationResult>> saveContentAsync,
        Action<TextFileEditorTabControl>? closeTabAction = null)
    {
        _remotePath = remotePath;
        _extension = Path.GetExtension(remotePath).ToLowerInvariant();
        _lastSavedText = initialContent.Replace("\r\n", "\n");
        _saveContentAsync = saveContentAsync;
        _closeTabAction = closeTabAction;

        AutoScaleMode = AutoScaleMode.None;
        Dock = DockStyle.Fill;
        BackColor = Theme.WindowBack;
        ForeColor = Theme.TextPrimary;
        Font = new Font("Segoe UI", 9.5f);

        BuildLayout();
        ApplyDpiLayout();
        ConfigureEditor(remotePath, _lastSavedText);
        WireEvents();
        ApplyCustomHighlighting();
        UpdateDirtyState();
    }

    private void ApplyDpiLayout()
    {
        _topBar.Height = Ui.Scale(this, 44);
        _topBar.Padding = new Padding(
            Ui.Scale(this, 12),
            Ui.Scale(this, 6),
            Ui.Scale(this, 10),
            Ui.Scale(this, 6));

        _btnSave.Size = new Size(Ui.Scale(this, 130), Ui.Scale(this, 32));
        _btnWrap.Size = new Size(Ui.Scale(this, 152), Ui.Scale(this, 32));
        _btnClose.Size = new Size(Ui.Scale(this, 114), Ui.Scale(this, 32));

        var gap = new Padding(0, 0, Ui.Scale(this, 6), 0);
        _btnSave.Margin = gap;
        _btnWrap.Margin = gap;
        _btnClose.Margin = Padding.Empty;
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
        _editor.Refresh();
        Invalidate(true);
    }

    private void BuildLayout()
    {
        _topBar.Dock = DockStyle.Top;
        _topBar.Height = 44;
        _topBar.BackColor = Theme.PanelBack;
        _topBar.Padding = new Padding(12, 6, 10, 6);

        _actionsPanel.AutoSize = true;
        _actionsPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _actionsPanel.WrapContents = false;
        _actionsPanel.FlowDirection = FlowDirection.LeftToRight;
        _actionsPanel.BackColor = Theme.PanelBack;
        _actionsPanel.Margin = Padding.Empty;
        _actionsPanel.Padding = Padding.Empty;
        _actionsPanel.Dock = DockStyle.Right;

        _btnSave.Variant = ButtonVariant.Primary;
        _btnSave.Glyph = Ui.GlyphSave;
        _btnSave.BoldText = true;
        _btnSave.CornerRadius = 8;
        _btnSave.Margin = new Padding(0, 0, 6, 0);

        _btnWrap.Variant = ButtonVariant.Secondary;
        _btnWrap.Glyph = Ui.GlyphSwitch;
        _btnWrap.CornerRadius = 8;
        _btnWrap.Margin = new Padding(0, 0, 6, 0);

        _btnClose.Variant = ButtonVariant.Secondary;
        _btnClose.Glyph = Ui.GlyphClose;
        _btnClose.CornerRadius = 8;
        _btnClose.Margin = Padding.Empty;

        _actionsPanel.Controls.AddRange([_btnSave, _btnWrap, _btnClose]);

        _lblStatus.Dock = DockStyle.Fill;
        _lblStatus.TextAlign = ContentAlignment.MiddleLeft;
        _lblStatus.ForeColor = Theme.TextMuted;
        _lblStatus.AutoEllipsis = true;
        _lblStatus.Text = $"Файл: {_remotePath}";

        _topBar.Controls.Add(_lblStatus);
        _topBar.Controls.Add(_actionsPanel);

        _editor.Dock = DockStyle.Fill;

        Controls.Add(_editor);
        Controls.Add(_topBar);
    }

    private void ConfigureEditor(string remotePath, string normalizedContent)
    {
        _editor.Font = new Font("Consolas", 10.5f);
        _editor.BackColor = Theme.EditorBack;
        _editor.ForeColor = Theme.EditorFore;
        _editor.CurrentLineColor = Theme.EditorCurrentLine;
        _editor.SelectionColor = Theme.EditorSelection;
        _editor.LineNumberColor = Theme.EditorLineNumber;
        _editor.IndentBackColor = Theme.EditorBack;
        _editor.PaddingBackColor = Theme.EditorBack;
        _editor.CaretColor = Theme.EditorCaret;
        _editor.TextAreaBorderColor = Theme.Border;
        _editor.ShowLineNumbers = true;
        _editor.WordWrap = true;
        _editor.Language = DetectLanguage(_extension);
        ApplySyntaxPalette();
        _editor.Text = normalizedContent.Replace("\r\n", "\n");
        _editor.ClearUndo();

        _editorContextMenu = CreateEditorContextMenu();
        _editor.ContextMenuStrip = _editorContextMenu;
        StyleEditorMenu();
    }

    public void ApplyTheme()
    {
        if (IsDisposed) return;

        BackColor = Theme.WindowBack;
        ForeColor = Theme.TextPrimary;
        _topBar.BackColor = Theme.PanelBack;
        _actionsPanel.BackColor = Theme.PanelBack;
        _lblStatus.ForeColor = Theme.StatusColor(_statusTone);

        _editor.BackColor = Theme.EditorBack;
        _editor.ForeColor = Theme.EditorFore;
        _editor.CurrentLineColor = Theme.EditorCurrentLine;
        _editor.SelectionColor = Theme.EditorSelection;
        _editor.LineNumberColor = Theme.EditorLineNumber;
        _editor.IndentBackColor = Theme.EditorBack;
        _editor.PaddingBackColor = Theme.EditorBack;
        _editor.CaretColor = Theme.EditorCaret;
        _editor.TextAreaBorderColor = Theme.Border;

        RecolorSyntaxStyles();
        ApplySyntaxPalette();
        StyleEditorMenu();
        _editor.Refresh();
        Invalidate(true);
    }

    private void RecolorSyntaxStyles()
    {
        Recolor(_commentStyle, Theme.EditorComment);
        Recolor(_stringStyle, Theme.EditorString);
        Recolor(_numberStyle, Theme.EditorNumber);
        Recolor(_keywordStyle, Theme.EditorKeyword);
        Recolor(_keyStyle, Theme.EditorKey);
        Recolor(_typeStyle, Theme.EditorType);
        Recolor(_functionStyle, Theme.EditorFunction);
        Recolor(_variableStyle, Theme.EditorVariable);
        Recolor(_bracketStyle, Theme.EditorBracket);
    }

    private void Recolor(TextStyle style, Color color)
    {
        if (style.ForeBrush is not null)
            _retiredBrushes.Add(style.ForeBrush);
        style.ForeBrush = new SolidBrush(color);
    }

    private void StyleEditorMenu()
    {
        if (_editorContextMenu is null) return;
        _editorContextMenu.BackColor = Theme.EditorMenuBack;
        _editorContextMenu.ForeColor = Theme.TextPrimary;
    }

    /// <summary>
    /// Привычная тёмная палитра в духе VS Code Dark+ для встроенных
    /// подсветок FastColoredTextBox (C#, JS, HTML, XML, SQL, PHP, Lua).
    /// </summary>
    private void ApplySyntaxPalette()
    {
        var highlighter = _editor.SyntaxHighlighter;
        if (highlighter is null) return;

        highlighter.KeywordStyle = _keywordStyle;
        highlighter.KeywordStyle2 = _keywordStyle;
        highlighter.KeywordStyle3 = _keywordStyle;
        highlighter.StatementsStyle = _keywordStyle;
        highlighter.ClassNameStyle = _typeStyle;
        highlighter.TypesStyle = _typeStyle;
        highlighter.FunctionsStyle = _functionStyle;
        highlighter.VariableStyle = _variableStyle;
        highlighter.StringStyle = _stringStyle;
        highlighter.NumberStyle = _numberStyle;
        highlighter.CommentStyle = _commentStyle;
        highlighter.CommentTagStyle = _commentStyle;

        highlighter.AttributeStyle = _variableStyle;
        highlighter.AttributeValueStyle = _stringStyle;
        highlighter.TagBracketStyle = _bracketStyle;
        highlighter.TagNameStyle = _keywordStyle;
        highlighter.HtmlEntityStyle = _numberStyle;

        highlighter.XmlAttributeStyle = _variableStyle;
        highlighter.XmlAttributeValueStyle = _stringStyle;
        highlighter.XmlTagBracketStyle = _bracketStyle;
        highlighter.XmlTagNameStyle = _keywordStyle;
        highlighter.XmlEntityStyle = _numberStyle;
        highlighter.XmlCDataStyle = _commentStyle;

        highlighter.AssemblyRegisterStyle = _variableStyle;
        highlighter.BatchSymbolStyle1 = _variableStyle;
        highlighter.BatchSymbolStyle2 = _numberStyle;
        highlighter.BatchSymbolStyle3 = _keywordStyle;
    }

    private ContextMenuStrip CreateEditorContextMenu()
    {
        var menu = new ContextMenuStrip
        {
            Font = new Font("Segoe UI", 9.5f)
        };

        var cutItem = new ToolStripMenuItem("Вырезать", null, (_, _) =>
        {
            if (!_editor.ReadOnly && !string.IsNullOrEmpty(_editor.SelectedText))
                _editor.Cut();
        });

        var copyItem = new ToolStripMenuItem("Копировать", null, (_, _) =>
        {
            if (!string.IsNullOrEmpty(_editor.SelectedText))
                _editor.Copy();
        });

        var pasteItem = new ToolStripMenuItem("Вставить", null, (_, _) =>
        {
            if (!_editor.ReadOnly && Clipboard.ContainsText())
                _editor.Paste();
        });

        var separator = new ToolStripSeparator();

        var selectAllItem = new ToolStripMenuItem("Выделить всё", null, (_, _) => _editor.SelectAll());

        menu.Opening += (_, _) =>
        {
            bool hasSelection = !string.IsNullOrEmpty(_editor.SelectedText);
            cutItem.Enabled = hasSelection && !_editor.ReadOnly;
            copyItem.Enabled = hasSelection;
            pasteItem.Enabled = !_editor.ReadOnly && Clipboard.ContainsText();
            selectAllItem.Enabled = _editor.TextLength > 0;
        };

        menu.Items.AddRange([cutItem, copyItem, pasteItem, separator, selectAllItem]);
        return menu;
    }

    private static Language DetectLanguage(string ext)
    {
        return ext switch
        {
            ".cs" => Language.CSharp,
            ".js" or ".mjs" or ".cjs" => Language.JS,
            ".html" or ".htm" => Language.HTML,
            ".xml" or ".config" or ".csproj" or ".props" or ".targets" => Language.XML,
            ".sql" => Language.SQL,
            ".php" => Language.PHP,
            ".lua" => Language.Lua,
            _ => Language.Custom
        };
    }

    private void WireEvents()
    {
        _editor.TextChanged += (_, _) => UpdateDirtyState();
        _editor.TextChangedDelayed += (_, _) => ApplyCustomHighlighting();

        _editor.KeyDown += async (_, e) =>
        {
            if (e.Control && !e.Shift && !e.Alt && e.KeyCode == Keys.S)
            {
                e.SuppressKeyPress = true;
                await SaveChangesAsync();
            }
            else if (e.Control && !e.Shift && !e.Alt && e.KeyCode == Keys.F)
            {
                e.SuppressKeyPress = true;
                _editor.ShowFindDialog();
            }
        };

        _btnSave.Click += async (_, _) => await SaveChangesAsync();

        _btnWrap.Click += (_, _) =>
        {
            _editor.WordWrap = !_editor.WordWrap;
            _btnWrap.Text = _editor.WordWrap ? "Перенос: вкл" : "Перенос: выкл";
        };

        _btnClose.Click += (_, _) => RequestClose();
    }

    private void ApplyCustomHighlighting()
    {
        if (_disposed || _editor.IsDisposed) return;

        bool isJson = _extension == ".json";
        bool isConfig = _extension is ".ini" or ".conf" or ".env" or ".cfg" or ".properties";
        bool isShell = _extension is ".sh" or ".bash" or ".zsh";

        // Если выбран встроенный язык FCTB (C#, JS, HTML, XML, SQL, PHP, Lua), не затираем его стили.
        if (_editor.Language != Language.Custom)
            return;

        var range = _editor.Range;
        range.ClearStyle(_commentStyle, _stringStyle, _numberStyle, _keyStyle, _keywordStyle);

        if (isJson)
        {
            range.SetStyle(_stringStyle, QuotedStringRegex);
            range.SetStyle(_keyStyle, JsonKeyRegex);
            range.SetStyle(_numberStyle, NumberRegex);
            return;
        }

        if (isConfig)
        {
            range.SetStyle(_keyStyle, IniKeyRegex);
            range.SetStyle(_stringStyle, QuotedStringRegex);
            range.SetStyle(_numberStyle, NumberRegex);
            range.SetStyle(_commentStyle, HashCommentRegex);
            return;
        }

        if (isShell)
        {
            range.SetStyle(_keywordStyle, ShellKeywordRegex);
            range.SetStyle(_stringStyle, QuotedStringRegex);
            range.SetStyle(_numberStyle, NumberRegex);
            range.SetStyle(_commentStyle, HashCommentRegex);
            return;
        }

        // Для прочих текстовых файлов и конфигов подсвечиваем строки, числа и комментарии '#'.
        range.SetStyle(_stringStyle, QuotedStringRegex);
        range.SetStyle(_numberStyle, NumberRegex);
        range.SetStyle(_commentStyle, HashCommentRegex);
    }

    private void UpdateDirtyState()
    {
        if (_disposed) return;

        string currentNormalized = _editor.Text.Replace("\r\n", "\n");
        bool dirty = currentNormalized != _lastSavedText;

        _btnSave.Enabled = dirty && !_isSaving;
        string status = dirty
            ? $"Изменён: {_remotePath} (Ctrl+S — сохранить)"
            : $"Файл: {_remotePath} (Ctrl+S — сохранить, Ctrl+F — поиск)";

        _statusTone = dirty ? StatusTone.Accent : StatusTone.Muted;
        _lblStatus.ForeColor = Theme.StatusColor(_statusTone);
        _lblStatus.Text = status;
        StatusChanged?.Invoke(this, status);
    }

    private async Task SaveChangesAsync()
    {
        if (_disposed || _isSaving) return;

        _isSaving = true;
        _btnSave.Enabled = false;
        _btnClose.Enabled = false;
        _statusTone = StatusTone.Muted;
        _lblStatus.ForeColor = Theme.StatusColor(_statusTone);
        _lblStatus.Text = $"Сохранение «{_remotePath}»…";

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            string normalized = _editor.Text.Replace("\r\n", "\n");
            var res = await _saveContentAsync(normalized, cts.Token);

            if (_disposed) return;

            if (!res.Success)
            {
                _statusTone = StatusTone.Danger;
                _lblStatus.ForeColor = Theme.StatusColor(_statusTone);
                _lblStatus.Text = "Ошибка сохранения: " + (res.ErrorMessage ?? "неизвестная ошибка");
                MessageBox.Show(this, "Не удалось сохранить файл:\n" + res.ErrorMessage,
                    "MySsh", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            _lastSavedText = normalized;
            _statusTone = StatusTone.Normal;
            _lblStatus.ForeColor = Theme.StatusColor(_statusTone);
            _lblStatus.Text = $"Сохранено: {_remotePath}";
            FileSaved?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            if (_disposed) return;
            _statusTone = StatusTone.Danger;
            _lblStatus.ForeColor = Theme.StatusColor(_statusTone);
            _lblStatus.Text = "Ошибка сохранения";
            MessageBox.Show(this, "Не удалось сохранить файл:\n" + ex.Message,
                "MySsh", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _isSaving = false;
            if (!_disposed && !IsDisposed)
            {
                _btnClose.Enabled = true;
                UpdateDirtyState();
            }
        }
    }

    public bool RequestClose()
    {
        if (_isSaving)
            return false;

        string currentNormalized = _editor.Text.Replace("\r\n", "\n");
        if (currentNormalized != _lastSavedText)
        {
            var answer = MessageBox.Show(this,
                "Есть несохранённые изменения. Закрыть вкладку без сохранения?",
                "MySsh", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);

            if (answer != DialogResult.Yes)
                return false;
        }

        _closeTabAction?.Invoke(this);
        return true;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _editor.ContextMenuStrip = null;
            _editorContextMenu?.Dispose();
            _editor.Dispose();

            foreach (var brush in _retiredBrushes)
                brush.Dispose();
            _retiredBrushes.Clear();

            _commentStyle.Dispose();
            _stringStyle.Dispose();
            _numberStyle.Dispose();
            _keywordStyle.Dispose();
            _keyStyle.Dispose();
            _typeStyle.Dispose();
            _functionStyle.Dispose();
            _variableStyle.Dispose();
            _bracketStyle.Dispose();
        }
        base.Dispose(disposing);
    }
}
