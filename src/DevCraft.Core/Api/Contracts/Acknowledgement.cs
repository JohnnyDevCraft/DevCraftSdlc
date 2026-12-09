namespace DevCraft.Core.Api.Contracts;

/// <summary>One resource revision a run says it read in full (WI-132 R4.5).</summary>
public sealed record AcknowledgeItem(string ResourceId, string Revision);

/// <summary>Body of <c>POST /api/runs/{runId}/acknowledge</c>: at most 200 items per call.</summary>
public sealed record AcknowledgeRequest(IReadOnlyList<AcknowledgeItem>? Items);

/// <summary>
/// Why an item was not acknowledged: <c>bad_request</c> when it lacks a resourceId or revision, <c>not_in_feature</c>, or
/// <c>retrieve_first</c> with the URL to read it from.
/// </summary>
public sealed record AcknowledgeRejection(string? ResourceId, string? Revision, string Code, string Error, string? Url);

/// <summary>The outcome: accepted items are recorded even when others are rejected (the status is then 409).</summary>
public sealed record AcknowledgeResponse(IReadOnlyList<AcknowledgeItem> Acknowledged, IReadOnlyList<AcknowledgeRejection> Rejected);
