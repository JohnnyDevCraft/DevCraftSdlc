using DevCraft.Cli.Projects;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>R4.11: the SpecKit Constitution section always ends the governance document.</summary>
public sealed class MarkdownSectionTests
{
    [Fact]
    public void UpsertLastMovesAnExistingSectionToTheEnd()
    {
        const string governance = "# Governance\n\n## SpecKit Constitution\n\n- Path: `old`\n\n## Releases\n\nTag after merge.";

        string updated = MarkdownSection.UpsertLast(governance, "SpecKit Constitution", "- Path: `new`");

        Assert.Equal("# Governance\n\n## Releases\n\nTag after merge.\n\n## SpecKit Constitution\n\n- Path: `new`", updated);
    }

    [Fact]
    public void UpsertLastAppendsWhenMissing()
    {
        Assert.Equal("Rules.\n\n## SpecKit Constitution\n\n- Path: `p`", MarkdownSection.UpsertLast("Rules.", "SpecKit Constitution", "- Path: `p`"));
    }

    [Fact]
    public void ConstitutionImportPutsTheSectionAtTheEndOfGovernance()
    {
        var current = new System.Text.Json.Nodes.JsonObject
        {
            ["governance"] = "# Governance\n\n## SpecKit Constitution\n\n- Path: `old`\n\n## Releases\n\nTag after merge.",
        };
        using var reply = System.Text.Json.JsonDocument.Parse("{}");

        var (values, _, _) = ProjectDocumentMapping.Map(reply.RootElement, current, [], "- Path: `new`");

        Assert.EndsWith("## SpecKit Constitution\n\n- Path: `new`", values["governance"]);
        Assert.Contains("## Releases", values["governance"]);
    }
}
