using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClaudeFuel.Localization;

namespace ClaudeFuel.ViewModels;

public enum WidgetPlacement { NextToTray, Left }
public enum PanelTheme { System, Dark, Light }
/// <summary>Cor de destaque do painel e do widget. System = a cor de destaque do Windows.</summary>
public enum AccentChoice { Claude, Blue, Teal, Green, Orange, Red, Pink, Purple, System }

/// <summary>
/// Preferências do usuário, salvas em %AppData%\ClaudeFuel\settings.json a cada mudança.
/// Fica fora de %LocalAppData%\ClaudeFuel, que é a pasta de instalação do Velopack.
/// "Iniciar com o Windows" não fica aqui: vive no registro (ver AppInfoVm).
/// </summary>
public sealed class SettingsVm : ObservableObject
{
    static readonly string DefaultPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClaudeFuel", "settings.json");

    /// <summary>No --demo, um arquivo à parte (ver App), para não mexer nas configurações reais.</summary>
    public static readonly string DemoPath = Path.Combine(Path.GetTempPath(), "ClaudeFuel-demo", "settings.json");

    string _filePath = DefaultPath;

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Opções do intervalo de atualização, em minutos.</summary>
    public static readonly int[] RefreshOptions = [1, 2, 5, 10];

    bool _loading;
    bool _showFiveHour = true, _showWeekly = true, _showWeeklyOpus, _showWeeklySonnet;
    bool _showGauge = true, _showLabel = true, _showCountdown;
    bool _showRemaining;
    int _refreshMinutes = 2;
    bool _overlay, _autoCheckUpdates = true;
    WidgetPlacement _placement = WidgetPlacement.NextToTray;
    PanelTheme _theme = PanelTheme.System;
    AccentChoice _accent = AccentChoice.Claude;
    AppLanguage _language = AppLanguage.System;

    // ----- Idioma -----
    public AppLanguage Language
    {
        get => _language;
        set
        {
            if (!Change(ref _language, value)) return;
            OnPropertyChanged(nameof(LanguageSystem));
            OnPropertyChanged(nameof(LanguagePortuguese));
            OnPropertyChanged(nameof(LanguageEnglish));
        }
    }
    // Para RadioButtons no XAML.
    public bool LanguageSystem { get => _language == AppLanguage.System; set { if (value) Language = AppLanguage.System; } }
    public bool LanguagePortuguese { get => _language == AppLanguage.Portuguese; set { if (value) Language = AppLanguage.Portuguese; } }
    public bool LanguageEnglish { get => _language == AppLanguage.English; set { if (value) Language = AppLanguage.English; } }

    // ----- Limites mostrados na barra -----
    public bool ShowFiveHour { get => _showFiveHour; set => Change(ref _showFiveHour, value); }
    public bool ShowWeekly { get => _showWeekly; set => Change(ref _showWeekly, value); }
    public bool ShowWeeklyOpus { get => _showWeeklyOpus; set => Change(ref _showWeeklyOpus, value); }
    public bool ShowWeeklySonnet { get => _showWeeklySonnet; set => Change(ref _showWeeklySonnet, value); }

    public bool ShowsOnTaskbar(LimitKind kind) => kind switch
    {
        LimitKind.FiveHour => _showFiveHour,
        LimitKind.Weekly => _showWeekly,
        LimitKind.WeeklyOpus => _showWeeklyOpus,
        LimitKind.WeeklySonnet => _showWeeklySonnet,
        _ => false,
    };

    // ----- Detalhes do widget -----
    public bool ShowGauge { get => _showGauge; set => Change(ref _showGauge, value); }
    public bool ShowLabel { get => _showLabel; set => Change(ref _showLabel, value); }
    public bool ShowCountdown { get => _showCountdown; set => Change(ref _showCountdown, value); }

    /// <summary>Mostrar quanto resta (o "combustível") em vez de quanto já foi usado.</summary>
    public bool ShowRemaining
    {
        get => _showRemaining;
        set { if (Change(ref _showRemaining, value)) OnPropertyChanged(nameof(ShowUsed)); }
    }
    public bool ShowUsed { get => !_showRemaining; set => ShowRemaining = !value; }

    // ----- Intervalo de atualização -----
    public int RefreshMinutes
    {
        get => _refreshMinutes;
        set
        {
            if (!RefreshOptions.Contains(value)) value = 2;
            if (!Change(ref _refreshMinutes, value)) return;
            OnPropertyChanged(nameof(Refresh1));
            OnPropertyChanged(nameof(Refresh2));
            OnPropertyChanged(nameof(Refresh5));
            OnPropertyChanged(nameof(Refresh10));
        }
    }
    // Para RadioButtons no XAML.
    public bool Refresh1 { get => _refreshMinutes == 1; set { if (value) RefreshMinutes = 1; } }
    public bool Refresh2 { get => _refreshMinutes == 2; set { if (value) RefreshMinutes = 2; } }
    public bool Refresh5 { get => _refreshMinutes == 5; set { if (value) RefreshMinutes = 5; } }
    public bool Refresh10 { get => _refreshMinutes == 10; set { if (value) RefreshMinutes = 10; } }

    // ----- Posição -----
    public WidgetPlacement Placement
    {
        get => _placement;
        set
        {
            if (!Change(ref _placement, value)) return;
            OnPropertyChanged(nameof(PlaceNextToTray));
            OnPropertyChanged(nameof(PlaceLeft));
        }
    }
    // Para RadioButtons no XAML.
    public bool PlaceNextToTray { get => _placement == WidgetPlacement.NextToTray; set { if (value) Placement = WidgetPlacement.NextToTray; } }
    public bool PlaceLeft { get => _placement == WidgetPlacement.Left; set { if (value) Placement = WidgetPlacement.Left; } }

    /// <summary>Desenha o widget por cima da barra em vez de dentro dela.</summary>
    public bool Overlay { get => _overlay; set => Change(ref _overlay, value); }

    // ----- Tema -----
    public PanelTheme Theme
    {
        get => _theme;
        set
        {
            if (!Change(ref _theme, value)) return;
            OnPropertyChanged(nameof(ThemeSystem));
            OnPropertyChanged(nameof(ThemeDark));
            OnPropertyChanged(nameof(ThemeLight));
        }
    }
    public bool ThemeSystem { get => _theme == PanelTheme.System; set { if (value) Theme = PanelTheme.System; } }
    public bool ThemeDark { get => _theme == PanelTheme.Dark; set { if (value) Theme = PanelTheme.Dark; } }
    public bool ThemeLight { get => _theme == PanelTheme.Light; set { if (value) Theme = PanelTheme.Light; } }

    public AccentChoice Accent { get => _accent; set => Change(ref _accent, value); }

    // ----- Atualizações -----
    public bool AutoCheckUpdates { get => _autoCheckUpdates; set => Change(ref _autoCheckUpdates, value); }

    bool Change<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (!Set(ref field, value, name)) return false;
        if (!_loading) Save();
        return true;
    }

    sealed class Dto
    {
        public bool ShowFiveHour { get; set; } = true;
        public bool ShowWeekly { get; set; } = true;
        public bool ShowWeeklyOpus { get; set; }
        public bool ShowWeeklySonnet { get; set; }
        public bool ShowGauge { get; set; } = true;
        public bool ShowLabel { get; set; } = true;
        public bool ShowCountdown { get; set; }
        public bool ShowRemaining { get; set; }
        public int RefreshMinutes { get; set; } = 2;
        public WidgetPlacement Placement { get; set; }
        public bool Overlay { get; set; }
        public PanelTheme Theme { get; set; }
        public AccentChoice Accent { get; set; }
        public AppLanguage Language { get; set; }
        public bool AutoCheckUpdates { get; set; } = true;
    }

    public static SettingsVm Load(string? path = null)
    {
        var vm = new SettingsVm { _loading = true, _filePath = path ?? DefaultPath };
        string FilePath = vm._filePath;
        try
        {
            if (File.Exists(FilePath) && JsonSerializer.Deserialize<Dto>(File.ReadAllText(FilePath), Json) is { } d)
            {
                vm.ShowFiveHour = d.ShowFiveHour;
                vm.ShowWeekly = d.ShowWeekly;
                vm.ShowWeeklyOpus = d.ShowWeeklyOpus;
                vm.ShowWeeklySonnet = d.ShowWeeklySonnet;
                vm.ShowGauge = d.ShowGauge;
                vm.ShowLabel = d.ShowLabel;
                vm.ShowCountdown = d.ShowCountdown;
                vm.ShowRemaining = d.ShowRemaining;
                vm.RefreshMinutes = d.RefreshMinutes;
                vm.Placement = Enum.IsDefined(d.Placement) ? d.Placement : WidgetPlacement.NextToTray;
                vm.Overlay = d.Overlay;
                vm.Theme = Enum.IsDefined(d.Theme) ? d.Theme : PanelTheme.System;
                vm.Accent = Enum.IsDefined(d.Accent) ? d.Accent : AccentChoice.Claude;
                vm.Language = Enum.IsDefined(d.Language) ? d.Language : AppLanguage.System;
                vm.AutoCheckUpdates = d.AutoCheckUpdates;
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "ler configurações");
        }
        vm._loading = false;
        return vm;
    }

    void Save()
    {
        try
        {
            var dto = new Dto
            {
                ShowFiveHour = _showFiveHour,
                ShowWeekly = _showWeekly,
                ShowWeeklyOpus = _showWeeklyOpus,
                ShowWeeklySonnet = _showWeeklySonnet,
                ShowGauge = _showGauge,
                ShowLabel = _showLabel,
                ShowCountdown = _showCountdown,
                ShowRemaining = _showRemaining,
                RefreshMinutes = _refreshMinutes,
                Placement = _placement,
                Overlay = _overlay,
                Theme = _theme,
                Accent = _accent,
                Language = _language,
                AutoCheckUpdates = _autoCheckUpdates,
            };
            Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
            File.WriteAllText(_filePath, JsonSerializer.Serialize(dto, Json));
        }
        catch (Exception ex)
        {
            Log.Error(ex, "salvar configurações");
        }
    }
}
