using MellMash.Core.Model;

namespace MellMash.Core.Commands;

public interface IProjectCommand
{
    void Execute(Project project);
    void Undo(Project project);
    string Description { get; }
}