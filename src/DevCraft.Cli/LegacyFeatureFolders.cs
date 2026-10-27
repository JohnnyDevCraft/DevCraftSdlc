namespace DevCraft.Cli;

// Repository feature folders from before GUID folder names that no index knows about yet.
public static class LegacyFeatureFolders
{
    public static IReadOnlyList<string> Find(string repositoryDirectory, IEnumerable<DevCraftFeature> indexedFeatures)
    {
        string featuresDirectory = Path.Combine(repositoryDirectory, ".devcraft", "features");

        if (!Directory.Exists(featuresDirectory))
        {
            return [];
        }

        HashSet<string> indexed = indexedFeatures
            .Select(feature => feature.FolderName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return Directory.EnumerateDirectories(featuresDirectory)
            .Select(Path.GetFileName)
            .OfType<string>()
            .Where(name => !name.StartsWith('.') && !Guid.TryParse(name, out _) && !indexed.Contains(name))
            .Order(StringComparer.Ordinal)
            .ToList();
    }
}
