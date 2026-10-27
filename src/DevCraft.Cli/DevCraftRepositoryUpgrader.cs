namespace DevCraft.Cli;

// Upgrades an older repository install. The soul's default agent only reads the legacy feature folders and
// describes them; DevCraft copies each one into a GUID folder, verifies it, indexes it, and then removes the old folder.
public sealed class DevCraftRepositoryUpgrader
{
    private readonly IRepositoryDocumentAgent agent;
    private readonly IGitRunner git;

    public DevCraftRepositoryUpgrader(IRepositoryDocumentAgent agent, IGitRunner git)
    {
        this.agent = agent;
        this.git = git;
    }

    public DevCraftRepositoryUpgradeResult Upgrade(DevCraftRepositoryUpgradeRequest request, IConsoleInteraction console)
    {
        StartupContext context = request.Context;
        IReadOnlyList<string> legacyFolders = LegacyFeatureFolders.Find(context.CurrentDirectory, IndexedFeatures(request));

        if (legacyFolders.Count == 0)
        {
            return DevCraftRepositoryUpgradeResult.Succeeded("No legacy feature folders to migrate.");
        }

        UpgradeAgentResponse? response;

        try
        {
            SupportedTerminalClient client = DefaultTerminalClient.Resolve(context);
            string prompt = DevCraftRepositoryUpgradePromptBuilder.Build(request, legacyFolders);
            string output = console.RunStatus(
                $"Reading {legacyFolders.Count} legacy feature {(legacyFolders.Count == 1 ? "folder" : "folders")} with {client.Name}...",
                () => agent.Run(context, client, prompt));
            response = UpgradeAgentResponseParser.Parse(output);
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return DevCraftRepositoryUpgradeResult.Failed($"Upgrade agent failed: {exception.Message}");
        }

        if (response is null)
        {
            return DevCraftRepositoryUpgradeResult.Failed("Upgrade agent did not return valid JSON.");
        }

        if (!response.Success)
        {
            return DevCraftRepositoryUpgradeResult.Failed(
                response.Summary.Length > 0 ? response.Summary : "Upgrade agent reported that it could not describe the legacy features.");
        }

        FeatureIndex index;

        try
        {
            index = FeatureIndex.Load(context, request.ProjectConfiguration, git, console);
        }
        catch (ProjectsIndexBusyException exception)
        {
            return DevCraftRepositoryUpgradeResult.Failed(exception.Message);
        }

        return Migrate(context, index, legacyFolders, response, TargetStorage(request.EffectiveFeatureStorage));
    }

    private static DevCraftRepositoryUpgradeResult Migrate(
        StartupContext context,
        FeatureIndex index,
        IReadOnlyList<string> legacyFolders,
        UpgradeAgentResponse response,
        string targetStorage)
    {
        List<string> moved = [];
        List<string> skipped = [];

        foreach (string folder in legacyFolders)
        {
            LegacyFeatureDescription? description = response.Features.FirstOrDefault(
                feature => feature.LegacyFolder.Equals(folder, StringComparison.OrdinalIgnoreCase));

            if (description is null)
            {
                skipped.Add($"{folder} (the agent did not describe it)");
                continue;
            }

            DevCraftFeature feature = ToFeature(folder, description, targetStorage);
            string source = Path.Combine(context.CurrentDirectory, ".devcraft", "features", folder);
            FeatureMoveResult result = FeatureMover.Relocate(context, index, source, feature);
            index = result.Index;

            if (!result.Moved)
            {
                skipped.Add($"{folder} ({result.Error})");
                continue;
            }

            moved.Add(result.Error is null ? $"{folder} -> {feature.Name}" : $"{folder} -> {feature.Name} ({result.Error})");
        }

        string summary = response.Summary.Length > 0 ? response.Summary : "Legacy features described.";

        return skipped.Count == 0
            ? new DevCraftRepositoryUpgradeResult(true, $"Migrated {moved.Count} legacy feature {(moved.Count == 1 ? "folder" : "folders")}. {summary}", moved, skipped)
            : new DevCraftRepositoryUpgradeResult(false, $"Could not migrate {string.Join(", ", skipped)}. Run devcraft -force again to retry.", moved, skipped);
    }

    private static DevCraftFeature ToFeature(string folder, LegacyFeatureDescription description, string storage)
    {
        string name = description.Name ?? folder;

        return new DevCraftFeature(
            name,
            SlugGenerator.Create(name),
            description.ShortDescription ?? string.Empty,
            Guid.NewGuid().ToString(),
            storage,
            description.ExternalReference,
            description.Status ?? "Discovery",
            description.WorkItemId);
    }

    // Tracker storage keeps no local artifacts, so legacy folders stay in the repository.
    private static string TargetStorage(string effectiveStorage)
    {
        return FeatureStorageMode.IsLocal(effectiveStorage)
            ? effectiveStorage.ToLowerInvariant()
            : FeatureStorageMode.RepoCentral;
    }

    private static IEnumerable<DevCraftFeature> IndexedFeatures(DevCraftRepositoryUpgradeRequest request)
    {
        string key = request.ProjectConfiguration.ProjectKey;
        IEnumerable<DevCraftFeature> central = SystemCentralProjectsStore.Read(request.Context.ProfileDirectory).Projects
            .Where(project => project.ProjectKey.Equals(key, StringComparison.OrdinalIgnoreCase))
            .SelectMany(project => project.Features);

        return request.ProjectConfiguration.Features.Concat(central);
    }
}
