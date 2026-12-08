using System.Reflection;

namespace DevCraft.Cli.Tests.Versioning;

/// <summary>
/// The strict <c>Directory.Build.props</c> reader that every version test takes its expected value from. Fixtures use
/// made-up versions only, so these tests never name the real product version.
/// </summary>
public sealed class ProductVersionFileTests
{
    private static string WriteProps(TestDirectory directory, string body)
    {
        string path = Path.Combine(directory.Path, "Directory.Build.props");
        File.WriteAllText(path, body);
        return path;
    }

    private static string Props(string version) =>
        $"<Project>\n  <PropertyGroup>\n    <Version>{version}</Version>\n  </PropertyGroup>\n</Project>\n";

    [Fact]
    public void Read_ReturnsPrereleaseVersion()
    {
        using TestDirectory directory = new();

        string version = ProductVersionFile.Read(WriteProps(directory, Props("9.8.7-rc.1")));

        Assert.Equal("9.8.7-rc.1", version);
    }

    [Fact]
    public void Read_ReturnsStableVersion()
    {
        using TestDirectory directory = new();

        string version = ProductVersionFile.Read(WriteProps(directory, Props("1.2.3")));

        Assert.Equal("1.2.3", version);
    }

    [Fact]
    public void Read_TrimsSurroundingWhitespace()
    {
        using TestDirectory directory = new();

        string version = ProductVersionFile.Read(WriteProps(directory, Props("  4.5.6-beta.2 \n ")));

        Assert.Equal("4.5.6-beta.2", version);
    }

    [Fact]
    public void Read_FailsWhenFileMissing()
    {
        using TestDirectory directory = new();
        string path = Path.Combine(directory.Path, "Directory.Build.props");

        var error = Assert.Throws<InvalidOperationException>(() => ProductVersionFile.Read(path));

        Assert.Contains(path, error.Message);
        Assert.Contains("missing", error.Message);
    }

    [Fact]
    public void Read_FailsWhenVersionElementMissing()
    {
        using TestDirectory directory = new();
        string path = WriteProps(directory, "<Project>\n  <PropertyGroup>\n    <Nullable>enable</Nullable>\n  </PropertyGroup>\n</Project>\n");

        var error = Assert.Throws<InvalidOperationException>(() => ProductVersionFile.Read(path));

        Assert.Contains(path, error.Message);
        Assert.Contains("no <Version>", error.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Read_FailsWhenVersionEmpty(string value)
    {
        using TestDirectory directory = new();
        string path = WriteProps(directory, Props(value));

        var error = Assert.Throws<InvalidOperationException>(() => ProductVersionFile.Read(path));

        Assert.Contains(path, error.Message);
        Assert.Contains("empty", error.Message);
    }

    [Theory]
    [InlineData("<Project>\n  <PropertyGroup>\n    <Version>1.2.3</Version>\n  </PropertyGroup>\n  <PropertyGroup>\n    <Version>1.2.4</Version>\n  </PropertyGroup>\n</Project>\n")]
    [InlineData("<Project>\n  <PropertyGroup Condition=\"'$(Configuration)' == 'Debug'\">\n    <Version>1.2.3-dev</Version>\n  </PropertyGroup>\n  <PropertyGroup>\n    <Version>1.2.3</Version>\n  </PropertyGroup>\n</Project>\n")]
    public void Read_FailsWhenVersionDuplicated(string body)
    {
        using TestDirectory directory = new();
        string path = WriteProps(directory, body);

        var error = Assert.Throws<InvalidOperationException>(() => ProductVersionFile.Read(path));

        Assert.Contains(path, error.Message);
        Assert.Contains("exactly one <Version>", error.Message);
        Assert.Contains("found 2", error.Message);
    }

    [Theory]
    [InlineData("<Project>\n  <PropertyGroup Condition=\"'$(Configuration)' == 'Release'\">\n    <Version>1.2.3</Version>\n  </PropertyGroup>\n</Project>\n")]
    [InlineData("<Project>\n  <PropertyGroup>\n    <Version Condition=\"'$(Configuration)' == 'Release'\">1.2.3</Version>\n  </PropertyGroup>\n</Project>\n")]
    public void Read_FailsWhenVersionConditional(string body)
    {
        using TestDirectory directory = new();
        string path = WriteProps(directory, body);

        var error = Assert.Throws<InvalidOperationException>(() => ProductVersionFile.Read(path));

        Assert.Contains(path, error.Message);
        Assert.Contains("Condition", error.Message);
    }

    [Theory]
    [InlineData("2.0.x-beta")]
    [InlineData("2.0")]
    [InlineData("v2.0.0")]
    [InlineData("01.2.3")]
    [InlineData("1.2.3+abc")]
    [InlineData("1.2.3-")]
    [InlineData("1.2.3-beta.01")]
    public void Read_FailsWhenVersionInvalid(string value)
    {
        using TestDirectory directory = new();
        string path = WriteProps(directory, Props(value));

        var error = Assert.Throws<InvalidOperationException>(() => ProductVersionFile.Read(path));

        Assert.Contains(path, error.Message);
        Assert.Contains($"'{value}'", error.Message);
        Assert.Contains("not a valid SemVer version without build metadata", error.Message);
    }

    [Fact]
    public void Read_IgnoresVersionInsideXmlComment()
    {
        using TestDirectory directory = new();
        string path = WriteProps(directory, "<Project>\n  <!-- <Version>0.0.1</Version> -->\n  <PropertyGroup>\n    <Version>5.6.7</Version>\n  </PropertyGroup>\n</Project>\n");

        Assert.Equal("5.6.7", ProductVersionFile.Read(path));
    }

    [Fact]
    public void Read_ReturnsFixtureValueNotAssemblyVersion()
    {
        using TestDirectory directory = new();
        string assemblyVersion = typeof(ProductVersionFileTests).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;

        string version = ProductVersionFile.Read(WriteProps(directory, Props("7.7.7-guard.1")));

        Assert.Equal("7.7.7-guard.1", version);
        Assert.NotEqual(assemblyVersion, version);
    }

    [Fact]
    public void Read_RealPropsFileIsValid()
    {
        string path = ProductVersionFile.RepoPropsPath();

        string version = ProductVersionFile.Read(path);

        Assert.True(ProductVersionFile.IsValid(version), $"{path} declares '{version}', which is not valid.");
    }
}
