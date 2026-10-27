namespace DevCraft.Cli;

// The upgrade agent only reads legacy feature folders and describes them. DevCraft does every write.
public static class DevCraftRepositoryUpgradePromptBuilder
{
    public static string Build(DevCraftRepositoryUpgradeRequest request, IReadOnlyList<string> legacyFolders)
    {
        string featuresDirectory = Path.Combine(request.Context.CurrentDirectory, ".devcraft", "features");
        string repositoryVersion = string.IsNullOrWhiteSpace(request.RepositoryVersion)
            ? "missing or invalid"
            : request.RepositoryVersion;
        string folders = string.Join(
            Environment.NewLine,
            legacyFolders.Select(folder => $"- {folder}: {Path.Combine(featuresDirectory, folder)}"));

        return $$"""
            You are helping DevCraft upgrade an existing repository installation from an older DevCraft version.

            This run is non-interactive and read-only. Do not ask the operator questions. Do not create, edit, move, or delete any file. DevCraft moves the folders and updates every index itself, using only the JSON you return.

            Versions:
            - Current DevCraft version: {{request.CurrentVersion}}
            - Repository DevCraft version: {{repositoryVersion}}

            Project: {{request.ProjectConfiguration.ProjectProfile.Name}}
            Repository: {{request.Context.CurrentDirectory}}

            These feature folders use the old naming scheme and are not in any DevCraft index yet:
            {{folders}}

            For each folder, read its artifacts (spec.md first, then tasks.md, results.md, and the others) and describe the feature:
            - legacyFolder: the folder name exactly as listed above.
            - name: the feature name in plain words, without the numeric prefix.
            - shortDescription: one sentence on what the feature does.
            - status: the feature's DevCraft state, one of Discovery | Clarification | Research | Planning | Analysis | Implementation | Complete. Use the state the artifacts record; if they do not say, use Complete when results.md shows the work finished, otherwise Discovery.
            - workItemId: the work item ID the artifacts mention, or null.
            - externalReference: the work item URL the artifacts mention, or null.

            Describe every listed folder. Do not invent work items. If you cannot read the folders at all, return success false with the reason in summary.

            Return only JSON with this shape:
            {
              "success": true,
              "summary": "what you found",
              "features": [
                {
                  "legacyFolder": "0001-ExampleFeature",
                  "name": "Example Feature",
                  "shortDescription": "One sentence.",
                  "status": "Complete",
                  "workItemId": null,
                  "externalReference": null
                }
              ]
            }
            """;
    }
}
