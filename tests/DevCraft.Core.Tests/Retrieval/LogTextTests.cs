using DevCraft.Core.Automation;
using DevCraft.Core.Retrieval;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests.Retrieval;

/// <summary>WI-132 R2.11, A13: a shortened preview of Manager text keeps both untrusted markers.</summary>
public class LogTextTests
{
    [Fact]
    public void ShortPreviewOfRemoteTextStaysWrapped()
    {
        var text = new string('a', 39) + "😀" + new string('z', 500);

        var preview = LogText.Preview(text, LogAuthor.ManagerOrigin, 40);

        Assert.StartsWith(RemoteInstructionText.Opening + "\n", preview);
        Assert.EndsWith("\n" + RemoteInstructionText.Closing, preview);
        var served = preview[(RemoteInstructionText.Opening.Length + 1)..^(RemoteInstructionText.Closing.Length + 1)];
        Assert.Equal(new string('a', 39), served); // the cut never leaves a lone surrogate
    }

    [Fact]
    public void ShortPreviewOfLocalTextIsCutOnly()
    {
        Assert.Equal(new string('x', 40), LogText.Preview(new string('x', 100), null, 40));
    }
}
