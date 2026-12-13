using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using ClaudeFuel.Native;
using ClaudeFuel.ViewModels;
using static ClaudeFuel.Native.Win32;

namespace ClaudeFuel.Views;

/// <summary>Painel de detalhes que abre logo acima (ou abaixo) da barra de tarefas.</summary>
public partial class PopupWindow : Window
{
    readonly AppState _state;
    DateTime _lastHiddenUtc;

    RECT _anchor, _taskbar;

    public PopupWindow(AppState state)
    {
        InitializeComponent();
        _state = state;
        DataContext = state;
        ApplyTheme();
        Deactivated += (_, _) => HidePopup();
        // Trocar de tela muda a altura: mantém o popup encostado na barra.
        SizeChanged += (_, _) =>
        {
            if (IsVisible) PositionNear(new WindowInteropHelper(this).Handle, _anchor, _taskbar);
        };
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            SetStyle(hwnd, GWL_EXSTYLE, GetStyle(hwnd, GWL_EXSTYLE) | WS_EX_TOOLWINDOW);
        };
        state.Settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(SettingsVm.Theme) or nameof(SettingsVm.Accent)) ApplyTheme();
        };
    }

    void ApplyTheme() => Theme.Apply(this, Theme.IsLight(_state.Settings.Theme), _state.Settings.Accent);

    public void Toggle(RECT anchor, RECT taskbar)
    {
        if (IsVisible)
        {
            HidePopup();
            return;
        }

        // Clicar no widget com o popup aberto tira o foco do popup (que se esconde)
        // antes do clique chegar aqui; sem isto ele reabriria na mesma hora.
        if ((DateTime.UtcNow - _lastHiddenUtc).TotalMilliseconds < 300) return;

        Open(anchor, taskbar);
    }

    /// <summary>Abre (ou mantém aberto) o popup já na tela de configurações.</summary>
    public void ShowSettings(RECT anchor, RECT taskbar)
    {
        ShowView(settings: true);
        if (IsVisible) Activate();
        else Open(anchor, taskbar);
    }

    void Open(RECT anchor, RECT taskbar)
    {
        _anchor = anchor;
        _taskbar = taskbar;
        ApplyTheme(); // o tema do Windows pode ter mudado desde a última vez
        Opacity = 0;
        Show();
        UpdateLayout();

        var hwnd = new WindowInteropHelper(this).Handle;
        // Duas passadas: se o popup mudar de monitor (DPI diferente), o tamanho muda.
        for (int pass = 0; pass < 2; pass++)
        {
            PositionNear(hwnd, anchor, taskbar);
            UpdateLayout();
        }

        Opacity = 1;
        Activate();

        // Abriu com números de mais de um minuto atrás: busca os atuais.
        if (_state.UpdatedAt is not { } at || DateTime.Now - at > TimeSpan.FromMinutes(1))
            _state.RefreshCommand?.Execute(null);
    }

    void PositionNear(IntPtr hwnd, RECT anchor, RECT taskbar)
    {
        double scale = ScaleFor(hwnd);
        int w = (int)Math.Round(ActualWidth * scale);
        int h = (int)Math.Round(ActualHeight * scale);

        var monitor = MonitorFromRect(ref anchor, MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfo(monitor, ref info);
        var work = info.rcWork;
        var screen = info.rcMonitor;

        int x = (anchor.Left + anchor.Right) / 2 - w / 2;
        x = Math.Clamp(x, work.Left, Math.Max(work.Left, work.Right - w));

        bool taskbarAtBottom = taskbar.Top >= (screen.Top + screen.Bottom) / 2;
        int y = taskbarAtBottom
            ? Math.Min(work.Bottom, taskbar.Top) - h
            : Math.Max(work.Top, taskbar.Bottom);

        SetWindowPos(hwnd, HWND_TOPMOST, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
    }

    void HidePopup()
    {
        if (!IsVisible) return;
        Hide();
        ShowView(settings: false); // na próxima abertura, volta para a tela principal
        _lastHiddenUtc = DateTime.UtcNow;
    }

    void ShowView(bool settings)
    {
        SettingsView.Visibility = settings ? Visibility.Visible : Visibility.Collapsed;
        MainView.Visibility = settings ? Visibility.Collapsed : Visibility.Visible;
    }

    void Settings_Click(object sender, RoutedEventArgs e) => ShowView(settings: true);

    void Back_Click(object sender, RoutedEventArgs e) => ShowView(settings: false);

    void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        if (SettingsView.IsVisible) ShowView(settings: false);
        else HidePopup();
    }
}
