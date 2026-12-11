using DevCraft.Cli.Agents;
using DevCraft.Core.Automation;

namespace DevCraft.Cli.Board;

/// <summary>
/// The process and Git access the Board and feature screens need, behind interfaces so tests use fakes (R9.3). Opening
/// VS Code or a terminal goes through the service (WI-143 R5), so there is no local opener.
/// </summary>
public sealed record FeatureTools(
    IGitRunner Git,
    IShellRunner Shell,
    IInteractiveProcessRunner Interactive)
{
    public static FeatureTools Production()
    {
        OperatorShell shell = new();
        return new FeatureTools(new ProcessGitRunner(), shell, new ShellInteractiveProcessRunner(shell));
    }
}
