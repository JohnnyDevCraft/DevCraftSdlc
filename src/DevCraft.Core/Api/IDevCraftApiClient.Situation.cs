using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;
using DevCraft.Core.Migration;

namespace DevCraft.Core.Api;

/// <summary>Situational awareness: people, log entries, summaries, summarize and the Version 1 import (Beta 12 TASK-078).</summary>
public partial interface IDevCraftApiClient
{
    Task<ApiResult<List<Person>>> GetPeopleAsync(CancellationToken cancellationToken = default);

    Task<ApiResult<Person>> CreatePersonAsync(Person person, CancellationToken cancellationToken = default);

    Task<ApiResult<Person>> UpdatePersonAsync(Person person, CancellationToken cancellationToken = default);

    Task<ApiResult> DeletePersonAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ApiResult<List<SALogEntry>>> GetLogEntriesAsync(SituationQuery? query = null, CancellationToken cancellationToken = default);

    Task<ApiResult<SALogEntry>> CreateLogEntryAsync(SALogEntry entry, CancellationToken cancellationToken = default);

    Task<ApiResult<SALogEntry>> UpdateLogEntryAsync(SALogEntry entry, CancellationToken cancellationToken = default);

    Task<ApiResult> DeleteLogEntryAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ApiResult<List<LogSummary>>> GetSummariesAsync(SituationQuery? query = null, CancellationToken cancellationToken = default);

    Task<ApiResult<LogSummary>> GetSummaryAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>PUT sends contents and the stored summary type; the service replaces both, so the type goes back unchanged.</summary>
    Task<ApiResult<LogSummary>> UpdateSummaryAsync(LogSummary summary, CancellationToken cancellationToken = default);

    Task<ApiResult<SummarizeResponse>> SummarizeAsync(SummaryType level, CancellationToken cancellationToken = default);

    Task<ApiResult<V1SituationReport>> ImportSituationV1Async(CancellationToken cancellationToken = default);

    Task<ApiResult<AgentInstructionsResponse>> GetAgentInstructionsAsync(CancellationToken cancellationToken = default);
}
