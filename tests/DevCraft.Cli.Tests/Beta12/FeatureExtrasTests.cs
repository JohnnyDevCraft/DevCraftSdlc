using System.Text.Json.Nodes;
using DevCraft.Cli.Assist;
using DevCraft.Cli.Board;
using DevCraft.Core.Configuration;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Beta 12 TEST-020: comment, image upload, export and AI Assist from the Feature detail (R2.7).</summary>
public sealed class FeatureExtrasTests : IDisposable
{
    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "devcraft-extras-" + Guid.NewGuid().ToString("N"))).FullName;
    private readonly DevCraft.Core.Api.Contracts.FeatureCard _card = BoardTestData.Card("Login Page: Fix?", FeatureStatus.Implementation);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private FakeApi Api() => new FakeApi()
        .On("GET", $"/api/features/{_card.Id}", BoardTestData.Detail(_card))
        .On("POST", $"/api/features/{_card.Id}/log", new { ok = true })
        .On("POST", $"/api/features/{_card.Id}/images", new { path = "images/x/shot.png", markdown = "![shot](images/x/shot.png)" })
        .On("GET", $"/api/features/{_card.Id}/export", "# Login Page: Fix?\n\nExported body\n");

    private void Run(FakeApi api, FakeConsoleInteraction console) =>
        new FeatureDetailScreen(CliSessions.Create(api, console, directory: _folder), FeatureToolsForTests.Create().Tools).Run(_card.Id);

    [Fact]
    public void CommentPosted()
    {
        var api = Api();
        var console = new FakeConsoleInteraction([], [FeatureDetailScreen.AddComment, FeatureCommentComposer.PostEntry, FeatureDetailScreen.Back]);
        console.EnqueueTextEdit("  Please add tests  ");

        Run(api, console);

        var body = JsonNode.Parse(api.Sent("POST", $"/api/features/{_card.Id}/log").Single().Body!)!;
        Assert.Equal("Please add tests", body["comment"]!.GetValue<string>());
        Assert.Contains("Log entry posted.", console.StatusMessages);
    }

    [Fact]
    public void ImageUploadAppendsMarkdown()
    {
        var image = Path.Combine(_folder, "shot.png");
        File.WriteAllBytes(image, [0x89, 0x50, 0x4E, 0x47]);
        var api = Api();
        var console = new FakeConsoleInteraction(
            [],
            [FeatureDetailScreen.AddComment, FeatureCommentComposer.AddImage, FeatureCommentComposer.PostEntry, FeatureDetailScreen.Back]);
        console.EnqueueTextEdit("See the screenshot");
        console.EnqueueValueEdit("shot.png");

        Run(api, console);

        var upload = api.Sent("POST", $"/api/features/{_card.Id}/images").Single();
        Assert.Contains("name=file", upload.Body);
        Assert.Contains("filename=shot.png", upload.Body);
        var body = JsonNode.Parse(api.Sent("POST", $"/api/features/{_card.Id}/log").Single().Body!)!;
        Assert.Equal("See the screenshot\n\n![shot](images/x/shot.png)", body["comment"]!.GetValue<string>());
        Assert.Empty(console.AskPrompts);
        Assert.Equal("", console.ValueEditInitialValues.Single());
    }

    [Fact]
    public void ImageUploadReportsUnreadableFile()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var image = Path.Combine(_folder, "locked.png");
        File.WriteAllBytes(image, [0x89, 0x50, 0x4E, 0x47]);
        File.SetUnixFileMode(image, UnixFileMode.None);
        var api = Api();
        var console = new FakeConsoleInteraction(
            [],
            [FeatureDetailScreen.AddComment, FeatureCommentComposer.AddImage, FeatureCommentComposer.Discard, FeatureDetailScreen.Back]);
        console.EnqueueTextEdit("Draft");
        console.EnqueueValueEdit("locked.png");

        Run(api, console);

        Assert.Empty(api.Sent("POST", $"/api/features/{_card.Id}/images"));
        Assert.Contains(console.StatusMessages, m => m.StartsWith($"Could not read {image}"));
    }

    [Fact]
    public void ImageUploadCancelled()
    {
        var api = Api();
        var console = new FakeConsoleInteraction(
            [],
            [FeatureDetailScreen.AddComment, FeatureCommentComposer.AddImage, FeatureCommentComposer.Discard, FeatureDetailScreen.Back]);
        console.EnqueueTextEdit("Draft");
        console.EnqueueValueEdit("shot.png", saved: false);

        Run(api, console);

        Assert.Empty(api.Sent("POST", $"/api/features/{_card.Id}/images"));
        Assert.Empty(console.AskPrompts);
    }

    [Theory]
    [InlineData("missing.png", "No file at")]
    [InlineData("notes.txt", "Only PNG, JPEG, GIF and WebP images are accepted.")]
    public void ImageUploadRejectsMissingFile(string file, string message)
    {
        File.WriteAllText(Path.Combine(_folder, "notes.txt"), "not an image");
        var api = Api();
        var console = new FakeConsoleInteraction(
            [],
            [FeatureDetailScreen.AddComment, FeatureCommentComposer.AddImage, FeatureCommentComposer.Discard, FeatureDetailScreen.Back]);
        console.EnqueueTextEdit("Draft");
        console.EnqueueValueEdit(file);

        Run(api, console);

        Assert.Empty(api.Sent("POST", $"/api/features/{_card.Id}/images"));
        Assert.Empty(api.Sent("POST", $"/api/features/{_card.Id}/log"));
        Assert.Contains(console.StatusMessages, m => m.Contains(message));
    }

    [Fact]
    public void ExportWritesFile()
    {
        var api = Api();
        var console = new FakeConsoleInteraction([], [FeatureDetailScreen.Export, FeatureDetailScreen.Export, FeatureDetailScreen.Back]);
        console.EnqueueValueEdit(Path.Combine(_folder, "login-page-fix.md"));
        console.EnqueueValueEdit("out/custom.md");

        Run(api, console);

        var defaultFile = Path.Combine(_folder, "login-page-fix.md");
        Assert.Equal("# Login Page: Fix?\n\nExported body\n", File.ReadAllText(defaultFile));
        Assert.True(File.Exists(Path.Combine(_folder, "out", "custom.md")));
        Assert.Equal(defaultFile, console.ValueEditInitialValues[0]);
        Assert.Empty(console.AskPrompts);
        Assert.Contains(console.StatusMessages, m => m.Contains($"to {defaultFile}"));
    }

    [Fact]
    public void ExportAsksBeforeOverwriting()
    {
        var target = Path.Combine(_folder, "login-page-fix.md");
        File.WriteAllText(target, "keep me");
        var api = Api();
        var console = new FakeConsoleInteraction([], [FeatureDetailScreen.Export, "No", FeatureDetailScreen.Back]);

        Run(api, console);

        Assert.Equal("keep me", File.ReadAllText(target));
        Assert.Contains(console.SelectTitles, t => t == $"{target} already exists. Replace it?");
        Assert.Contains(FeatureExporter.Cancelled, console.StatusMessages);
    }

    [Fact]
    public void ExportOverwritesWhenConfirmed()
    {
        var target = Path.Combine(_folder, "login-page-fix.md");
        File.WriteAllText(target, "old");
        var api = Api();
        var console = new FakeConsoleInteraction([], [FeatureDetailScreen.Export, "Yes", FeatureDetailScreen.Back]);

        Run(api, console);

        Assert.Equal("# Login Page: Fix?\n\nExported body\n", File.ReadAllText(target));
    }

    [Fact]
    public void ExportEmptyBodyReported()
    {
        var api = Api().On("GET", $"/api/features/{_card.Id}/export", "");
        var console = new FakeConsoleInteraction([], [FeatureDetailScreen.Export, FeatureDetailScreen.Back]);

        Run(api, console);

        Assert.False(File.Exists(Path.Combine(_folder, "login-page-fix.md")));
        Assert.Contains(FeatureExporter.EmptyExport, console.StatusMessages);
    }

    [Fact]
    public void ExportCancelled()
    {
        var api = Api();
        var console = new FakeConsoleInteraction([], [FeatureDetailScreen.Export, FeatureDetailScreen.Back]);
        console.EnqueueValueEdit(Path.Combine(_folder, "login-page-fix.md"), saved: false);

        Run(api, console);

        Assert.Empty(api.Sent("GET", $"/api/features/{_card.Id}/export"));
        Assert.False(File.Exists(Path.Combine(_folder, "login-page-fix.md")));
        Assert.Contains("Export cancelled; nothing was written.", console.StatusMessages);
    }

    [Fact]
    public void AssistSendsNamesAndValues()
    {
        var system = TestData.System("Claude Code", models: ["claude-opus-5-5"]);
        var api = Api()
            .On("GET", "/api/agent-systems", new[] { system })
            .On("GET", "/api/settings", new AppConfig())
            .On("POST", "/api/assist/launch", new { ok = true });
        var console = new FakeConsoleInteraction(["What is left?"], [AssistAction.Label, "Claude Code", "claude-opus-5-5", "high", FeatureDetailScreen.Back]);

        Run(api, console);

        var body = JsonNode.Parse(api.Sent("POST", "/api/assist/launch").Single().Body!)!;
        Assert.Equal("Feature", body["targetType"]!.GetValue<string>());
        Assert.Equal(_card.Id.ToString(), body["targetId"]!.GetValue<string>());
        Assert.Equal("Claude Code", body["agentSystem"]!.GetValue<string>());
        Assert.Equal("claude-opus-5-5", body["model"]!.GetValue<string>());
        Assert.Equal("high", body["thinkingLevel"]!.GetValue<string>());
        Assert.Equal("What is left?", body["question"]!.GetValue<string>());
    }
}
