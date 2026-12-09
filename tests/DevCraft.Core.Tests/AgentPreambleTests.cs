using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Tests;

public class DevCraftAgentPreambleTests
{
    private const string Secret = "tok-1234567890abcdef1234567890abcdef";

    private static PreambleContext Context(string profile = "/home/me/.DevCraft") =>
        new(profile, "http://127.0.0.1:5517", "/home/me/.DevCraft/data/api-token");

    [Fact]
    public void Build_ContainsSoulPathApiUrlTokenFileAndApiReferencePath()
    {
        var text = DevCraftAgentPreamble.Build(Context());

        Assert.Contains(Path.Combine("/home/me/.DevCraft", "soul.md"), text);
        Assert.Contains("http://127.0.0.1:5517", text);
        Assert.Contains("TOKEN=$(cat '/home/me/.DevCraft/data/api-token')", text);
        Assert.Contains("Get-Content -Raw '/home/me/.DevCraft/data/api-token'", text);
        Assert.Contains(Path.Combine("/home/me/.DevCraft", "DevCraft-API.md"), text);
        Assert.Contains("approval", text, StringComparison.OrdinalIgnoreCase);
        Assert.True(text.IndexOf("soul.md", StringComparison.Ordinal) < text.IndexOf("api-token", StringComparison.Ordinal));
    }

    [Fact]
    public void Build_NeverContainsTokenValue()
    {
        Assert.DoesNotContain(Secret, DevCraftAgentPreamble.Build(Context()));
        Assert.DoesNotContain(Secret, DevCraftAgentPreamble.DesktopInstructions(Context()));
    }

    [Fact]
    public void AutomationPrompts_UseSharedApiSection_WithoutToken()
    {
        var options = new AutomationOptions { DataFolder = "/data", ApiToken = Secret, ProfileFolder = "/home/me/.DevCraft" };
        var run = new AgentRun { Kind = AgentRunKind.Summary };

        var prompt = new AgentPromptBuilder(options).BuildSummary(run, SummaryType.Weekly, null, []);

        Assert.Contains(DevCraftAgentPreamble.ApiAccess(options.Preamble), prompt);
        Assert.Contains(Path.Combine("/home/me/.DevCraft", "DevCraft-API.md"), prompt);
        Assert.DoesNotContain(Secret, prompt);
    }

    [Fact]
    public void DesktopInstructions_StartWithPreamble_AndKeepDormantRules()
    {
        var text = DevCraftAgentPreamble.DesktopInstructions(Context());

        Assert.StartsWith(DevCraftAgentPreamble.Build(Context()), text);
        Assert.Contains("Activate DevCraft", text);
        Assert.Contains(Path.Combine("/home/me/.DevCraft", "DevCraft.md"), text);
    }

    [Fact]
    public void DesktopInstructions_ExtraSection_GoesBetweenPreambleAndDormantRules()
    {
        var text = DevCraftAgentPreamble.DesktopInstructions(Context(), "Situational Awareness:\nfiles");

        Assert.True(text.IndexOf("api-token", StringComparison.Ordinal) < text.IndexOf("Situational Awareness:", StringComparison.Ordinal));
        Assert.True(text.IndexOf("Situational Awareness:", StringComparison.Ordinal) < text.IndexOf("Activate DevCraft", StringComparison.Ordinal));
        Assert.DoesNotContain("\n\n\n", text);
    }
}

public class ApiReferenceWriterTests
{
    private const string Secret = "tok-1234567890abcdef1234567890abcdef";

    private static readonly ApiEndpointInfo[] Endpoints =
    [
        new("GET", "/api/sa-log"),
        new("POST", "/api/sa-log"),
        new("GET", "/api/summaries"),
        new("GET", "/api/projects/{id:guid}"),
        new("POST", "/api/assist/launch"),
        new("GET", "/api/service-log"),
    ];

    private static string Render() => ApiReferenceWriter.Render("http://127.0.0.1:5517", "/data/api-token", Endpoints);

    [Fact]
    public void Write_ListsEveryMappedEndpoint()
    {
        var text = Render();

        foreach (var endpoint in Endpoints)
        {
            Assert.Contains($"`{endpoint.Method} {endpoint.Route}`", text);
        }
    }

    [Fact]
    public void Write_DocumentsSaLogSearchParameters()
    {
        var text = Render();

        Assert.Contains("contains=", text);
        Assert.Contains("from=", text);
        Assert.Contains("to=", text);
        Assert.Contains("/api/service-log", text);
        Assert.Contains("curl", text);
        Assert.Contains("approval", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Write_NeverContainsTokenValue()
    {
        Assert.DoesNotContain(Secret, Render());
        Assert.Contains("/data/api-token", Render());
    }

    [Fact]
    public void Write_UnchangedContent_DoesNotRewrite()
    {
        using var directory = new TestDirectory();

        Assert.True(ApiReferenceWriter.Write(directory.Path, Render()));
        var path = Path.Combine(directory.Path, ApiReferenceWriter.FileName);
        var stamp = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(path, stamp);

        Assert.False(ApiReferenceWriter.Write(directory.Path, Render()));
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(path));
        Assert.True(ApiReferenceWriter.Write(directory.Path, Render() + "\nchanged"));
    }

    [Fact]
    public void Write_UsesProfileFolder()
    {
        using var directory = new TestDirectory();
        var profile = Path.Combine(directory.Path, ".DevCraft");

        ApiReferenceWriter.Write(profile, Render());

        Assert.True(File.Exists(Path.Combine(profile, "DevCraft-API.md")));
    }
}

public class AssistContextBuilderTests
{
    public static TheoryData<AssistTargetType> Targets => new()
    {
        AssistTargetType.Project, AssistTargetType.Repo, AssistTargetType.WorkItem, AssistTargetType.Feature,
        AssistTargetType.Situation, AssistTargetType.LogEntry, AssistTargetType.Summary, AssistTargetType.Person,
    };

    private const string Body = "SECRET-BODY-TEXT that must never be inlined";

    private static (Data.DevCraftDbContext Db, Dictionary<AssistTargetType, Guid?> Ids) Seed(TestDirectory directory)
    {
        var db = directory.CreateContext();
        var project = new Project { Name = "API", Description = Body, RemoteRepoUrl = "https://github.com/acme/api" };
        var group = new RepoGroup { Name = "Main", Path = directory.File("group") };
        var repo = new Repo { Project = project, RepoGroup = group, FolderName = "api" };
        var workItem = new WorkItem { Name = "Login", Description = Body, Number = 42 };
        var feature = new Feature { Name = "Login feature", Description = Body, Project = project, WorkItem = workItem, Repo = repo };
        var entry = new SALogEntry { Contents = Body };
        var summary = new LogSummary { Contents = Body, SummaryType = SummaryType.Weekly };
        var person = new Person { FirstName = "Ada", LastName = "Lovelace", Relationship = Body };
        db.AddRange(project, group, repo, workItem, feature, entry, summary, person);
        db.SaveChanges();
        return (db, new()
        {
            [AssistTargetType.Project] = project.Id,
            [AssistTargetType.Repo] = repo.Id,
            [AssistTargetType.WorkItem] = workItem.Id,
            [AssistTargetType.Feature] = feature.Id,
            [AssistTargetType.Situation] = null,
            [AssistTargetType.LogEntry] = entry.Id,
            [AssistTargetType.Summary] = summary.Id,
            [AssistTargetType.Person] = person.Id,
        });
    }

    [Theory]
    [MemberData(nameof(Targets))]
    public void Target_ContainsIdsAndApiLinks_NoInlinedBodies(AssistTargetType type)
    {
        using var directory = new TestDirectory();
        var (db, ids) = Seed(directory);
        using var _ = db;

        var context = AssistContextBuilder.Build(db, type, ids[type], "http://127.0.0.1:5517", directory.File("profile"));

        Assert.NotNull(context);
        Assert.DoesNotContain("SECRET-BODY-TEXT", context.Text);
        Assert.Contains("http://127.0.0.1:5517/api/", context.Text);
        if (ids[type] is { } id)
        {
            Assert.Contains(id.ToString(), context.Text);
        }
        else
        {
            Assert.Contains("/api/sa-log?contains=", context.Text);
        }
    }

    [Fact]
    public void UnknownTarget_ReturnsNull()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();

        Assert.Null(AssistContextBuilder.Build(db, AssistTargetType.Project, Guid.NewGuid(), "http://x", directory.Path));
        Assert.Null(AssistContextBuilder.Build(db, AssistTargetType.Project, null, "http://x", directory.Path));
    }

    [Fact]
    public void Prompt_IsPreambleThenContextThenQuestion()
    {
        var prompt = AssistPrompt.Build("PREAMBLE", "CONTEXT", "Why \"this\"?\nŁódź ✓");

        Assert.True(prompt.IndexOf("PREAMBLE", StringComparison.Ordinal) < prompt.IndexOf("CONTEXT", StringComparison.Ordinal));
        Assert.True(prompt.IndexOf("CONTEXT", StringComparison.Ordinal) < prompt.IndexOf("Operator starting prompt:", StringComparison.Ordinal));
        Assert.EndsWith("Why \"this\"?\nŁódź ✓\n", prompt);
    }

    /// <summary>WI-132 TEST-188: assist sessions about a Feature or Work Item read it through the manifest.</summary>
    [Fact]
    public void AssistPromptsPointToManifest()
    {
        using var directory = new TestDirectory();
        var (db, ids) = Seed(directory);
        using var _ = db;

        foreach (var type in new[] { AssistTargetType.Feature, AssistTargetType.WorkItem })
        {
            var context = AssistContextBuilder.Build(db, type, ids[type], "http://127.0.0.1:5517", directory.File("profile"))!;

            Assert.Contains("/context", context.Text);
            Assert.Contains("manifest", context.Text);
            Assert.DoesNotContain("Context (documents, log", context.Text);
        }
    }
}

public class AssistWorkingDirectoryTests
{
    [Fact]
    public void Repo_UsesWorkingCopy()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var group = new RepoGroup { Name = "Main", Path = directory.File("group") };
        var repo = new Repo { Project = new Project { Name = "API" }, RepoGroup = group, FolderName = "api" };
        db.AddRange(group, repo);
        db.SaveChanges();
        Directory.CreateDirectory(Path.Combine(group.Path, "api"));

        var folder = AssistWorkingDirectory.Resolve(db, AssistTargetType.Repo, repo.Id, directory.File("data"), Guid.NewGuid());

        Assert.Equal(Path.Combine(group.Path, "api"), folder);
    }

    [Fact]
    public void WorkItem_UsesFeatureProjectsFirstWorkingCopy()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var group = new RepoGroup { Name = "Main", Path = directory.File("group") };
        var project = new Project { Name = "API" };
        var workItem = new WorkItem { Name = "Login" };
        db.AddRange(group, project, workItem,
            new Repo { Project = project, RepoGroup = group, FolderName = "gone" },
            new Repo { Project = project, RepoGroup = group, FolderName = "api" },
            new Feature { Name = "F", Project = project, WorkItem = workItem });
        db.SaveChanges();
        Directory.CreateDirectory(Path.Combine(group.Path, "api"));

        Assert.Equal(Path.Combine(group.Path, "api"), AssistWorkingDirectory.Resolve(db, AssistTargetType.WorkItem, workItem.Id, directory.File("data"), Guid.NewGuid()));
    }

    [Fact]
    public void NoLocalCopy_UsesScratchFolder()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var launch = Guid.NewGuid();

        var folder = AssistWorkingDirectory.Resolve(db, AssistTargetType.Situation, null, directory.File("data"), launch);

        Assert.Equal(Path.Combine(directory.File("data"), "work", "assist", launch.ToString("N")), folder);
    }
}
