using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace G502Hub.App.ViewModels;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    // every view model, so a language switch can refresh all bound texts at once
    private static readonly List<WeakReference<ObservableObject>> Live = [];

    static ObservableObject() => Loc.Changed += RefreshAll;

    protected ObservableObject()
    {
        lock (Live) Live.Add(new WeakReference<ObservableObject>(this));
    }

    /// <summary>Tells the UI that every property may have changed (texts in another language).</summary>
    private static void RefreshAll()
    {
        List<ObservableObject> alive = [];
        lock (Live)
        {
            Live.RemoveAll(r => !r.TryGetTarget(out _));
            foreach (var r in Live) if (r.TryGetTarget(out var o)) alive.Add(o);
        }
        foreach (var o in alive) o.PropertyChanged?.Invoke(o, new PropertyChangedEventArgs(string.Empty));
    }

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Raise(name!);
        return true;
    }

    protected void Raise(params string[] names)
    {
        foreach (var n in names) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    }
}

public sealed class RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null) : ICommand
{
    public RelayCommand(Action execute) : this(_ => execute()) { }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => canExecute?.Invoke(parameter) ?? true;
    public void Execute(object? parameter) => execute(parameter);
}

/// <summary>A command running async work; errors go to the given handler.</summary>
public sealed class AsyncCommand(Func<object?, Task> execute, Action<Exception> onError, Func<bool>? canExecute = null) : ICommand
{
    private bool _running;

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => !_running && (canExecute?.Invoke() ?? true);

    public async void Execute(object? parameter)
    {
        _running = true;
        CommandManager.InvalidateRequerySuggested();
        try { await execute(parameter); }
        catch (Exception e) { onError(e); }
        finally
        {
            _running = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }
}
