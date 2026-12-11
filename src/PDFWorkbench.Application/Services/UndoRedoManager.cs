namespace PDFWorkbench.Application.Services;

public interface IUndoableAction
{
    string Description { get; }
    Task ExecuteAsync(CancellationToken ct = default);
    Task UndoAsync(CancellationToken ct = default);
}

public sealed class UndoRedoManager
{
    private readonly Stack<IUndoableAction> _undoStack = new();
    private readonly Stack<IUndoableAction> _redoStack = new();

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;

    public async Task ExecuteAsync(IUndoableAction action, CancellationToken ct = default)
    {
        await action.ExecuteAsync(ct);
        _undoStack.Push(action);
        _redoStack.Clear();
    }

    public async Task UndoAsync(CancellationToken ct = default)
    {
        if (!CanUndo) return;
        var action = _undoStack.Pop();
        await action.UndoAsync(ct);
        _redoStack.Push(action);
    }

    public async Task RedoAsync(CancellationToken ct = default)
    {
        if (!CanRedo) return;
        var action = _redoStack.Pop();
        await action.ExecuteAsync(ct);
        _undoStack.Push(action);
    }
}
