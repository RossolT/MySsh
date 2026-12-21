namespace MySsh.Controls;

/// <summary>Доступные темы оформления приложения.</summary>
public enum AppTheme
{
    Dark,
    Light
}

/// <summary>Тон статусного текста, чтобы цвет обновлялся при смене темы.</summary>
public enum StatusTone
{
    Normal,
    Muted,
    Danger,
    Success,
    Accent
}

/// <summary>Элемент интерфейса, умеющий перекрашиваться при смене темы.</summary>
public interface IThemeAware
{
    void ApplyTheme();
}

/// <summary>
/// Палитра интерфейса MySsh. Тёмная тема вдохновлена макетом NetworkMonitor,
/// светлая — её зеркальная пара. Смена темы сохраняется в %LocalAppData%\MySsh\theme.txt.
/// </summary>
public static class Theme
{
    private sealed record Palette(
        Color WindowBack,
        Color SidebarBack,
        Color PanelBack,
        Color CardBack,
        Color CardBorder,
        Color InputBack,
        Color InputBorder,
        Color Border,
        Color BorderSoft,
        Color TextPrimary,
        Color TextMuted,
        Color TextFaint,
        Color Accent,
        Color AccentHover,
        Color AccentPressed,
        Color AccentText,
        Color AccentSoft,
        Color Success,
        Color SuccessBack,
        Color SuccessBorder,
        Color Danger,
        Color DangerBack,
        Color DangerBorder,
        Color DangerText,
        Color RowHover,
        Color SelectionBack,
        Color InactiveSelectionBack,
        Color FolderText,
        Color TabActive,
        Color TabInactive,
        Color SidebarCard,
        Color ScrollThumb,
        Color TerminalBack,
        Color TerminalFore,
        Color TerminalCursor,
        Color TerminalSelection);

    private static readonly Palette DarkPalette = new(
        WindowBack: Color.FromArgb(11, 21, 36),
        SidebarBack: Color.FromArgb(15, 27, 45),
        PanelBack: Color.FromArgb(20, 35, 56),
        CardBack: Color.FromArgb(20, 36, 58),
        CardBorder: Color.FromArgb(34, 55, 84),
        InputBack: Color.FromArgb(23, 42, 68),
        InputBorder: Color.FromArgb(38, 60, 90),
        Border: Color.FromArgb(38, 60, 90),
        BorderSoft: Color.FromArgb(28, 48, 75),
        TextPrimary: Color.FromArgb(231, 238, 248),
        TextMuted: Color.FromArgb(141, 162, 191),
        TextFaint: Color.FromArgb(100, 122, 152),
        Accent: Color.FromArgb(47, 125, 246),
        AccentHover: Color.FromArgb(74, 145, 255),
        AccentPressed: Color.FromArgb(37, 107, 224),
        AccentText: Color.White,
        AccentSoft: Color.FromArgb(29, 53, 87),
        Success: Color.FromArgb(53, 208, 127),
        SuccessBack: Color.FromArgb(20, 59, 46),
        SuccessBorder: Color.FromArgb(31, 107, 74),
        Danger: Color.FromArgb(242, 109, 109),
        DangerBack: Color.FromArgb(58, 32, 41),
        DangerBorder: Color.FromArgb(122, 59, 69),
        DangerText: Color.FromArgb(255, 142, 142),
        RowHover: Color.FromArgb(25, 44, 71),
        SelectionBack: Color.FromArgb(30, 58, 95),
        InactiveSelectionBack: Color.FromArgb(55, 62, 74),
        FolderText: Color.FromArgb(108, 182, 255),
        TabActive: Color.FromArgb(22, 40, 63),
        TabInactive: Color.FromArgb(15, 27, 45),
        SidebarCard: Color.FromArgb(19, 34, 56),
        ScrollThumb: Color.FromArgb(45, 72, 110),
        TerminalBack: Color.FromArgb(11, 21, 36),
        TerminalFore: Color.FromArgb(231, 238, 248),
        TerminalCursor: Color.FromArgb(231, 238, 248),
        TerminalSelection: Color.FromArgb(38, 79, 120));

    private static readonly Palette LightPalette = new(
        WindowBack: Color.FromArgb(238, 243, 250),
        SidebarBack: Color.White,
        PanelBack: Color.White,
        CardBack: Color.White,
        CardBorder: Color.FromArgb(202, 214, 230),
        InputBack: Color.FromArgb(245, 248, 253),
        InputBorder: Color.FromArgb(198, 211, 228),
        Border: Color.FromArgb(202, 214, 230),
        BorderSoft: Color.FromArgb(228, 235, 245),
        TextPrimary: Color.FromArgb(15, 23, 42),
        TextMuted: Color.FromArgb(71, 85, 105),
        TextFaint: Color.FromArgb(100, 116, 139),
        Accent: Color.FromArgb(47, 125, 246),
        AccentHover: Color.FromArgb(31, 109, 230),
        AccentPressed: Color.FromArgb(24, 91, 199),
        AccentText: Color.White,
        AccentSoft: Color.FromArgb(231, 240, 255),
        Success: Color.FromArgb(21, 128, 61),
        SuccessBack: Color.FromArgb(230, 246, 236),
        SuccessBorder: Color.FromArgb(166, 216, 188),
        Danger: Color.FromArgb(220, 38, 38),
        DangerBack: Color.FromArgb(254, 236, 236),
        DangerBorder: Color.FromArgb(243, 184, 184),
        DangerText: Color.FromArgb(185, 28, 28),
        RowHover: Color.FromArgb(241, 246, 252),
        SelectionBack: Color.FromArgb(219, 234, 255),
        InactiveSelectionBack: Color.FromArgb(226, 232, 240),
        FolderText: Color.FromArgb(37, 99, 235),
        TabActive: Color.White,
        TabInactive: Color.FromArgb(238, 243, 250),
        SidebarCard: Color.FromArgb(247, 250, 254),
        ScrollThumb: Color.FromArgb(184, 200, 222),
        TerminalBack: Color.FromArgb(248, 250, 253),
        TerminalFore: Color.FromArgb(15, 23, 42),
        TerminalCursor: Color.FromArgb(15, 23, 42),
        TerminalSelection: Color.FromArgb(191, 219, 254));

    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MySsh",
        "theme.txt");

    private static AppTheme _current = LoadSavedTheme();

    public static AppTheme Current => _current;
    public static bool IsDark => _current == AppTheme.Dark;

    public static event EventHandler? Changed;

    private static Palette P => _current == AppTheme.Dark ? DarkPalette : LightPalette;

    // Основные поверхности
    public static Color WindowBack => P.WindowBack;
    public static Color SidebarBack => P.SidebarBack;
    public static Color PanelBack => P.PanelBack;
    public static Color CardBack => P.CardBack;
    public static Color CardBorder => P.CardBorder;
    public static Color InputBack => P.InputBack;
    public static Color InputBorder => P.InputBorder;
    public static Color Border => P.Border;
    public static Color BorderSoft => P.BorderSoft;
    public static Color SidebarCard => P.SidebarCard;
    public static Color ScrollThumb => P.ScrollThumb;

    // Текст
    public static Color TextPrimary => P.TextPrimary;
    public static Color TextMuted => P.TextMuted;
    public static Color TextFaint => P.TextFaint;
    public static Color FolderText => P.FolderText;

    // Акценты и статусы
    public static Color Accent => P.Accent;
    public static Color AccentHover => P.AccentHover;
    public static Color AccentPressed => P.AccentPressed;
    public static Color AccentText => P.AccentText;
    public static Color AccentSoft => P.AccentSoft;
    public static Color Success => P.Success;
    public static Color SuccessBack => P.SuccessBack;
    public static Color SuccessBorder => P.SuccessBorder;
    public static Color Danger => P.Danger;
    public static Color DangerBack => P.DangerBack;
    public static Color DangerBorder => P.DangerBorder;
    public static Color DangerText => P.DangerText;

    // Строки и вкладки
    public static Color RowHover => P.RowHover;
    public static Color SelectionBack => P.SelectionBack;
    public static Color InactiveSelectionBack => P.InactiveSelectionBack;
    public static Color TabActive => P.TabActive;
    public static Color TabInactive => P.TabInactive;

    // Терминал
    public static Color TerminalBack => P.TerminalBack;
    public static Color TerminalFore => P.TerminalFore;
    public static Color TerminalCursor => P.TerminalCursor;
    public static Color TerminalSelection => P.TerminalSelection;

    // Редактор кода (тёмная — VS Code Dark+, светлая — VS Code Light+)
    public static Color EditorBack => IsDark ? Color.FromArgb(30, 32, 36) : Color.FromArgb(255, 255, 255);
    public static Color EditorFore => IsDark ? Color.FromArgb(212, 212, 212) : Color.FromArgb(30, 30, 30);
    public static Color EditorCurrentLine => IsDark ? Color.FromArgb(37, 40, 46) : Color.FromArgb(245, 247, 250);
    public static Color EditorSelection => IsDark ? Color.FromArgb(38, 79, 120) : Color.FromArgb(173, 214, 255);
    public static Color EditorLineNumber => IsDark ? Color.FromArgb(133, 133, 133) : Color.FromArgb(128, 138, 150);
    public static Color EditorCaret => IsDark ? Color.FromArgb(174, 175, 173) : Color.FromArgb(30, 30, 30);
    public static Color EditorComment => IsDark ? Color.FromArgb(106, 153, 85) : Color.FromArgb(0, 128, 0);
    public static Color EditorString => IsDark ? Color.FromArgb(206, 145, 120) : Color.FromArgb(163, 21, 21);
    public static Color EditorNumber => IsDark ? Color.FromArgb(181, 206, 168) : Color.FromArgb(9, 134, 88);
    public static Color EditorKeyword => IsDark ? Color.FromArgb(86, 156, 214) : Color.FromArgb(0, 0, 255);
    public static Color EditorKey => IsDark ? Color.FromArgb(156, 220, 254) : Color.FromArgb(0, 16, 128);
    public static Color EditorType => IsDark ? Color.FromArgb(78, 201, 176) : Color.FromArgb(38, 127, 153);
    public static Color EditorFunction => IsDark ? Color.FromArgb(220, 220, 170) : Color.FromArgb(121, 94, 38);
    public static Color EditorVariable => IsDark ? Color.FromArgb(156, 220, 254) : Color.FromArgb(0, 16, 128);
    public static Color EditorBracket => IsDark ? Color.FromArgb(128, 128, 128) : Color.FromArgb(100, 100, 100);
    public static Color EditorMenuBack => IsDark ? Color.FromArgb(37, 40, 48) : Color.FromArgb(255, 255, 255);

    public static Color StatusColor(StatusTone tone) => tone switch
    {
        StatusTone.Danger => Danger,
        StatusTone.Success => Success,
        StatusTone.Accent => Accent,
        StatusTone.Normal => TextPrimary,
        _ => TextMuted
    };

    public static Color WithAlpha(Color color, int alpha) =>
        Color.FromArgb(Math.Clamp(alpha, 0, 255), color.R, color.G, color.B);

    public static Color Blend(Color a, Color b, float amount)
    {
        amount = Math.Clamp(amount, 0f, 1f);
        return Color.FromArgb(
            (int)Math.Round(a.A + (b.A - a.A) * amount),
            (int)Math.Round(a.R + (b.R - a.R) * amount),
            (int)Math.Round(a.G + (b.G - a.G) * amount),
            (int)Math.Round(a.B + (b.B - a.B) * amount));
    }

    public static void SetTheme(AppTheme theme, bool persist = true)
    {
        if (_current == theme)
            return;

        _current = theme;
        if (persist)
            SaveTheme(theme);

        Changed?.Invoke(null, EventArgs.Empty);
    }

    public static void Toggle() =>
        SetTheme(_current == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark);

    /// <summary>Рекурсивно применить тему ко всем элементам управления.</summary>
    public static void ApplyTo(Control root)
    {
        foreach (Control child in root.Controls)
            ApplyTo(child);

        if (root is IThemeAware themed)
            themed.ApplyTheme();
    }

    private static AppTheme LoadSavedTheme()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                string text = File.ReadAllText(SettingsPath).Trim();
                if (Enum.TryParse<AppTheme>(text, ignoreCase: true, out var saved))
                    return saved;
            }
        }
        catch
        {
            // Если настройки недоступны, используем тёмную тему по умолчанию.
        }

        return AppTheme.Dark;
    }

    private static void SaveTheme(AppTheme theme)
    {
        try
        {
            string? dir = Path.GetDirectoryName(SettingsPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(SettingsPath, theme.ToString());
        }
        catch
        {
            // Игнорируем ошибки записи настроек.
        }
    }
}
