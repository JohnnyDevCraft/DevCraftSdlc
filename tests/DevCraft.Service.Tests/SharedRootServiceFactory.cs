namespace DevCraft.Service.Tests;

/// <summary>A service over a root another factory used before: starting it is a service restart on the same database.</summary>
public sealed class SharedRootServiceFactory(string root) : ServiceFactory(root, ownsRoot: false);
