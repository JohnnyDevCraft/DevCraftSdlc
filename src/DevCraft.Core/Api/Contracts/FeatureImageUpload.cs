namespace DevCraft.Core.Api.Contracts;

/// <summary><c>POST /api/features/{id}/images</c>: where the image was stored and the Markdown that shows it.</summary>
public sealed record FeatureImageUpload(string Path, string Markdown);
