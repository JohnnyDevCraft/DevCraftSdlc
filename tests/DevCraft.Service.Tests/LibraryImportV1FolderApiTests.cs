using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Library;

namespace DevCraft.Service.Tests;

/// <summary>TEST-044: <c>POST /api/library/import-v1</c> with an optional chosen folder (TASK-066, R6.4, R6.6, AN-28).</summary>
[Collection("Service")]
public class LibraryImportV1FolderApiTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public LibraryImportV1FolderApiTests(ServiceFactory factory)
    {
        _factory = factory;
        _factory.CreateClient().Dispose();
    }

    /// <summary>A <c>.devcraft</c> folder with one skill and one standard, names unique to this test.</summary>
    private (string Folder, string Skill, string Standard) Library(string? skillName = null, string skillContent = "# Folder skill")
    {
        var tag = Guid.NewGuid().ToString("N")[..6];
        var folder = Path.Combine(_factory.Root, "chosen-" + tag, ".devcraft");
        Directory.CreateDirectory(Path.Combine(folder, "skills"));
        Directory.CreateDirectory(Path.Combine(folder, "standards"));
        var skill = skillName ?? "Folder Skill " + tag;
        var standard = "Folder Standard " + tag;
        File.WriteAllText(Path.Combine(folder, "skills", "skill.md"), skillContent);
        File.WriteAllText(Path.Combine(folder, "standards", "standard.md"), "# Folder standard");
        var catalog = new JsonObject
        {
            ["Skills"] = new JsonArray(new JsonObject { ["Slug"] = "folder-skill", ["Name"] = skill, ["Path"] = "skills/skill.md" }),
            ["Standards"] = new JsonArray(new JsonObject { ["Slug"] = "folder-standard", ["Name"] = standard, ["Path"] = "standards/standard.md" }),
        };
        File.WriteAllText(Path.Combine(folder, "configure.json"), catalog.ToJsonString());
        return (folder, skill, standard);
    }

    private async Task<(HttpStatusCode Status, JsonObject Body)> Import(object? body)
    {
        var client = _factory.Authorized();
        var response = body is null ? await client.PostAsync("/api/library/import-v1", null) : await client.PostAsJsonAsync("/api/library/import-v1", body);
        return (response.StatusCode, (await response.Content.ReadFromJsonAsync<JsonObject>())!);
    }

    [Fact]
    public async Task NoBodyKeepsDefaultBehavior()
    {
        var (status, body) = await Import(null);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(V1LibraryImporter.DefaultProfileFolder(), body["profileFolder"]!.GetValue<string>());
        Assert.Equal(BundledLibraryImport.Source, body["source"]!.GetValue<string>());
        Assert.Equal(0, body["failed"]!.GetValue<int>());
        Assert.True(_factory.WithDb(db => db.Skills.Any(s => s.Name == "Review" && s.Source == BundledLibraryImport.Source)));
    }

    [Fact]
    public async Task ChosenFolderImports()
    {
        var (folder, skill, standard) = Library();

        var (status, body) = await Import(new { folder });

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(2, body["added"]!.GetValue<int>());
        Assert.True(_factory.WithDb(db => db.Skills.Any(s => s.Name == skill && s.Content == "# Folder skill")));
        Assert.True(_factory.WithDb(db => db.Standards.Any(s => s.Name == standard)));
    }

    [Fact]
    public async Task ChosenFolderUsesOwnSourceAndDoesNotOverwriteBundled()
    {
        // "Review" is a bundled skill (the default profile); the chosen folder ships its own "Review".
        await Import(null);
        var (folder, _, _) = Library(skillName: "Review", skillContent: "# Someone else's review");

        var (status, body) = await Import(new { folder });

        Assert.Equal(HttpStatusCode.OK, status);
        var source = body["source"]!.GetValue<string>();
        Assert.NotEqual(BundledLibraryImport.Source, source);
        Assert.StartsWith(V1LibraryImporter.FolderSourcePrefix, source, StringComparison.Ordinal);
        Assert.EndsWith(".devcraft", source, StringComparison.Ordinal);
        var review = _factory.WithDb(db => db.Skills.Single(s => s.Name == "Review"));
        Assert.Equal(BundledLibraryImport.Source, review.Source);
        Assert.Equal("# Review skill", review.Content);
        var item = body["items"]!.AsArray().Single(i => i!["name"]!.GetValue<string>() == "Review")!;
        Assert.Equal("LocallyModified", item["outcome"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("relative/.devcraft", "absolute")]
    [InlineData("missing", "does not exist")]
    [InlineData("noconfig", "configure.json")]
    public async Task RelativeOrMissingOrNoConfigureJsonIs400(string kind, string reason)
    {
        var folder = kind switch
        {
            "missing" => Path.Combine(_factory.Root, "missing-" + Guid.NewGuid().ToString("N")),
            "noconfig" => Directory.CreateDirectory(Path.Combine(_factory.Root, "noconfig-" + Guid.NewGuid().ToString("N"))).FullName,
            _ => kind,
        };

        var (status, body) = await Import(new { folder });

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains(reason, body["error"]!.GetValue<string>(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task HomeFolderIsExpanded()
    {
        var (status, body) = await Import(new { folder = "~/devcraft-surely-missing-" + Guid.NewGuid().ToString("N") });

        Assert.Equal(HttpStatusCode.BadRequest, status);
        var error = body["error"]!.GetValue<string>();
        Assert.Contains("does not exist", error, StringComparison.Ordinal);
        Assert.DoesNotContain("~", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RepeatIsSafeAndReportsUnchanged()
    {
        var (folder, skill, _) = Library();

        await Import(new { folder });
        var (status, again) = await Import(new { folder });

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(0, again["added"]!.GetValue<int>());
        Assert.Equal(2, again["unchanged"]!.GetValue<int>());
        Assert.Equal(1, _factory.WithDb(db => db.Skills.Count(s => s.Name == skill)));
    }

    [Fact]
    public async Task ReturnsPerItemList()
    {
        var (folder, skill, standard) = Library();

        var (_, body) = await Import(new { folder });

        var items = body["items"]!.AsArray().Select(i => (Kind: i!["kind"]!.GetValue<string>(), Name: i["name"]!.GetValue<string>(), Outcome: i["outcome"]!.GetValue<string>())).ToList();
        Assert.Contains(("skills", skill, "Added"), items);
        Assert.Contains(("standards", standard, "Added"), items);
        Assert.NotNull(body["kinds"]);
        Assert.NotNull(body["errors"]);
    }

    [Fact]
    public async Task SymlinkOutsideFolderNotFollowed()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var (folder, skill, _) = Library();
        var outside = Path.Combine(_factory.Root, "outside-" + Guid.NewGuid().ToString("N")[..6] + ".md");
        File.WriteAllText(outside, "# Secret outside the folder");
        File.Delete(Path.Combine(folder, "skills", "skill.md"));
        File.CreateSymbolicLink(Path.Combine(folder, "skills", "skill.md"), outside);
        var outsideFolder = Directory.CreateDirectory(Path.Combine(_factory.Root, "outside-dir-" + Guid.NewGuid().ToString("N")[..6])).FullName;
        File.WriteAllText(Path.Combine(outsideFolder, "standard.md"), "# Secret standard");
        Directory.Delete(Path.Combine(folder, "standards"), recursive: true);
        Directory.CreateSymbolicLink(Path.Combine(folder, "standards"), outsideFolder);

        var (status, body) = await Import(new { folder });

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(0, body["added"]!.GetValue<int>());
        Assert.Equal(2, body["failed"]!.GetValue<int>());
        Assert.False(_factory.WithDb(db => db.Skills.Any(s => s.Name == skill)));
        Assert.False(_factory.WithDb(db => db.Skills.Any(s => s.Content.Contains("Secret")) || db.Standards.Any(s => s.Content.Contains("Secret"))));
    }

    [Fact]
    public async Task OnlyExpectedLibraryFoldersAreRead()
    {
        var (folder, _, _) = Library();
        Directory.CreateDirectory(Path.Combine(folder, "situation"));
        File.WriteAllText(Path.Combine(folder, "situation", "notes.md"), "# Private notes");
        var catalog = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "configure.json")))!.AsObject();
        catalog["Skills"]!.AsArray().Add(new JsonObject { ["Slug"] = "notes", ["Name"] = "Notes " + Guid.NewGuid().ToString("N")[..6], ["Path"] = "situation/notes.md" });
        File.WriteAllText(Path.Combine(folder, "configure.json"), catalog.ToJsonString());

        var (_, body) = await Import(new { folder });

        Assert.Equal(1, body["failed"]!.GetValue<int>());
        Assert.False(_factory.WithDb(db => db.Skills.Any(s => s.Content == "# Private notes")));
    }
}
