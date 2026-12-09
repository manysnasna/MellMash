using System;
using System.Collections.Generic;
using MellMash.Core.Model;

namespace MellMash.Core.Commands;

public sealed class UndoStack
{
    public int Capacity { get; }
    private readonly Stack<IProjectCommand> _undo = new();
    private readonly Stack<IProjectCommand> _redo = new();
    private readonly Project _project;

    public event Action? Changed;

    public UndoStack(Project project, int capacity = 200)
    {
        _project = project;
        Capacity = capacity;
    }

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public int UndoCount => _undo.Count;
    public int RedoCount => _redo.Count;

    public void Do(IProjectCommand command)
    {
        command.Execute(_project);
        _undo.Push(command);
        if (_undo.Count > Capacity)
        {
            // ToArray() is top-first. Keep the newest `Capacity` commands
            // and push them back oldest-first so the top stays the newest.
            var arr = _undo.ToArray();
            _undo.Clear();
            for (int i = Capacity - 1; i >= 0; i--) _undo.Push(arr[i]);
        }
        _redo.Clear();
        Changed?.Invoke();
    }

    public void Undo()
    {
        if (!CanUndo) return;
        var cmd = _undo.Pop();
        cmd.Undo(_project);
        _redo.Push(cmd);
        Changed?.Invoke();
    }

    public void Redo()
    {
        if (!CanRedo) return;
        var cmd = _redo.Pop();
        cmd.Execute(_project);
        _undo.Push(cmd);
        Changed?.Invoke();
    }

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        Changed?.Invoke();
    }
}