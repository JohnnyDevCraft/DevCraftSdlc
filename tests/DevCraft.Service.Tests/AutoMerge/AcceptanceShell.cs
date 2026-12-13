using DevCraft.Core.Automation;
using DevCraft.Core.Tests.AutoMerge;

namespace DevCraft.Service.Tests.AutoMerge;

/// <summary><c>gh</c> is answered in memory, so no test reaches GitHub; every other command runs in a real shell.</summary>
internal sealed class AcceptanceShell(FakeGitHub gitHub) : IShellRunner
{
    private readonly OperatorShell _real = new(OperatingSystem.IsWindows() ? null : "/bin/bash");

    public Task<ShellResult> RunAsync(string commandLine, string workingDirectory, CancellationToken cancellationToken = default) =>
        commandLine.StartsWith("gh ", StringComparison.Ordinal) ? gitHub.RunAsync(commandLine, workingDirectory, cancellationToken) : _real.RunAsync(commandLine, workingDirectory, cancellationToken);

    public Task<int> RunLoggedAsync(string commandLine, string workingDirectory, string logFile, CancellationToken cancellationToken) =>
        _real.RunLoggedAsync(commandLine, workingDirectory, logFile, cancellationToken);

    public string Quote(string value) => gitHub.Quote(value);
}
