using System.ComponentModel;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Windows.Threading;
using ClaudeFuel.ViewModels;

namespace ClaudeFuel.Services;

/// <summary>
/// Consulta os limites de uso da conta do Claude (janela de 5 horas e semanal) com o
/// login do Claude Code. É o mesmo endpoint que o comando /usage do Claude Code usa.
/// Sem login válido, mostra a última leitura gravada pelo Claude Desktop, se for recente.
///
/// Atualiza ao abrir, no intervalo escolhido nas configurações, logo depois de uma
/// janela reiniciar e quando o Claude Code renova o login (o arquivo de credenciais muda).
/// </summary>
public sealed class UsageService : IDisposable
{
    const string UsageUrl = "https://api.anthropic.com/api/oauth/usage";
    const string OAuthBeta = "oauth-2025-04-20";

    static readonly HttpClient Http = CreateClient();

    readonly AppState _state;
    readonly DispatcherTimer _poll;
    readonly DispatcherTimer _clock;
    readonly DispatcherTimer _debounce;
    readonly List<FileSystemWatcher> _watchers = [];
    /// <summary>Horários de reinício da última resposta da API: o Claude Desktop não os informa.</summary>
    readonly Dictionary<LimitKind, DateTimeOffset> _knownResets = [];
    string? _knownResetsOrg;
    /// <summary>A última consulta não tinha login válido do Claude Code.</summary>
    bool _withoutLogin;
    DateTimeOffset _retryAfter = DateTimeOffset.MinValue;
    bool _resetRefreshPending;

    readonly bool _demo;

    /// <param name="demo">--demo: números fictícios, sem rede nem credenciais (para testar a interface).</param>
    public UsageService(AppState state, Dispatcher ui, bool demo = false)
    {
        _state = state;
        _demo = demo;
        _poll = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = Interval };
        _poll.Tick += async (_, _) => await RefreshAsync(manual: false);

        // Contagem regressiva e detecção de janela reiniciada.
        _clock = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromSeconds(30) };
        _clock.Tick += async (_, _) => await OnClockAsync();

        // O Claude Code grava o arquivo em mais de um passo: espera assentar.
        _debounce = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromSeconds(2) };
        _debounce.Tick += async (_, _) =>
        {
            _debounce.Stop();
            await RefreshAsync(manual: false);
        };

        state.RefreshCommand = new AsyncCommand(() => RefreshAsync(manual: true));
        state.Settings.PropertyChanged += OnSettingsChanged;
    }

    TimeSpan Interval => TimeSpan.FromMinutes(_state.Settings.RefreshMinutes);

    public async Task StartAsync()
    {
        Watch(ClaudeCredentials.Directory, ClaudeCredentials.FileName, () => true);
        // Com o login do Claude Code valendo, a API é melhor: não consulta de novo por causa do Desktop.
        foreach (var dir in DesktopUsage.Directories())
            Watch(dir, DesktopUsage.FileName, () => _withoutLogin);
        _poll.Start();
        _clock.Start();
        await RefreshAsync(manual: false);
    }

    void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SettingsVm.RefreshMinutes)) return;
        _poll.Interval = Interval; // reinicia a contagem do timer
    }

    async Task OnClockAsync()
    {
        _state.Tick();
        // Uma janela acabou de reiniciar: busca os números novos (uma vez).
        if (_state.Limits.Any(l => l.ResetPassed))
        {
            if (_resetRefreshPending) return;
            _resetRefreshPending = true;
            await RefreshAsync(manual: false);
        }
    }

    /// <summary>Atualiza quando o arquivo muda, se a condição valer (avaliada na thread da interface).</summary>
    void Watch(string dir, string fileName, Func<bool> when)
    {
        try
        {
            if (!Directory.Exists(dir)) return;
            var watcher = new FileSystemWatcher(dir, fileName)
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.CreationTime,
            };
            FileSystemEventHandler changed = (_, _) => _debounce.Dispatcher.InvokeAsync(() =>
            {
                if (!when()) return;
                _debounce.Stop();
                _debounce.Start();
            });
            _watchers.Add(watcher);
            watcher.Changed += changed;
            watcher.Created += changed;
            watcher.Renamed += (s, e) => changed(s, e);
            watcher.EnableRaisingEvents = true;
        }
        catch (Exception ex)
        {
            Log.Error(ex, $"observar {fileName}");
        }
    }

    public async Task RefreshAsync(bool manual)
    {
        if (_state.IsRefreshing) return;
        if (!manual && DateTimeOffset.Now < _retryAfter) return;

        if (_demo)
        {
            _state.Plan = "Max";
            _state.ApplyUsage(Parse(DemoJson()));
            return;
        }

        var creds = ClaudeCredentials.TryRead();
        if (creds is null)
        {
            _state.Plan = "";
            UseDesktop("StatusNoCredentials");
            return;
        }
        _state.Plan = creds.PlanName;
        if (creds.IsExpired)
        {
            UseDesktop("StatusExpired");
            return;
        }

        _state.IsRefreshing = true;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, UsageUrl);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", creds.AccessToken);
            request.Headers.Add("anthropic-beta", OAuthBeta);

            using var response = await Http.SendAsync(request);
            switch (response.StatusCode)
            {
                case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden:
                    UseDesktop("StatusExpired");
                    return;
                case HttpStatusCode.TooManyRequests:
                    var wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromMinutes(5);
                    _retryAfter = DateTimeOffset.Now + wait;
                    _state.SetStatus("StatusRateLimited");
                    Log.Info($"Limite de consultas atingido; nova tentativa em {wait.TotalSeconds:0} s.");
                    return;
            }
            if (!response.IsSuccessStatusCode)
            {
                _state.SetStatus("StatusFailedUsage", (int)response.StatusCode);
                Log.Info($"Uso: HTTP {(int)response.StatusCode}.");
                return;
            }

            var json = await response.Content.ReadAsStringAsync();
            var snapshot = Parse(json);
            _state.ApplyUsage(snapshot);
            _withoutLogin = false;
            RememberResets(snapshot, creds.OrganizationId);
            // Se a API ainda devolve o horário antigo, não insiste a cada 30 s: o intervalo normal resolve.
            _resetRefreshPending = _state.Limits.Any(l => l.ResetPassed);
            _retryAfter = DateTimeOffset.MinValue;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _state.SetStatus("StatusOffline");
            Log.Info($"Uso: sem conexão ({ex.GetType().Name}).");
        }
        catch (Exception ex)
        {
            _state.SetStatus("StatusFailedUsage", "?");
            Log.Error(ex, "ler uso");
        }
        finally
        {
            _state.IsRefreshing = false;
        }
    }

    void RememberResets(UsageSnapshot snapshot, string? org)
    {
        _knownResets.Clear();
        _knownResetsOrg = org;
        foreach (var (kind, data) in snapshot.Limits)
            if (data.ResetsAt is { } at) _knownResets[kind] = at;
    }

    /// <summary>Sem login válido do Claude Code: usa a leitura do Claude Desktop ou, se não houver uma recente, avisa.</summary>
    void UseDesktop(string statusKey)
    {
        _withoutLogin = true;
        if (DesktopUsage.TryRead() is not { IsRecent: true } usage)
        {
            _state.SetStatus(statusKey);
            return;
        }

        // O que está na tela é mais novo (o login acabou de expirar): mantém até a próxima anotação.
        if (_state.UpdatedAt is { } shown && shown > usage.At.LocalDateTime)
        {
            _state.SetStatus(null);
            return;
        }

        bool sameOrg = _knownResetsOrg is not null && _knownResetsOrg == usage.OrganizationId;
        _state.ApplyUsage(FromDesktop(usage, sameOrg ? _knownResets : null, DateTimeOffset.Now), usage.At.LocalDateTime);
        _resetRefreshPending = false;
    }

    internal static UsageSnapshot FromDesktop(
        DesktopUsage usage, IReadOnlyDictionary<LimitKind, DateTimeOffset>? knownResets, DateTimeOffset now)
    {
        var limits = new Dictionary<LimitKind, LimitData>();

        void Add(LimitKind kind, double? percent)
        {
            if (percent is not { } p) return;
            DateTimeOffset? reset = knownResets is not null && knownResets.TryGetValue(kind, out var at) ? at : null;
            if (reset > now)
                limits[kind] = new LimitData(p, reset);
            else // A janela reiniciou depois da anotação: a porcentagem é da janela anterior.
                limits[kind] = new LimitData(reset > usage.At ? 0 : p, null, ResetUnknown: true);
        }

        Add(LimitKind.FiveHour, usage.FiveHour);
        Add(LimitKind.Weekly, usage.Weekly);
        return new UsageSnapshot(limits, null);
    }

    /// <summary>
    /// Formato esperado (campos ausentes ou nulos = limite que não existe no plano):
    /// { "five_hour": { "utilization": 42.0, "resets_at": "2026-01-01T18:00:00+00:00" },
    ///   "seven_day": {...}, "seven_day_opus": {...}, "seven_day_sonnet": {...},
    ///   "extra_usage": { "is_enabled": true, "utilization": 12.5, ... } }
    /// </summary>
    internal static UsageSnapshot Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var limits = new Dictionary<LimitKind, LimitData>();

        void Read(LimitKind kind, string name)
        {
            if (!root.TryGetProperty(name, out var e) || e.ValueKind != JsonValueKind.Object) return;
            if (Number(e, "utilization") is not { } u) return;
            DateTimeOffset? resets = e.TryGetProperty("resets_at", out var r) && r.ValueKind == JsonValueKind.String
                && DateTimeOffset.TryParse(r.GetString(), out var at) ? at : null;
            limits[kind] = new LimitData(u, resets);
        }

        Read(LimitKind.FiveHour, "five_hour");
        Read(LimitKind.Weekly, "seven_day");
        Read(LimitKind.WeeklyOpus, "seven_day_opus");
        Read(LimitKind.WeeklySonnet, "seven_day_sonnet");

        double? extra = null;
        if (root.TryGetProperty("extra_usage", out var x) && x.ValueKind == JsonValueKind.Object
            && x.TryGetProperty("is_enabled", out var on) && on.ValueKind == JsonValueKind.True)
        {
            extra = Number(x, "utilization");
            if (extra is null && Number(x, "used_credits") is { } used && Number(x, "monthly_limit") is { } max && max > 0)
                extra = used / max * 100;
            if (extra is { } v) extra = Math.Clamp(v, 0, 100);
        }

        return new UsageSnapshot(limits, extra);
    }

    static string DemoJson()
    {
        var now = DateTimeOffset.UtcNow;
        return $$"""
            {
              "five_hour": { "utilization": 42.0, "resets_at": "{{now.AddMinutes(133):O}}" },
              "seven_day": { "utilization": 78.0, "resets_at": "{{now.AddDays(3).AddHours(4):O}}" },
              "seven_day_opus": { "utilization": 93.0, "resets_at": "{{now.AddDays(3).AddHours(4):O}}" },
              "seven_day_sonnet": null,
              "extra_usage": { "is_enabled": true, "utilization": 12.5 }
            }
            """;
    }

    static double? Number(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        var version = typeof(UsageService).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"ClaudeFuel/{version}");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        return http;
    }

    public void Dispose()
    {
        _poll.Stop();
        _clock.Stop();
        _debounce.Stop();
        _state.Settings.PropertyChanged -= OnSettingsChanged;
        foreach (var watcher in _watchers) watcher.Dispose();
    }
}
