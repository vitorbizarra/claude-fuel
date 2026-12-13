using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using ClaudeFuel.Native;
using ClaudeFuel.ViewModels;
using ClaudeFuel.Views;
using static ClaudeFuel.Native.Win32;

namespace ClaudeFuel.Taskbar;

/// <summary>
/// Coloca o widget dentro da barra de tarefas e o mantém lá.
///
/// Modo "child" (padrão): a janela WPF vira filha de Shell_TrayWnd via SetParent,
/// então se move, some em tela cheia e se esconde junto com a barra.
/// Modo "overlay" (configuração, --overlay, ou se o SetParent falhar): janela de
/// nível superior cujo "dono" é a barra, então fica sempre por cima dela.
///
/// Windows 10: encolhe a lista de apps (MSTaskSwWClass) para abrir espaço, à direita
/// (ao lado da bandeja) ou à esquerda dela.
/// Windows 11: a barra é XAML e não dá para empurrar os ícones; o widget fica no
/// espaço livre ao lado da bandeja ou na ponta esquerda da barra.
///
/// Convive com outros widgets na barra (ex.: o TinyDeck): janelas WPF filhas da barra
/// são tratadas como vizinhas. Quem marca a janela com a propriedade "TaskbarWidget.Coop"
/// segue a mesma regra: o widget que abriu primeiro fica mais perto da bandeja, e os
/// seguintes se colocam à esquerda dele; a lista de apps encolhe pela soma de todos.
/// Vizinhos sem a marca não saem do lugar, então ficam sempre à direita.
///
/// Mudanças de largura são animadas (ease-out) para o widget não "pular".
///
/// Nada disso é API oficial: um timer reaplica o layout porque o Explorer
/// recalcula a barra quando janelas abrem/fecham, e o widget é recriado se o
/// Explorer reiniciar.
/// </summary>
internal sealed class TaskbarHost : IDisposable
{
    readonly Func<TaskbarWidgetWindow> _createWidget;
    readonly SettingsVm _settings;
    readonly bool _forceOverlay;
    readonly DispatcherTimer _timer;
    readonly DispatcherTimer _animation;

    TaskbarWidgetWindow? _widget;
    IntPtr _widgetHwnd;
    IntPtr _tray;
    bool _overlay;
    RECT _lastPlacement;
    int _tick;
    bool? _lightTheme;
    bool _layoutQueued;

    // Animação da largura, em pixels físicos.
    double _shownWidth;
    int _targetWidth;

    // Win10: posição "natural" da lista de apps (antes de mexermos), relativa ao ReBar.
    IntPtr _rebar, _tasks;
    int _naturalTasksLeft = -1, _appliedTasksLeft = int.MinValue;

    /// <summary>Marca dos widgets que seguem a regra de convivência (ver resumo da classe).</summary>
    public const string CoopProp = "TaskbarWidget.Coop";

    static readonly DateTime MyStart = Process.GetCurrentProcess().StartTime;
    static readonly uint MyPid = (uint)Environment.ProcessId;
    readonly Dictionary<uint, DateTime> _startTimes = new();

    public static bool IsWindows11 => Environment.OSVersion.Version.Build >= 22000;

    public TaskbarHost(Func<TaskbarWidgetWindow> createWidget, SettingsVm settings, bool forceOverlay)
    {
        _createWidget = createWidget;
        _settings = settings;
        _forceOverlay = forceOverlay;
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };
        _timer.Tick += (_, _) => Update();
        _animation = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
        _animation.Tick += (_, _) => AnimationStep();
        settings.PropertyChanged += OnSettingsChanged;
    }

    bool WantOverlay => _forceOverlay || _settings.Overlay;

    public RECT WidgetScreenRect => GetWindowRect(_widgetHwnd, out var r) ? r : default;
    public RECT TaskbarScreenRect => GetWindowRect(_tray, out var r) ? r : default;

    public void Start()
    {
        Log.Info($"Iniciando. Windows build {Environment.OSVersion.Version.Build}, modo {(WantOverlay ? "overlay" : "child")}.");
        Update();
        _timer.Start();
    }

    /// <summary>O conteúdo do widget mudou: recalcula a largura já, sem esperar o timer.</summary>
    public void RequestLayout()
    {
        if (_layoutQueued) return;
        _layoutQueued = true;
        // Prioridade Loaded: roda depois que os bindings e o layout do WPF se atualizaram.
        Dispatcher.CurrentDispatcher.InvokeAsync(() =>
        {
            _layoutQueued = false;
            Update();
        }, DispatcherPriority.Loaded);
    }

    void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(SettingsVm.Overlay):
                // Trocar entre "dentro" e "por cima" exige recriar a janela.
                RestoreTaskList();
                CloseWidget();
                Update();
                break;
            case nameof(SettingsVm.Placement):
                RestoreTaskList();
                _lastPlacement = default;
                Update();
                break;
        }
    }

    void Update()
    {
        try
        {
            var tray = FindWindow("Shell_TrayWnd", null);
            if (tray == IntPtr.Zero) return; // Explorer fora do ar: tenta de novo no próximo tick.

            if (_widget is null || !IsWindow(_widgetHwnd)) CreateWidget();
            if (tray != _tray) Attach(tray);

            UpdateTheme();
            Layout();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "taskbar");
        }
    }

    void CreateWidget()
    {
        var w = _createWidget();
        w.Closed += (_, _) =>
        {
            // Fechado por fora (ex.: Explorer reiniciou e destruiu a janela pai).
            if (!ReferenceEquals(w, _widget)) return;
            _widget = null;
            _widgetHwnd = IntPtr.Zero;
            _tray = IntPtr.Zero;
        };
        w.Show();
        _widget = w;
        _widgetHwnd = new WindowInteropHelper(w).Handle;
        SetProp(_widgetHwnd, CoopProp, new IntPtr(1));
        _tray = IntPtr.Zero;
        _lightTheme = null;
        _shownWidth = 0; // primeira exibição sem animação
    }

    void CloseWidget()
    {
        var w = _widget;
        _widget = null;
        _widgetHwnd = IntPtr.Zero;
        _tray = IntPtr.Zero;
        _animation.Stop();
        try { w?.Close(); } catch (Exception ex) { Log.Error(ex, "fechar widget"); }
    }

    void Attach(IntPtr tray)
    {
        _tray = tray;
        _lastPlacement = default;
        _rebar = _tasks = IntPtr.Zero;
        _naturalTasksLeft = -1;
        _appliedTasksLeft = int.MinValue;
        _overlay = WantOverlay;

        if (!_overlay)
        {
            uint style = GetStyle(_widgetHwnd, GWL_STYLE);
            SetStyle(_widgetHwnd, GWL_STYLE, (style & ~WS_POPUP) | WS_CHILD);
            Marshal.SetLastPInvokeError(0);
            if (SetParent(_widgetHwnd, tray) == IntPtr.Zero && Marshal.GetLastPInvokeError() != 0)
            {
                Log.Info($"SetParent falhou (erro {Marshal.GetLastPInvokeError()}); usando modo overlay.");
                SetStyle(_widgetHwnd, GWL_STYLE, style);
                _overlay = true;
            }
        }

        if (_overlay)
            SetWindowLongPtr(_widgetHwnd, GWLP_HWNDPARENT, tray);

        Log.Info($"Widget anexado à barra ({(_overlay ? "overlay" : "child")}).");
    }

    void Layout()
    {
        if (_widget is null || !GetWindowRect(_tray, out var bar)) return;

        if (bar.Width <= bar.Height)
        {
            // Barra vertical (só possível no Win10): ainda não suportado.
            ShowWindow(_widgetHwnd, SW_HIDE);
            _lastPlacement = default;
            return;
        }

        double scale = ScaleFor(_tray);
        _targetWidth = (int)Math.Ceiling(_widget.PreferredWidthDip * scale);

        if (_shownWidth <= 0)
            _shownWidth = _targetWidth;
        else if (Math.Abs(_shownWidth - _targetWidth) >= 1 && !_animation.IsEnabled)
            _animation.Start();

        Place((int)Math.Round(_shownWidth));
    }

    void AnimationStep()
    {
        try
        {
            if (_widget is null) { _animation.Stop(); return; }
            double delta = _targetWidth - _shownWidth;
            if (Math.Abs(delta) < 1)
            {
                _shownWidth = _targetWidth;
                _animation.Stop();
            }
            else
            {
                // Ease-out exponencial: ~200 ms para chegar perto do alvo.
                _shownWidth += delta * 0.28;
            }
            Place((int)Math.Round(_shownWidth));
        }
        catch (Exception ex)
        {
            _animation.Stop();
            Log.Error(ex, "animação");
        }
    }

    void Place(int width)
    {
        if (!GetWindowRect(_tray, out var bar)) return;
        double scale = ScaleFor(_tray);
        bool left = _settings.Placement == WidgetPlacement.Left;

        var (before, total) = Neighbors(bar);

        RECT target;
        if (IsWindows11 || !TryPlaceWindows10(width, left, before, total, out target))
            target = left ? PlaceAtLeft(bar, width, scale) : PlaceNextToTray(bar, width, scale, before);

        if (!_overlay) MapWindowPoints(IntPtr.Zero, _tray, ref target, 2);

        if (target == _lastPlacement && IsWindowVisible(_widgetHwnd))
        {
            if (_overlay) SetWindowPos(_widgetHwnd, HWND_TOP, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            return;
        }

        SetWindowPos(_widgetHwnd, HWND_TOP, target.Left, target.Top, target.Width, target.Height,
            SWP_NOACTIVATE | SWP_SHOWWINDOW);
        _lastPlacement = target;
    }

    /// <summary>Win10: encolhe a lista de apps e ocupa o espaço liberado (à direita ou à esquerda dela).</summary>
    /// <summary>
    /// Largura (px) dos outros widgets na metade direita da barra: os que ficam entre nós e a
    /// bandeja ("before") e todos eles ("total"). Ver a regra no resumo da classe.
    /// </summary>
    (int Before, int Total) Neighbors(RECT bar)
    {
        int before = 0, total = 0;
        int middle = (bar.Left + bar.Right) / 2;
        for (var h = FindWindowEx(_tray, IntPtr.Zero, null, null); h != IntPtr.Zero; h = FindWindowEx(_tray, h, null, null))
        {
            if (h == _widgetHwnd || !IsWindowVisible(h)) continue;
            bool coop = GetProp(h, CoopProp) != IntPtr.Zero;
            if (!coop && !ClassName(h).StartsWith("HwndWrapper[", StringComparison.Ordinal)) continue;
            if (!GetWindowRect(h, out var r) || r.Width <= 0 || (r.Left + r.Right) / 2 < middle) continue;

            total += r.Width;
            if (!coop || OpenedBefore(h)) before += r.Width;
        }
        return (before, total);
    }

    /// <summary>O processo dono da janela abriu antes do nosso (empate: menor PID).</summary>
    bool OpenedBefore(IntPtr hwnd)
    {
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0 || pid == MyPid) return false;
        if (!_startTimes.TryGetValue(pid, out var start))
        {
            try
            {
                using var p = Process.GetProcessById((int)pid);
                start = p.StartTime;
            }
            catch
            {
                start = DateTime.MinValue; // sem acesso: considera mais antigo
            }
            _startTimes[pid] = start;
        }
        return start < MyStart || (start == MyStart && pid < MyPid);
    }

    bool TryPlaceWindows10(int width, bool left, int before, int total, out RECT target)
    {
        target = default;
        var rebar = FindWindowEx(_tray, IntPtr.Zero, "ReBarWindow32", null);
        var tasks = rebar == IntPtr.Zero ? IntPtr.Zero : FindWindowEx(rebar, IntPtr.Zero, "MSTaskSwWClass", null);
        if (tasks == IntPtr.Zero || !GetWindowRect(rebar, out var rb) || !GetWindowRect(tasks, out var ts))
            return false;

        if (rebar != _rebar || tasks != _tasks)
        {
            _rebar = rebar;
            _tasks = tasks;
            _naturalTasksLeft = -1;
            _appliedTasksLeft = int.MinValue;
        }

        var rel = ts;
        MapWindowPoints(IntPtr.Zero, rebar, ref rel, 2);
        // Se a lista não está onde a deixamos, o Explorer a recolocou: essa é a posição natural.
        if (_naturalTasksLeft < 0 || rel.Left != _appliedTasksLeft)
            _naturalTasksLeft = rel.Left;

        int available = rb.Width - _naturalTasksLeft;
        int tasksWidth = available - width - total;
        if (tasksWidth < 100) return false;

        int tasksLeft = left ? _naturalTasksLeft + width : _naturalTasksLeft;
        if (rel.Left != tasksLeft || rel.Width != tasksWidth)
            MoveWindow(tasks, tasksLeft, rel.Top, tasksWidth, rel.Height, true);
        _appliedTasksLeft = tasksLeft;

        int widgetLeft = left ? rb.Left + _naturalTasksLeft : rb.Right - before - width;
        target = new RECT(widgetLeft, rb.Top, widgetLeft + width, rb.Bottom);
        return true;
    }

    /// <summary>Logo à esquerda da bandeja do sistema.</summary>
    RECT PlaceNextToTray(RECT bar, int width, double scale, int before)
    {
        var notify = FindWindowEx(_tray, IntPtr.Zero, "TrayNotifyWnd", null);
        int right = notify != IntPtr.Zero && GetWindowRect(notify, out var n) && n.Width > 0
            ? n.Left
            : bar.Right - (int)(240 * scale);
        right -= (int)(4 * scale) + before;
        return new RECT(right - width, bar.Top, right, bar.Bottom);
    }

    /// <summary>Win11: na ponta esquerda da barra (pode cobrir o botão de Widgets do Windows).</summary>
    static RECT PlaceAtLeft(RECT bar, int width, double scale)
    {
        int left = bar.Left + (int)(8 * scale);
        return new RECT(left, bar.Top, left + width, bar.Bottom);
    }

    void UpdateTheme()
    {
        if (_tick++ % 10 != 0 && _lightTheme is not null) return;
        bool light = Theme.SystemTaskbarLight;
        if (light == _lightTheme) return;
        _lightTheme = light;
        _widget?.ApplyTheme(light);
    }

    void RestoreTaskList()
    {
        if (_tasks == IntPtr.Zero || !IsWindow(_tasks) || _naturalTasksLeft < 0) return;
        if (!GetWindowRect(_rebar, out var rb) || !GetWindowRect(_tasks, out var ts)) return;
        var rel = ts;
        MapWindowPoints(IntPtr.Zero, _rebar, ref rel, 2);
        MoveWindow(_tasks, _naturalTasksLeft, rel.Top, rb.Width - _naturalTasksLeft, rel.Height, true);
        _appliedTasksLeft = _naturalTasksLeft;
    }

    public void Dispose()
    {
        _timer.Stop();
        _animation.Stop();
        _settings.PropertyChanged -= OnSettingsChanged;
        try { RestoreTaskList(); } catch (Exception ex) { Log.Error(ex, "restaurar barra"); }
        CloseWidget();
    }
}
