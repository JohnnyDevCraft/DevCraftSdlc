using DevCraft.Core.Secrets;
using DevCraft.Core.ServiceControl;

namespace DevCraft.Core.Tests;

internal sealed class FakeSecretProcess : ISecretProcess
{
    private readonly Queue<CommandResult> _results = new();

    public List<(string File, string[] Arguments, string? Input)> Calls { get; } = [];

    public void Returns(int exitCode, string output = "") => _results.Enqueue(new CommandResult(exitCode, output));

    public CommandResult Run(string fileName, IReadOnlyList<string> arguments, string? standardInput = null)
    {
        Calls.Add((fileName, arguments.ToArray(), standardInput));
        return _results.Count > 0 ? _results.Dequeue() : new CommandResult(0, "");
    }
}

public class MacKeychainSecretStoreTests
{
    [Fact]
    public void Set_PassesSecretOnStandardInputNotArguments()
    {
        var process = new FakeSecretProcess();

        new MacKeychainSecretStore(process).Set("trello.token", "ATTAsecret123");

        var call = Assert.Single(process.Calls);
        Assert.Equal("/usr/bin/security", call.File);
        Assert.Equal(["-i"], call.Arguments);
        Assert.Equal("add-generic-password -U -s DevCraft -a trello.token -w ATTAsecret123\n", call.Input);
    }

    [Fact]
    public void Set_Fails_Throws()
    {
        var process = new FakeSecretProcess();
        process.Returns(1, "returned 1");

        Assert.Throws<SecretStoreException>(() => new MacKeychainSecretStore(process).Set("trello.token", "abc"));
    }

    [Fact]
    public void Get_ReturnsPassword()
    {
        var process = new FakeSecretProcess();
        process.Returns(0, "ATTAsecret123\n");

        var value = new MacKeychainSecretStore(process).Get("trello.token");

        Assert.Equal("ATTAsecret123", value);
        Assert.Equal(["find-generic-password", "-s", "DevCraft", "-a", "trello.token", "-w"], process.Calls.Single().Arguments);
    }

    [Fact]
    public void Get_NotFound_ReturnsNull()
    {
        var process = new FakeSecretProcess();
        process.Returns(44, "could not be found");

        Assert.Null(new MacKeychainSecretStore(process).Get("trello.token"));
    }

    [Fact]
    public void Delete_NotFound_IsFine()
    {
        var process = new FakeSecretProcess();
        process.Returns(44);

        new MacKeychainSecretStore(process).Delete("trello.token");

        Assert.Equal(["delete-generic-password", "-s", "DevCraft", "-a", "trello.token"], process.Calls.Single().Arguments);
    }
}

public class LinuxSecretToolStoreTests
{
    [Fact]
    public void Set_PassesSecretOnStandardInput()
    {
        var process = new FakeSecretProcess();

        new LinuxSecretToolStore(process).Set("trello.token", "ATTAsecret123");

        var call = Assert.Single(process.Calls);
        Assert.Equal("secret-tool", call.File);
        Assert.Equal(["store", "--label=DevCraft trello.token", "service", "DevCraft", "account", "trello.token"], call.Arguments);
        Assert.Equal("ATTAsecret123", call.Input);
    }

    [Fact]
    public void Get_EmptyLookup_ReturnsNull()
    {
        var process = new FakeSecretProcess();
        process.Returns(1, "");

        Assert.Null(new LinuxSecretToolStore(process).Get("trello.token"));
        Assert.Equal(["lookup", "service", "DevCraft", "account", "trello.token"], process.Calls.Single().Arguments);
    }

    [Fact]
    public void Set_ToolMissing_ExplainsHowToInstall()
    {
        var process = new FakeSecretProcess();
        process.Returns(127, "secret-tool: not found");

        var error = Assert.Throws<SecretStoreException>(() => new LinuxSecretToolStore(process).Set("trello.token", "abc"));

        Assert.Contains("libsecret-tools", error.Message);
    }
}

public class SecretValidationTests
{
    [Theory]
    [InlineData("abc\n-w other")]
    [InlineData("abc def")]
    [InlineData("abc\"")]
    [InlineData("")]
    public void Set_UnsafeValue_IsRejectedBeforeAnyCommand(string value)
    {
        var process = new FakeSecretProcess();

        Assert.Throws<SecretStoreException>(() => new MacKeychainSecretStore(process).Set("trello.token", value));
        Assert.Throws<SecretStoreException>(() => new LinuxSecretToolStore(process).Set("trello.token", value));
        Assert.Empty(process.Calls);
    }

    [Theory]
    [InlineData("Trello Token")]
    [InlineData("a;b")]
    [InlineData("trello.token\n")]
    public void UnsafeName_IsRejected(string name)
    {
        var process = new FakeSecretProcess();

        Assert.Throws<SecretStoreException>(() => new MacKeychainSecretStore(process).Get(name));
        Assert.Empty(process.Calls);
    }
}
