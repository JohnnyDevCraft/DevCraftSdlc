using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace DevCraft.Cli.Tests.Beta12.Release;

/// <summary>
/// The type and method names defined in the three test assemblies, read from their metadata so that the Core and
/// Service test assemblies need not be loaded into this test run.
/// </summary>
internal sealed class TestAssemblyCatalog
{
    private static readonly string[] Projects = ["DevCraft.Cli.Tests", "DevCraft.Core.Tests", "DevCraft.Service.Tests"];

    private readonly HashSet<string> types = new(StringComparer.Ordinal);
    private readonly HashSet<string> methods = new(StringComparer.Ordinal);

    private TestAssemblyCatalog()
    {
    }

    public static TestAssemblyCatalog Load()
    {
        string root = SourceTree.Root();
        string here = Path.GetDirectoryName(typeof(TestAssemblyCatalog).Assembly.Location)!;
        string outputSuffix = Path.GetRelativePath(Path.Combine(root, "tests", "DevCraft.Cli.Tests"), here);

        TestAssemblyCatalog catalog = new();
        foreach (string project in Projects)
        {
            string path = Path.Combine(root, "tests", project, outputSuffix, project + ".dll");
            Assert.True(File.Exists(path), $"Test assembly not built: {path}");
            catalog.Add(path);
        }

        return catalog;
    }

    /// <summary><c>Class</c> must name a type; <c>Class.Method</c> must name a method on a type of that name.</summary>
    public bool Contains(string name) => name.Contains('.') ? methods.Contains(name) : types.Contains(name);

    private void Add(string path)
    {
        using FileStream stream = File.OpenRead(path);
        using PEReader pe = new(stream);
        MetadataReader reader = pe.GetMetadataReader();
        foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
        {
            TypeDefinition type = reader.GetTypeDefinition(handle);
            string typeName = reader.GetString(type.Name);
            types.Add(typeName);
            foreach (MethodDefinitionHandle method in type.GetMethods())
            {
                methods.Add($"{typeName}.{reader.GetString(reader.GetMethodDefinition(method).Name)}");
            }
        }
    }
}
