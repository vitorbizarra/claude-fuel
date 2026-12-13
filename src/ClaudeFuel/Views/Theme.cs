using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using ClaudeFuel.ViewModels;

namespace ClaudeFuel.Views;

/// <summary>
/// Cores do popup (incluindo as configurações) e dos níveis de uso. As janelas usam {DynamicResource ...}
/// com estas chaves; Apply() troca os pincéis e a interface atualiza na hora.
/// </summary>
public static class Theme
{
    const string PersonalizeKey = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    /// <summary>Tema dos apps no Windows (Configurações → Cores → modo de app).</summary>
    public static bool SystemAppsLight =>
        Registry.GetValue(PersonalizeKey, "AppsUseLightTheme", 0) is int v && v == 1;

    /// <summary>Tema da barra de tarefas (modo do Windows), usado pelo widget.</summary>
    public static bool SystemTaskbarLight =>
        Registry.GetValue(PersonalizeKey, "SystemUsesLightTheme", 0) is int v && v == 1;

    public static bool IsLight(PanelTheme mode) => mode switch
    {
        PanelTheme.Light => true,
        PanelTheme.Dark => false,
        _ => SystemAppsLight,
    };

    /// <summary>Cores de destaque: (versão para fundo escuro, versão para fundo claro).</summary>
    static readonly Dictionary<AccentChoice, (Color Dark, Color Light)> Accents = new()
    {
        [AccentChoice.Claude] = (Rgb(0xE5, 0x8B, 0x6D), Rgb(0xB8, 0x55, 0x33)),
        [AccentChoice.Blue] = (Rgb(0x60, 0xCD, 0xFF), Rgb(0x00, 0x5F, 0xB8)),
        [AccentChoice.Teal] = (Rgb(0x4F, 0xD8, 0xCB), Rgb(0x00, 0x75, 0x72)),
        [AccentChoice.Green] = (Rgb(0x6C, 0xCB, 0x5F), Rgb(0x0F, 0x7B, 0x0F)),
        [AccentChoice.Orange] = (Rgb(0xFF, 0xB3, 0x63), Rgb(0xB5, 0x4A, 0x00)),
        [AccentChoice.Red] = (Rgb(0xFF, 0x99, 0xA4), Rgb(0xC4, 0x2B, 0x1C)),
        [AccentChoice.Pink] = (Rgb(0xFF, 0x8F, 0xD6), Rgb(0xB0, 0x0D, 0x78)),
        [AccentChoice.Purple] = (Rgb(0xC8, 0xB0, 0xFF), Rgb(0x6E, 0x4C, 0xC7)),
    };

    /// <summary>Opções na ordem em que aparecem nas configurações, com a chave do nome (Loc).</summary>
    public static readonly (AccentChoice Choice, string NameKey)[] AccentOptions =
    [
        (AccentChoice.Claude, "AccentClaude"),
        (AccentChoice.Blue, "AccentBlue"),
        (AccentChoice.Teal, "AccentTeal"),
        (AccentChoice.Green, "AccentGreen"),
        (AccentChoice.Orange, "AccentOrange"),
        (AccentChoice.Red, "AccentRed"),
        (AccentChoice.Pink, "AccentPink"),
        (AccentChoice.Purple, "AccentPurple"),
        (AccentChoice.System, "AccentSystem"),
    ];

    public static string SwatchKey(AccentChoice c) => "Swatch." + c;

    /// <summary>A cor de destaque escolhida, ajustada para fundo claro ou escuro.</summary>
    public static Color AccentColor(AccentChoice choice, bool light)
    {
        if (choice == AccentChoice.System && SystemAccent(light) is { } sys) return sys;
        var pair = Accents.TryGetValue(choice, out var p) ? p : Accents[AccentChoice.Claude];
        return light ? pair.Light : pair.Dark;
    }

    /// <summary>
    /// Lê a paleta de destaque do Windows (8 cores RGBA: Light3, Light2, Light1, Accent, Dark1...).
    /// Como o próprio Windows faz: Light2 sobre fundo escuro, Dark1 sobre fundo claro.
    /// </summary>
    static Color? SystemAccent(bool light)
    {
        try
        {
            if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Accent",
                    "AccentPalette", null) is byte[] { Length: >= 32 } p)
            {
                int i = (light ? 4 : 1) * 4;
                return Rgb(p[i], p[i + 1], p[i + 2]);
            }
        }
        catch { /* sem paleta: usa a cor do Claude */ }
        return null;
    }

    /// <summary>Texto legível sobre a cor de destaque.</summary>
    static Color OnAccentColor(Color c) =>
        0.299 * c.R + 0.587 * c.G + 0.114 * c.B > 150 ? Colors.Black : Colors.White;

    public static void Apply(FrameworkElement root, bool light, AccentChoice accent)
    {
        var r = root.Resources;
        var accentColor = AccentColor(accent, light);
        r["Accent"] = Brush(accentColor);
        r["OnAccent"] = Brush(OnAccentColor(accentColor));
        foreach (var (choice, _) in AccentOptions)
            r[SwatchKey(choice)] = Brush(AccentColor(choice, light));

        r["Warning"] = Brush(light ? Rgb(0xB5, 0x5A, 0x00) : Rgb(0xF7, 0xA1, 0x3B));
        r["Critical"] = Brush(light ? Rgb(0xC4, 0x2B, 0x1C) : Rgb(0xFF, 0x6B, 0x6B));

        if (light)
        {
            r["Surface"] = Brush(0xF5, 0xF9, 0xF9, 0xF9);
            r["SurfaceSolid"] = Brush(0xFF, 0xF9, 0xF9, 0xF9);
            r["SurfaceBorder"] = Brush(0x1F, 0x00, 0x00, 0x00);
            r["TextPrimary"] = Brush(0xE6, 0x00, 0x00, 0x00);
            r["Divider"] = Brush(0x1A, 0x00, 0x00, 0x00);
            r["Placeholder"] = Brush(0x14, 0x00, 0x00, 0x00);
            r["Track"] = Brush(0x26, 0x00, 0x00, 0x00);
            r["HoverBrush"] = Brush(0x14, 0x00, 0x00, 0x00);
            r["PressedBrush"] = Brush(0x26, 0x00, 0x00, 0x00);
        }
        else
        {
            r["Surface"] = Brush(0xF2, 0x20, 0x20, 0x20);
            r["SurfaceSolid"] = Brush(0xFF, 0x20, 0x20, 0x20);
            r["SurfaceBorder"] = Brush(0x33, 0xFF, 0xFF, 0xFF);
            r["TextPrimary"] = Brush(0xF2, 0xFF, 0xFF, 0xFF);
            r["Divider"] = Brush(0x22, 0xFF, 0xFF, 0xFF);
            r["Placeholder"] = Brush(0x22, 0xFF, 0xFF, 0xFF);
            r["Track"] = Brush(0x33, 0xFF, 0xFF, 0xFF);
            r["HoverBrush"] = Brush(0x26, 0xFF, 0xFF, 0xFF);
            r["PressedBrush"] = Brush(0x40, 0xFF, 0xFF, 0xFF);
        }
    }

    static SolidColorBrush Brush(byte a, byte r, byte g, byte b) => Brush(Color.FromArgb(a, r, g, b));

    public static SolidColorBrush Brush(Color c)
    {
        var brush = new SolidColorBrush(c);
        brush.Freeze();
        return brush;
    }

    public static Color Rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);
}
