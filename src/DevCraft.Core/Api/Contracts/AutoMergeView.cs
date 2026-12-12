using DevCraft.Core.Domain;

namespace DevCraft.Core.Api.Contracts;

/// <summary>
/// A Feature's automatic merge as both clients show it (WI-145 R6): the status, the first reason, whether both switches are
/// on, and the sentence naming the switch that is off. The texts are shown unchanged.
/// </summary>
public sealed record AutoMergeView(AutoMergeStatus Status, string? Reason, bool On, string State);
