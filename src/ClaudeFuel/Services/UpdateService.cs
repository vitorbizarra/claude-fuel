using System.ComponentModel;
using System.Windows.Threading;
using ClaudeFuel.ViewModels;
using ClaudeFuel.Localization;
using Velopack;
using Velopack.Sources;

namespace ClaudeFuel.Services;

/// <summary>
/// Procura versões novas nas releases do GitHub e baixa em segundo plano.
/// Automático (ao abrir e a cada 6 h) se a configuração permitir; manual pelo
/// menu do widget ou pelas configurações.
/// A atualização baixada é instalada quando o usuário pede ou, se ele não pedir,
/// na próxima vez que o app abrir.
/// Só funciona no app instalado: rodando do código, não faz nada.
/// </summary>
public sealed class UpdateService : IDisposable
{
    const string RepoUrl = "https://github.com/vitorbizarra/claude-fuel";

    readonly UpdateManager _manager = new(new GithubSource(RepoUrl, null, false));
    readonly AppInfoVm _vm;
    readonly SettingsVm _settings;
    readonly Action _beforeRestart;
    readonly DispatcherTimer _timer;
    UpdateInfo? _ready;

    public UpdateService(AppInfoVm vm, SettingsVm settings, Dispatcher ui, Action beforeRestart)
    {
        _vm = vm;
        _settings = settings;
        _beforeRestart = beforeRestart;
        _timer = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromHours(6) };
        _timer.Tick += async (_, _) => await CheckAsync(manual: false);
        vm.ApplyUpdateCommand = new AsyncCommand(() => { ApplyAndRestart(); return Task.CompletedTask; });
        vm.CheckUpdatesCommand = new AsyncCommand(() => CheckAsync(manual: true));
        vm.IsInstalled = _manager.IsInstalled;
        settings.PropertyChanged += OnSettingsChanged;
    }

    public async Task StartAsync()
    {
        if (!_manager.IsInstalled)
        {
            _vm.SetUpdateStatus("StatusNotInstalled");
            Log.Info("Não instalado pelo Velopack: atualizações desativadas.");
            return;
        }
        if (!_settings.AutoCheckUpdates) return;
        _timer.Start();
        await CheckAsync(manual: false);
    }

    void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SettingsVm.AutoCheckUpdates) || !_manager.IsInstalled) return;
        if (_settings.AutoCheckUpdates) _timer.Start();
        else _timer.Stop();
    }

    async Task CheckAsync(bool manual)
    {
        if (!_manager.IsInstalled)
        {
            _vm.SetUpdateStatus("StatusNotInstalled");
            return;
        }
        if (_ready is not null)
        {
            _vm.SetUpdateStatus("StatusAlreadyReady", _vm.UpdateVersion);
            return;
        }
        if (_vm.IsChecking) return;

        _vm.IsChecking = true;
        if (manual) _vm.SetUpdateStatus("StatusChecking");
        try
        {
            var info = await _manager.CheckForUpdatesAsync();
            if (info is null)
            {
                _vm.SetUpdateStatus("StatusUpToDate", _vm.Version, DateTime.Now.ToString("HH:mm"));
                return;
            }

            var version = info.TargetFullRelease.Version.ToString();
            _vm.SetUpdateStatus("StatusDownloading", version);
            await _manager.DownloadUpdatesAsync(info);
            _ready = info;
            _vm.UpdateVersion = version;
            _vm.SetUpdateStatus("StatusReady", version);
            Log.Info($"Atualização {version} baixada.");
        }
        catch (Exception ex)
        {
            _vm.SetUpdateStatus("StatusFailed");
            Log.Error(ex, "verificar atualização");
        }
        finally
        {
            _vm.IsChecking = false;
        }
    }

    void ApplyAndRestart()
    {
        if (_ready is null) return;
        _beforeRestart(); // devolve o espaço da barra antes do processo sair
        _manager.ApplyUpdatesAndRestart(_ready.TargetFullRelease);
    }

    public void Dispose()
    {
        _timer.Stop();
        _settings.PropertyChanged -= OnSettingsChanged;
    }
}
