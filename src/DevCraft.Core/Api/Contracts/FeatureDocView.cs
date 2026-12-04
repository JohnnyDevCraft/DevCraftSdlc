using DevCraft.Core.Domain;

namespace DevCraft.Core.Api.Contracts;

public sealed record FeatureDocView(Guid Id, FileType Type, string? FileName, string? Contents);
