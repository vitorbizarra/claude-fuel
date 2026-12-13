using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using ClaudeFuel.Native;
using ClaudeFuel.ViewModels;

namespace ClaudeFuel.Views;

public partial class TaskbarWidgetWindow : Window
{
    readonly AppState _state;
    bool _lightTaskbar;

    public event EventHandler? Clicked;
    public event EventHandler? ExitRequested;
    /// <summary>Abrir as configurações; true = já verificar atualizações.</summary>
    public event EventHandler<bool>? SettingsRequested;
    /// <summary>Algo que muda a largura do widget mudou.</summary>
    public event EventHandler? ContentChanged;

    public TaskbarWidgetWindow(AppState state)
    {
        InitializeComponent();
        _state = state;
        DataContext = state;
        SourceInitialized += (_, _) =>
        {
            // Fora do Alt+Tab e sem roubar o foco ao clicar.
            var hwnd = new WindowInteropHelper(this).Handle;
            uint ex = Win32.GetStyle(hwnd, Win32.GWL_EXSTYLE);
            Win32.SetStyle(hwnd, Win32.GWL_EXSTYLE, ex | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE);
        };

        state.PropertyChanged += OnContentChanged;
        state.Settings.PropertyChanged += OnSettingsChanged;
        foreach (var limit in state.Limits) limit.PropertyChanged += OnContentChanged;
        Closed += (_, _) =>
        {
            state.PropertyChanged -= OnContentChanged;
            state.Settings.PropertyChanged -= OnSettingsChanged;
            foreach (var limit in state.Limits) limit.PropertyChanged -= OnContentChanged;
        };
    }

    void OnContentChanged(object? sender, PropertyChangedEventArgs e) => ContentChanged?.Invoke(this, EventArgs.Empty);

    void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingsVm.Accent)) ApplyTheme(_lightTaskbar);
        ContentChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Largura que o conteúdo atual precisa (em DIPs), usada pelo TaskbarHost.</summary>
    public double PreferredWidthDip
    {
        get
        {
            ContentPanel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return Math.Ceiling(ContentPanel.DesiredSize.Width + Root.Padding.Left + Root.Padding.Right + 2);
        }
    }

    public void ApplyTheme(bool lightTaskbar)
    {
        _lightTaskbar = lightTaskbar;
        var fg = lightTaskbar ? Colors.Black : Colors.White;
        Resources["Accent"] = Theme.Brush(Theme.AccentColor(_state.Settings.Accent, lightTaskbar));
        Resources["Warning"] = Theme.Brush(lightTaskbar ? Theme.Rgb(0xB5, 0x5A, 0x00) : Theme.Rgb(0xF7, 0xA1, 0x3B));
        Resources["Critical"] = Theme.Brush(lightTaskbar ? Theme.Rgb(0xC4, 0x2B, 0x1C) : Theme.Rgb(0xFF, 0x6B, 0x6B));
        Resources["Fg"] = Brush(fg, 0xFF);
        Resources["Track"] = Brush(fg, 0x40);
        Resources["HoverBrush"] = Brush(fg, 0x1A);
        Resources["PressedBrush"] = Brush(fg, 0x33);
    }

    static SolidColorBrush Brush(Color c, byte alpha)
    {
        var b = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
        b.Freeze();
        return b;
    }

    void Root_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) => Clicked?.Invoke(this, EventArgs.Empty);

    void Exit_Click(object sender, RoutedEventArgs e) => ExitRequested?.Invoke(this, EventArgs.Empty);
    void Settings_Click(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke(this, false);
    void CheckUpdates_Click(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke(this, true);

    // O ContextMenu abre numa janela própria, fora da árvore visual do widget, e não
    // herda o DataContext de forma confiável: atribuímos aqui, a cada abertura.
    void ContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        if (sender is ContextMenu menu) menu.DataContext = _state;
    }
}
