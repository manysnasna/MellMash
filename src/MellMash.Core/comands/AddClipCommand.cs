using MellMash.Core.Model;

namespace MellMash.Core.Commands;

public sealed class AddClipCommand : IProjectCommand
{
    private readonly Clip _clip;
    public string Description => "Add clip";
    public AddClipCommand(Clip clip) => _clip = clip;
    public void Execute(Project p) => p.Clips.Add(_clip.Clone());
    public void Undo(Project p) => p.Clips.RemoveAll(c => c.Id == _clip.Id);
}