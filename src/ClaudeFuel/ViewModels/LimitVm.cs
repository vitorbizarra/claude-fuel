using ClaudeFuel.Localization;

namespace ClaudeFuel.ViewModels;

/// <summary>Os limites que a API de uso informa. A ordem é a da tela.</summary>
public enum LimitKind { FiveHour, Weekly, WeeklyOpus, WeeklySonnet }

/// <summary>Normal até 75%, alerta até 90%, crítico acima.</summary>
public enum UsageLevel { Normal, Warning, Critical }

/// <summary>Um limite de uso (ex.: a janela de 5 horas), como o widget e o popup mostram.</summary>
public sealed class LimitVm : ObservableObject
{
    double _utilization;
    DateTimeOffset? _resetsAt;
    bool _isAvailable, _showOnTaskbar, _showRemaining, _resetUnknown;

    public LimitVm(LimitKind kind)
    {
        Kind = kind;
        // Textos montados aqui: refaz quando o idioma muda.
        Loc.LanguageChanged += (_, _) => RaiseAll();
    }

    public LimitKind Kind { get; }

    public string Name => Loc.T("Limit" + Kind);
    public string ShortName => Loc.T("Short" + Kind);

    /// <summary>A API informou este limite (alguns só existem em certos planos).</summary>
    public bool IsAvailable { get => _isAvailable; set => Set(ref _isAvailable, value); }

    /// <summary>Disponível e escolhido nas configurações para aparecer na barra.</summary>
    public bool ShowOnTaskbar { get => _showOnTaskbar; set => Set(ref _showOnTaskbar, value); }

    /// <summary>Porcentagem usada (0–100). Depois do horário de reinício, vale 0 até a próxima leitura.</summary>
    public double Utilization => HasReset ? 0 : _utilization;

    public DateTimeOffset? ResetsAt => _resetsAt;

    bool HasReset => _resetsAt is { } r && r <= DateTimeOffset.Now;

    public bool ShowRemaining
    {
        get => _showRemaining;
        set { if (Set(ref _showRemaining, value)) RaiseValues(); }
    }

    /// <summary>O valor exibido: usado ou restante, conforme as configurações.</summary>
    public double DisplayValue => _showRemaining ? 100 - Utilization : Utilization;
    public string DisplayText => $"{Math.Round(DisplayValue):0}%";
    /// <summary>Texto completo do popup: "42% usado" ou "58% restante".</summary>
    public string DisplayLongText => Loc.F(_showRemaining ? "Remaining" : "Used", Math.Round(DisplayValue));

    public UsageLevel Level => Utilization switch
    {
        >= 90 => UsageLevel.Critical,
        >= 75 => UsageLevel.Warning,
        _ => UsageLevel.Normal,
    };

    /// <summary>"Reinicia em 2 h 13 min · hoje às 18:40".</summary>
    public string ResetText
    {
        get
        {
            if (_resetsAt is not { } reset) return Loc.T(_resetUnknown ? "ResetUnknown" : "NotStarted");
            var left = reset - DateTimeOffset.Now;
            if (left <= TimeSpan.Zero) return Loc.T("ResetSoon");
            return $"{Loc.F("ResetsIn", FormatDuration(left))} · {FormatMoment(reset.ToLocalTime())}";
        }
    }

    /// <summary>Contagem curta para o widget: "45m", "2h13", "3d4h".</summary>
    public string CountdownText
    {
        get
        {
            if (_resetsAt is not { } reset) return "";
            var left = reset - DateTimeOffset.Now;
            if (left <= TimeSpan.Zero) return "0m";
            if (left.TotalDays >= 1) return $"{(int)left.TotalDays}d{left.Hours}h";
            if (left.TotalHours >= 1) return $"{(int)left.TotalHours}h{left.Minutes:00}";
            return $"{Math.Max(1, (int)Math.Ceiling(left.TotalMinutes))}m";
        }
    }

    bool _captionLabel = true, _captionCountdown;

    /// <summary>O que entra na segunda linha do widget (vem das configurações).</summary>
    public void SetCaptionOptions(bool showLabel, bool showCountdown)
    {
        if (_captionLabel == showLabel && _captionCountdown == showCountdown) return;
        _captionLabel = showLabel;
        _captionCountdown = showCountdown;
        RaiseCaption();
    }

    /// <summary>Segunda linha do widget: "5h", "2h13" ou "5h · 2h13".</summary>
    public string Caption
    {
        get
        {
            var parts = new List<string>(2);
            if (_captionLabel) parts.Add(ShortName);
            if (_captionCountdown && CountdownText is { Length: > 0 } c) parts.Add(c);
            return string.Join(" · ", parts);
        }
    }
    public bool HasCaption => Caption.Length > 0;

    void RaiseCaption()
    {
        OnPropertyChanged(nameof(Caption));
        OnPropertyChanged(nameof(HasCaption));
    }

    public bool ResetPassed => HasReset;

    public void Apply(LimitData? data)
    {
        IsAvailable = data is not null;
        _utilization = Math.Clamp(data?.Utilization ?? 0, 0, 100);
        _resetsAt = data?.ResetsAt;
        _resetUnknown = data?.ResetUnknown ?? false;
        RaiseAll();
    }

    /// <summary>O relógio andou: refaz a contagem regressiva.</summary>
    public void Tick() => RaiseAll();

    void RaiseValues()
    {
        OnPropertyChanged(nameof(Utilization));
        OnPropertyChanged(nameof(DisplayValue));
        OnPropertyChanged(nameof(DisplayText));
        OnPropertyChanged(nameof(DisplayLongText));
        OnPropertyChanged(nameof(Level));
    }

    void RaiseAll()
    {
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(ShortName));
        OnPropertyChanged(nameof(ResetsAt));
        OnPropertyChanged(nameof(ResetText));
        OnPropertyChanged(nameof(CountdownText));
        RaiseCaption();
        RaiseValues();
    }

    static string FormatDuration(TimeSpan t)
    {
        if (t.TotalDays >= 1) return Loc.F("DurDays", (int)t.TotalDays, t.Hours);
        if (t.TotalHours >= 1) return Loc.F("DurHours", (int)t.TotalHours, t.Minutes);
        return Loc.F("DurMinutes", Math.Max(1, (int)Math.Ceiling(t.TotalMinutes)));
    }

    static string FormatMoment(DateTimeOffset when)
    {
        var culture = Loc.Instance.Culture;
        string time = when.ToString("t", culture);
        var today = DateTime.Today;
        if (when.Date == today) return Loc.F("Today", time);
        if (when.Date == today.AddDays(1)) return Loc.F("Tomorrow", time);
        return Loc.F("OnDay", when.ToString("ddd, d MMM", culture), time);
    }
}

/// <summary>Um limite: porcentagem usada e quando a janela reinicia.</summary>
/// <param name="ResetUnknown">A fonte não informa o horário (diferente de a janela não ter começado).</param>
public sealed record LimitData(double Utilization, DateTimeOffset? ResetsAt, bool ResetUnknown = false);

/// <summary>Uma leitura de uso (da API ou do Claude Desktop), já interpretada.</summary>
public sealed record UsageSnapshot(
    IReadOnlyDictionary<LimitKind, LimitData> Limits,
    double? ExtraUsagePercent);
