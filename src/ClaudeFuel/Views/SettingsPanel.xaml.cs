using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using ClaudeFuel.Localization;
using ClaudeFuel.Taskbar;
using ClaudeFuel.ViewModels;

namespace ClaudeFuel.Views;

/// <summary>Configurações, exibidas dentro do popup (DataContext = AppState).</summary>
public partial class SettingsPanel : UserControl
{
    SettingsVm? _settings;

    public SettingsPanel()
    {
        InitializeComponent();
        Win11Hint.Visibility = TaskbarHost.IsWindows11 ? Visibility.Visible : Visibility.Collapsed;
        BuildAccentSwatches();
        DataContextChanged += (_, _) => BindSettings((DataContext as AppState)?.Settings);
    }

    void BuildAccentSwatches()
    {
        foreach (var (choice, nameKey) in Theme.AccentOptions)
        {
            var swatch = new RadioButton
            {
                Style = (Style)FindResource("Swatch"),
                GroupName = "Accent",
                // Tag = visibilidade do logo do Windows (no lugar da bolinha).
                Tag = choice == AccentChoice.System ? Visibility.Visible : Visibility.Collapsed,
                DataContext = choice,
            };
            swatch.SetBinding(ToolTipProperty, Loc.Bind(nameKey));
            // A cor da bolinha acompanha o tema do painel (claro/escuro).
            swatch.SetResourceReference(BackgroundProperty, Theme.SwatchKey(choice));
            swatch.Checked += (_, _) =>
            {
                if (_settings is not null) _settings.Accent = choice;
            };
            AccentPanel.Children.Add(swatch);
        }
    }

    void BindSettings(SettingsVm? settings)
    {
        if (_settings is not null) _settings.PropertyChanged -= OnSettingsChanged;
        _settings = settings;
        if (_settings is not null) _settings.PropertyChanged += OnSettingsChanged;
        SyncAccent();
    }

    void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingsVm.Accent)) SyncAccent();
    }

    void SyncAccent()
    {
        foreach (var swatch in AccentPanel.Children.OfType<RadioButton>())
            swatch.IsChecked = _settings is not null && (AccentChoice)swatch.DataContext == _settings.Accent;
    }
}
