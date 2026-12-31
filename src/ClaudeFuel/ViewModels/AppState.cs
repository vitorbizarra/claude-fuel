using System.ComponentModel;
using System.Windows.Input;
using ClaudeFuel.Localization;

namespace ClaudeFuel.ViewModels;

/// <summary>Estado compartilhado entre o widget da barra, o popup e as configurações.</summary>
public sealed class AppState : ObservableObject
{
    public AppInfoVm AppInfo { get; } = new();
    public SettingsVm Settings { get; }

    /// <summary>Todos os limites conhecidos, sempre na mesma ordem; cada um diz se está disponível.</summary>
    public IReadOnlyList<LimitVm> Limits { get; } =
        Enum.GetValues<LimitKind>().Select(k => new LimitVm(k)).ToList();

    public AppState(SettingsVm settings)
    {
        Settings = settings;
        Settings.PropertyChanged += OnSettingsChanged;
        Loc.LanguageChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(Status));
            OnPropertyChanged(nameof(UpdatedText));
            OnPropertyChanged(nameof(ExtraUsageText));
        };
        SyncLimitOptions();
    }

    // ----- Dados -----
    bool _hasData;
    /// <summary>Já houve pelo menos uma leitura bem-sucedida.</summary>
    public bool HasData { get => _hasData; private set { if (Set(ref _hasData, value)) RaiseDerived(); } }

    bool _isRefreshing;
    public bool IsRefreshing { get => _isRefreshing; set { if (Set(ref _isRefreshing, value)) RaiseDerived(); } }

    DateTime? _updatedAt;
    bool _fromDesktop;
    /// <summary>Hora da última leitura bem-sucedida.</summary>
    public DateTime? UpdatedAt => _updatedAt;
    public string UpdatedText => _updatedAt is { } t ? Loc.F(_fromDesktop ? "UpdatedAtDesktop" : "UpdatedAt", t.ToString("t", Loc.Instance.Culture)) : "";

    string _plan = "";
    /// <summary>Plano da conta (Pro, Max...), lido das credenciais do Claude Code.</summary>
    public string Plan { get => _plan; set { if (Set(ref _plan, value)) OnPropertyChanged(nameof(HasPlan)); } }
    public bool HasPlan => _plan.Length > 0;

    double? _extraUsage;
    public bool HasExtraUsage => _extraUsage is not null;
    public double ExtraUsageValue => _extraUsage ?? 0;
    public string ExtraUsageText => _extraUsage is { } v ? Loc.F("ExtraUsageValue", Math.Round(v)) : "";

    ICommand? _refreshCommand;
    public ICommand? RefreshCommand { get => _refreshCommand; set => Set(ref _refreshCommand, value); }

    // ----- Estado (erro ou aviso) -----
    string? _statusKey;
    object?[] _statusArgs = [];
    /// <summary>Aviso mostrado no popup (login expirado, sem conexão...). Vazio quando está tudo certo.</summary>
    public string Status => _statusKey is null ? "" : Loc.F(_statusKey, _statusArgs);
    public bool HasStatus => _statusKey is not null;

    /// <summary>Guarda a chave (e não o texto) para traduzir de novo se o idioma mudar.</summary>
    public void SetStatus(string? key, params object?[] args)
    {
        _statusKey = key;
        _statusArgs = args;
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(HasStatus));
        RaiseDerived();
    }

    /// <param name="desktopTime">Quando o Claude Desktop fez a leitura; null se veio da API agora.</param>
    public void ApplyUsage(UsageSnapshot snapshot, DateTime? desktopTime = null)
    {
        foreach (var limit in Limits)
            limit.Apply(snapshot.Limits.TryGetValue(limit.Kind, out var d) ? d : null);

        _extraUsage = snapshot.ExtraUsagePercent;
        OnPropertyChanged(nameof(HasExtraUsage));
        OnPropertyChanged(nameof(ExtraUsageValue));
        OnPropertyChanged(nameof(ExtraUsageText));

        _updatedAt = desktopTime ?? DateTime.Now;
        _fromDesktop = desktopTime is not null;
        OnPropertyChanged(nameof(UpdatedText));
        HasData = true;
        SetStatus(Limits.Any(l => l.IsAvailable) ? null : "StatusNoLimits");
        SyncLimitOptions();
    }

    /// <summary>Chamado a cada meio minuto: atualiza as contagens regressivas.</summary>
    public void Tick()
    {
        foreach (var limit in Limits) limit.Tick();
        OnPropertyChanged(nameof(Limits));
    }

    // ----- O que o widget mostra -----
    public bool WidgetHasLimits => Limits.Any(l => l.ShowOnTaskbar);
    /// <summary>Nada para mostrar: só o ícone, para o widget continuar clicável.</summary>
    public bool WidgetIsIdle => !WidgetHasLimits;
    /// <summary>Problema sem dados para mostrar: o ícone ganha um alerta.</summary>
    public bool WidgetShowsAlert => HasStatus && !HasData;

    public bool PopupShowsLoading => !HasData && !HasStatus;

    void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SettingsVm.ShowFiveHour) or nameof(SettingsVm.ShowWeekly)
            or nameof(SettingsVm.ShowWeeklyOpus) or nameof(SettingsVm.ShowWeeklySonnet)
            or nameof(SettingsVm.ShowRemaining) or nameof(SettingsVm.ShowLabel) or nameof(SettingsVm.ShowCountdown))
            SyncLimitOptions();
    }

    void SyncLimitOptions()
    {
        foreach (var limit in Limits)
        {
            limit.ShowOnTaskbar = limit.IsAvailable && Settings.ShowsOnTaskbar(limit.Kind);
            limit.ShowRemaining = Settings.ShowRemaining;
            limit.SetCaptionOptions(Settings.ShowLabel, Settings.ShowCountdown);
        }
        RaiseDerived();
    }

    void RaiseDerived()
    {
        OnPropertyChanged(nameof(WidgetHasLimits));
        OnPropertyChanged(nameof(WidgetIsIdle));
        OnPropertyChanged(nameof(WidgetShowsAlert));
        OnPropertyChanged(nameof(PopupShowsLoading));
    }
}
