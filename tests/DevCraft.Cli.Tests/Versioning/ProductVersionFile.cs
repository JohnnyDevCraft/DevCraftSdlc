using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace DevCraft.Cli.Tests.Versioning;

/// <summary>
/// Reads the one authored product version from <c>Directory.Build.props</c>, the expected value for every version test.
/// It parses the XML itself instead of asking the built assemblies, so a test comparing the two can fail. Linked into
/// DevCraft.Service.Tests as well; internal because DevCraft.Cli.Tests references that project.
/// </summary>
internal static class ProductVersionFile
{
    // SemVer 2.0.0 core and prerelease, no build metadata, no leading zeros in numeric identifiers. Mirrored in
    // src/DevCraft.UI/scripts/sync-version.mjs.
    private static readonly Regex SemVer = new(
        @"^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(-(0|[1-9]\d*|\d*[A-Za-z-][0-9A-Za-z-]*)(\.(0|[1-9]\d*|\d*[A-Za-z-][0-9A-Za-z-]*))*)?$",
        RegexOptions.CultureInvariant);

    /// <summary>Returns the trimmed <c>&lt;Version&gt;</c> of the props file, or throws naming the file and the rule broken.</summary>
    public static string Read(string propsPath)
    {
        if (!File.Exists(propsPath))
        {
            throw Fail(propsPath, "the file is missing");
        }

        XDocument document = XDocument.Load(propsPath);
        XElement[] versions = document.Root is null
            ? []
            : document.Root.Elements().Where(e => e.Name.LocalName == "PropertyGroup")
                .SelectMany(group => group.Elements().Where(e => e.Name.LocalName == "Version"))
                .ToArray();

        if (versions.Length == 0)
        {
            throw Fail(propsPath, "no <Version> found under Project/PropertyGroup");
        }

        if (versions.Length > 1)
        {
            throw Fail(propsPath, $"exactly one <Version> expected, found {versions.Length}");
        }

        XElement version = versions[0];
        if (version.Attribute("Condition") is not null || version.Parent!.Attribute("Condition") is not null)
        {
            throw Fail(propsPath, "<Version> and its PropertyGroup must not have a Condition");
        }

        string value = version.Value.Trim();
        if (value.Length == 0)
        {
            throw Fail(propsPath, "<Version> is empty");
        }

        if (!IsValid(value))
        {
            throw Fail(propsPath, $"'{value}' is not a valid SemVer version without build metadata (X.Y.Z or X.Y.Z-prerelease)");
        }

        return value;
    }

    /// <summary>True when the value is X.Y.Z or X.Y.Z-prerelease (SemVer 2.0.0) with no build metadata.</summary>
    public static bool IsValid(string version) => SemVer.IsMatch(version);

    /// <summary>The repository's <c>Directory.Build.props</c>, found by walking up from the test output to <c>DevCraft.slnx</c>.</summary>
    public static string RepoPropsPath()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "DevCraft.slnx")))
        {
            directory = directory.Parent;
        }

        return directory is null
            ? throw new InvalidOperationException("Repository root (DevCraft.slnx) not found above " + AppContext.BaseDirectory)
            : Path.Combine(directory.FullName, "Directory.Build.props");
    }

    private static InvalidOperationException Fail(string propsPath, string rule) =>
        new($"Product version file {propsPath}: {rule}.");
}
