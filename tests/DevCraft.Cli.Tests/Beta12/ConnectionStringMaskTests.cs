using DevCraft.Cli.Settings;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>R8.2: a quoted password that contains a semicolon is masked whole and restored whole.</summary>
public sealed class ConnectionStringMaskTests
{
    [Theory]
    [InlineData("Server=db;Password=\"ab;cd\";Database=x")]
    [InlineData("Server=db;Pwd='ab;cd';Database=x")]
    public void QuotedPasswordWithSemicolonIsMaskedWhole(string stored)
    {
        string masked = ConnectionStringMask.Apply(stored);

        Assert.Equal("Server=db;" + stored.Split(';')[1].Split('=')[0] + "=" + ConnectionStringMask.Mask + ";Database=x", masked);
    }

    [Fact]
    public void QuotedPasswordIsRestoredWhole()
    {
        const string stored = "Server=db;Password=\"ab;cd\";Database=x";

        string restored = ConnectionStringMask.Restore(ConnectionStringMask.Apply(stored).Replace("Server=db", "Server=db2"), stored);

        Assert.Equal("Server=db2;Password=\"ab;cd\";Database=x", restored);
    }
}
