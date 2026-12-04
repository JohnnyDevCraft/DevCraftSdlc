using DevCraft.Core.Domain;

namespace DevCraft.Core.Api.Contracts;

public sealed record CardWorkItem(Guid Id, int Number, string Name, AutomationLevel AutomationLevel, string TitleId, string? ExternalUrl);
