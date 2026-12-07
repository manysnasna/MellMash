using MellMash.Core.Model;

namespace MellMash.Core.Commands;

public sealed class RemoveClipCommand : IProjectCommand
{
    private readonly Guid _id;
    private Clip? _removed;
    private int _index;
    public string Description => "Remove clip";
    public RemoveClipCommand(Guid id) => _id = id;
    public void Execute(Project p)
    {
        _index = p.Clips.FindIndex(c => c.Id == _id);
        _removed = p.FindClip(_id)?.Clone();
        if (_index >= 0) p.Clips.RemoveAt(_index);
    }
    public void Undo(Project p)
    {
        if (_removed is null) return;
        var idx = _index < 0 || _index > p.Clips.Count ? p.Clips.Count : _index;
        p.Clips.Insert(idx, _removed);
    }
}