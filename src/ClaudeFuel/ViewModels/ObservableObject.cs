using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace ClaudeFuel.ViewModels;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }
}

/// <summary>Comando assíncrono que ignora cliques repetidos enquanto executa.</summary>
public sealed class AsyncCommand(Func<Task> run) : ICommand
{
    bool _busy;

    public event EventHandler? CanExecuteChanged { add { } remove { } }

    public bool CanExecute(object? parameter) => true;

    public async void Execute(object? parameter)
    {
        if (_busy) return;
        _busy = true;
        try { await run(); }
        catch (Exception ex) { Log.Error(ex, "comando"); }
        finally { _busy = false; }
    }
}
