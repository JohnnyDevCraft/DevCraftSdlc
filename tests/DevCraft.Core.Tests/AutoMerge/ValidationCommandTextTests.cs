using DevCraft.Core.Workflow.AutoMerge;

namespace DevCraft.Core.Tests.AutoMerge;

/// <summary>
/// Code Review finding 1, Security Review finding 2 (WI-145 R34): a submitted command may not hide its own exit code behind a
/// pipe, a list or a background job, so the exit code DevCraft records is that of the build or the tests.
/// </summary>
public sealed class ValidationCommandTextTests
{
    [Theory]
    [InlineData("(echo '3 tests failed'; exit 1) 2>&1 | tail -20")]
    [InlineData("npm test | tail -20")]
    [InlineData("npm test || true")]
    [InlineData("npm test; echo done")]
    [InlineData("npm test & echo done")]
    [InlineData("npm test\necho done")]
    [InlineData("npm test `true`")]
    [InlineData("dotnet test | Select-Object -Last 20")]
    public void ACommandThatCanHideItsExitCodeIsRefused(string command) =>
        Assert.Contains("exit code", ValidationCommandText.Refusal(command));

    [Theory]
    [InlineData("dotnet test --configuration Release")]
    [InlineData("npm ci && npm test")]
    [InlineData("cd src && make test 2>&1")]
    [InlineData("./gradlew build > build.log 2>&1")]
    [InlineData("& 'C:\\Program Files\\dotnet\\dotnet.exe' test")]
    [InlineData("cmd /c \"echo hello&& exit 3\"")]
    public void APlainCommandIsAccepted(string command) => Assert.Null(ValidationCommandText.Refusal(command));
}
