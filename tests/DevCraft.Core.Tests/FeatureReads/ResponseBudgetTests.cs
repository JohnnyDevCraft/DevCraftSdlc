using System.Text;
using DevCraft.Core.FeatureReads;

namespace DevCraft.Core.Tests.FeatureReads;

public class ResponseBudgetTests
{
    [Fact]
    public void ToolTextIsMeasuredInUtf8Bytes()
    {
        const string body = "{\"text\":\"ascii é 😀\"}";

        var bytes = ResponseBudget.ToolTextBytes(200, "OK", body);

        Assert.Equal(Encoding.UTF8.GetByteCount("HTTP 200 OK\n\n" + body), bytes);
    }

    [Fact]
    public void ABodyFitsUpToTheBudgetAndNotBeyond()
    {
        var overhead = Encoding.UTF8.GetByteCount("HTTP 200 OK\n\n");
        var atLimit = new string('a', ResponseBudget.MaxToolTextBytes - overhead);

        Assert.True(ResponseBudget.Fits(200, "OK", atLimit));
        Assert.False(ResponseBudget.Fits(200, "OK", atLimit + "a"));
    }
}
