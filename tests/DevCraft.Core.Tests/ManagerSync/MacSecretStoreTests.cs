using DevCraft.Core.Secrets;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>
/// TEST-041: <c>security -i</c> splits lines at 4,096 characters and runs the rest as a second command, so the store
/// refuses such a line before starting the tool (Research T4). The value rule is relaxed here to reach that length.
/// </summary>
public class MacSecretStoreTests
{
    private const string Name = "manager.refresh-token";

    private static readonly int LineOverhead = $"add-generic-password -U -s DevCraft -a {Name} -w \n".Length;

    private static MacKeychainSecretStore Store(FakeSecretProcess process) => new(process, checkValue: _ => { });

    [Fact]
    public void RefusesOverlongCommandLine()
    {
        var process = new FakeSecretProcess();
        var value = new string('a', 4096 - LineOverhead);

        var error = Assert.Throws<SecretStoreException>(() => Store(process).Set(Name, value));

        Assert.Empty(process.Calls);
        Assert.Contains("4096", error.Message);
        Assert.DoesNotContain(value, error.Message);
    }

    [Fact]
    public void AcceptsCommandLineJustUnderTheLimit()
    {
        var process = new FakeSecretProcess();

        Store(process).Set(Name, new string('a', 4095 - LineOverhead));

        Assert.Equal(4095, Assert.Single(process.Calls).Input!.Length);
    }
}
