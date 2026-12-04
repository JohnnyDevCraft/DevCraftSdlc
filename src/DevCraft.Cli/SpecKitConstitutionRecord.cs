using System.Security.Cryptography;

namespace DevCraft.Cli;

/// <summary>
/// Where a repository's SpecKit constitution lives and its MD5. The import records both in the Project's governance
/// (Beta 12 TASK-054), no longer in <c>.devcraft/README.md</c>.
/// </summary>
public static class SpecKitConstitutionRecord
{
    public const string RelativePath = ".specify/memory/constitution.md";

    public static string PathFor(string repositoryDirectory)
    {
        return Path.Combine(repositoryDirectory, ".specify", "memory", "constitution.md");
    }

    public static string ComputeMd5(string constitutionPath)
    {
        return Convert.ToHexStringLower(MD5.HashData(File.ReadAllBytes(constitutionPath)));
    }
}
