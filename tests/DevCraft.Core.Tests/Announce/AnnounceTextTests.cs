using DevCraft.Core.Announce;

namespace DevCraft.Core.Tests.Announce;

/// <summary>Cleaning agent text and Work Item names before they are spoken (WI-140 R1.2, R1.3, R6.1).</summary>
public class AnnounceTextTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \n\t ")]
    public void Normalize_BlankText_IsAbsent(string? text) => Assert.Null(AnnounceText.Normalize(text));

    [Fact]
    public void Clean_StripsMarkdownCodeAndUrls()
    {
        var text = "## Done\n**I found** two `risks` in [the docs](https://example.test/a). See https://example.test/b\n```\nrm -rf /\n```\n- Fixed it.";

        var cleaned = AnnounceText.Clean(text);

        Assert.Equal("Done I found two risks in the docs. See Fixed it.", cleaned);
    }

    [Fact]
    public void Clean_CapsAt300AtSentenceEnd()
    {
        var text = string.Concat(Enumerable.Repeat("I checked one more module today. ", 20));

        var cleaned = AnnounceText.Clean(text)!;

        Assert.True(cleaned.Length <= AnnounceText.MaxAgentTextLength);
        Assert.EndsWith("today.", cleaned);
    }

    [Fact]
    public void Clean_NoSentenceEnd_CutsAtWordBoundary()
    {
        var text = string.Concat(Enumerable.Repeat("word ", 100));

        var cleaned = AnnounceText.Clean(text)!;

        Assert.True(cleaned.Length <= AnnounceText.MaxAgentTextLength);
        Assert.EndsWith("word", cleaned);
    }

    [Fact]
    public void Clean_CollapsesWhitespaceAndControlChars()
    {
        Assert.Equal("One two three.", AnnounceText.Clean("One\u0007   two\r\n\tthree."));
    }

    [Theory]
    [InlineData("Feature – Login API", "Login API")]
    [InlineData("Bug - Crash on save", "Crash on save")]
    [InlineData("Task: Update the docs", "Update the docs")]
    public void ShortName_StripsTypePrefix(string name, string expected) => Assert.Equal(expected, AnnounceText.ShortName(name));

    [Theory]
    [InlineData("DevCraft Announce: Native Speech for Work Item and Feature Status Changes", "DevCraft Announce")]
    [InlineData("Add a very long name that keeps going without any separator at all", "Add a very long name that")]
    public void ShortName_LongName_CutsAtColonOrSixWords(string name, string expected) => Assert.Equal(expected, AnnounceText.ShortName(name));
}
