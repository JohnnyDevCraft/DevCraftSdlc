using System.Text;
using DevCraft.Core.Automation;

namespace DevCraft.Core.Tests.Processes;

/// <summary>The macOS <c>KERN_PROCARGS2</c> block: argument count, executable path, padding, NUL-separated arguments, environment.</summary>
public sealed class ProcArgsParserTests
{
    private static byte[] Block(int count, string path, int padding, params string[] strings) =>
        [.. BitConverter.GetBytes(count), .. Encoding.UTF8.GetBytes(path), .. new byte[padding], .. strings.SelectMany(s => Encoding.UTF8.GetBytes(s + "\0"))];

    [Fact]
    public void PathAndArguments_AreRead_WithoutTheProgramNameOrTheEnvironment()
    {
        var parsed = ProcArgsParser.Parse(Block(3, "/opt/devcraft-service", 5, "devcraft-service", "mcp", "--x", "HOME=/Users/u"));

        Assert.NotNull(parsed);
        Assert.Equal("/opt/devcraft-service", parsed.ExecutablePath);
        Assert.Equal(["mcp", "--x"], parsed.Arguments);
    }

    [Fact]
    public void SpacesAndEmptyArguments_AreKept()
    {
        var parsed = ProcArgsParser.Parse(Block(4, "/My Apps/devcraft-service", 1, "./devcraft-service", "two words", "", "é"));

        Assert.Equal("/My Apps/devcraft-service", parsed!.ExecutablePath);
        Assert.Equal(["two words", "", "é"], parsed.Arguments);
    }

    [Fact]
    public void OnlyTheProgramName_IsAnEmptyList() =>
        Assert.Empty(ProcArgsParser.Parse(Block(1, "/opt/s", 3, "s", "HOME=/"))!.Arguments!);

    [Fact]
    public void ZeroCount_HasNoReadableArguments() =>
        Assert.Null(ProcArgsParser.Parse(Block(0, "/opt/s", 3))!.Arguments);

    [Fact]
    public void FewerStringsThanCounted_HasNoReadableArguments() =>
        Assert.Null(ProcArgsParser.Parse(Block(4, "/opt/s", 1, "s", "mcp"))!.Arguments);

    [Fact]
    public void LastStringCutOff_HasNoReadableArguments() =>
        Assert.Null(ProcArgsParser.Parse(Block(2, "/opt/s", 1, "s", "mcp")[..^2])!.Arguments);

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(4)]
    public void BlockWithoutAPath_IsUnreadable(int length) => Assert.Null(ProcArgsParser.Parse(new byte[length]));
}
