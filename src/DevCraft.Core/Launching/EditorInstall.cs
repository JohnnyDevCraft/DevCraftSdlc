namespace DevCraft.Core.Launching;

/// <summary>
/// One VS Code install (WI-143 R1.1, R1.2): a stable id (product plus install path), the name shown (with the folder
/// only when two installs share a product name), the install path (a macOS bundle or the executable) and the product.
/// </summary>
public sealed record EditorInstall(string Id, string Name, string Path, string Product);
