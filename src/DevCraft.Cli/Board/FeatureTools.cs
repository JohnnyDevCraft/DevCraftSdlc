using DevCraft.Cli.Agents;
using DevCraft.Core.Automation;

namespace DevCraft.Cli.Board;

/// <summary>
/// The process, Git and launch access the Board and feature screens need, behind interfaces so tests use fakes (R9.3).
/// </summary>
public sealed record FeatureTools(
    IGitRunner Git,
    IShellRunner Shell,
    IInteractiveProcessRunner Interactive,
    IFeatureDirectoryOpener Opener)
{
    public static FeatureTools Production()
    {
        OperatorShell shell = new();
        return new FeatureTools(new ProcessGitRunner(), shell, new ShellInteractiveProcessRunner(shell), new CodeFeatureDirectoryOpener());
    }
}
