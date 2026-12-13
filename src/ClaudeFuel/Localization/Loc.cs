using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;

namespace ClaudeFuel.Localization;

public enum AppLanguage { System, Portuguese, English }

/// <summary>
/// Textos da interface no idioma escolhido. No XAML: {l:Tr Chave}; no código: Loc.T("Chave").
/// Trocar o idioma atualiza na hora tudo o que está ligado por binding.
/// </summary>
public sealed class Loc : INotifyPropertyChanged
{
    public static Loc Instance { get; } = new();

    /// <summary>Idioma do Windows, lido na abertura (antes de qualquer mudança de cultura).</summary>
    static readonly bool SystemIsPortuguese =
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("pt", StringComparison.OrdinalIgnoreCase);

    bool _portuguese = SystemIsPortuguese;

    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Para textos montados no código, que precisam ser refeitos.</summary>
    public static event EventHandler? LanguageChanged;

    public bool IsPortuguese => _portuguese;

    static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");
    static readonly CultureInfo EnUs = CultureInfo.GetCultureInfo("en-US");
    /// <summary>Cultura para datas e números, no idioma da interface.</summary>
    public CultureInfo Culture => _portuguese ? PtBr : EnUs;

    public string this[string key] =>
        Strings.Table.TryGetValue(key, out var s) ? (_portuguese ? s.Pt : s.En) : key;

    public void Apply(AppLanguage language)
    {
        bool pt = language switch
        {
            AppLanguage.Portuguese => true,
            AppLanguage.English => false,
            _ => SystemIsPortuguese,
        };
        if (pt == _portuguese) return;
        _portuguese = pt;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    public static string T(string key) => Instance[key];

    public static string F(string key, params object?[] args) =>
        string.Format(Instance.Culture, Instance[key], args);

    /// <summary>Binding que acompanha o idioma, para usar no código (ex.: ToolTip).</summary>
    public static Binding Bind(string key) => new($"[{key}]") { Source = Instance, Mode = BindingMode.OneWay };
}

/// <summary>{l:Tr Chave}: texto traduzido que se atualiza quando o idioma muda.</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TrExtension(string key) : MarkupExtension
{
    public string Key { get; set; } = key;

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        Loc.Bind(Key).ProvideValue(serviceProvider);
}
