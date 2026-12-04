using DevCraft.Cli.Menus;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>A main-menu section that fails with an unexpected exception.</summary>
internal sealed class ThrowingSection(Exception exception) : ICliSection
{
    public void Run(CliSession session) => throw exception;
}
