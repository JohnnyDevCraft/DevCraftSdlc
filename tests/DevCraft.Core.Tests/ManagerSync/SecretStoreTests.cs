using DevCraft.Core.Secrets;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>TEST-040: the value rule holds a Passport refresh token on every store (R11, D2).</summary>
public class SecretStoreTests
{
    private const string UrlSafe = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789._~-";

    private static string Token(int length) => string.Concat(Enumerable.Range(0, length).Select(i => UrlSafe[i % UrlSafe.Length]));

    [Fact]
    public void AcceptsUrlSafeTokenUpTo1280()
    {
        var token = Token(1280);
        var mac = new FakeSecretProcess();
        var linux = new FakeSecretProcess();

        SecretRules.CheckValue(token);
        new MacKeychainSecretStore(mac).Set("manager.refresh-token.0f8fad5b-d9cb-469f-a165-70867728950e", token);
        new LinuxSecretToolStore(linux).Set("manager.refresh-token.0f8fad5b-d9cb-469f-a165-70867728950e", token);

        Assert.EndsWith($"-w {token}\n", Assert.Single(mac.Calls).Input);
        Assert.Equal(token, Assert.Single(linux.Calls).Input);
    }

    [Theory]
    [InlineData(1281)]
    [InlineData(4000)]
    public void RejectsTokenLongerThan1280(int length)
    {
        var process = new FakeSecretProcess();

        Assert.Throws<SecretStoreException>(() => new MacKeychainSecretStore(process).Set("manager.refresh-token", Token(length)));
        Assert.Throws<SecretStoreException>(() => new LinuxSecretToolStore(process).Set("manager.refresh-token", Token(length)));
        Assert.Empty(process.Calls);
    }

    [Theory]
    [InlineData("abc+def")]
    [InlineData("abc/def")]
    [InlineData("abc def")]
    [InlineData("abc=")]
    [InlineData("abc;rm")]
    [InlineData("abc\n")]
    public void RejectsCharactersOutsideTheUrlSafeSet(string value)
    {
        var process = new FakeSecretProcess();

        Assert.Throws<SecretStoreException>(() => new MacKeychainSecretStore(process).Set("manager.refresh-token", value));
        Assert.Throws<SecretStoreException>(() => new LinuxSecretToolStore(process).Set("manager.refresh-token", value));
        Assert.Empty(process.Calls);
    }

    [Fact]
    public void ExistingTrelloValueStillAccepted()
    {
        var trelloToken = "ATTA" + new string('a', 60) + "0123456789ABCDEF";

        SecretRules.CheckValue(trelloToken);
        SecretRules.CheckValue("0123456789abcdef0123456789abcdef");
    }
}
