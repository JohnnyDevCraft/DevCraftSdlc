using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;
using DevCraft.Core.Migration;

namespace DevCraft.Core.Api;

public sealed partial class DevCraftApiClient
{
    public Task<ApiResult<List<Person>>> GetPeopleAsync(CancellationToken cancellationToken = default) =>
        GetAsync<List<Person>>("/api/people", cancellationToken);

    public Task<ApiResult<Person>> CreatePersonAsync(Person person, CancellationToken cancellationToken = default) =>
        SendAsync<Person>(HttpMethod.Post, "/api/people", person, cancellationToken);

    public Task<ApiResult<Person>> UpdatePersonAsync(Person person, CancellationToken cancellationToken = default) =>
        SendAsync<Person>(HttpMethod.Put, $"/api/people/{person.Id}", person, cancellationToken);

    public Task<ApiResult> DeletePersonAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendRawAsync(HttpMethod.Delete, $"/api/people/{id}", null, cancellationToken);

    public Task<ApiResult<List<SALogEntry>>> GetLogEntriesAsync(SituationQuery? query = null, CancellationToken cancellationToken = default) =>
        GetAsync<List<SALogEntry>>("/api/sa-log" + query?.ToQueryString(), cancellationToken);

    public Task<ApiResult<SALogEntry>> CreateLogEntryAsync(SALogEntry entry, CancellationToken cancellationToken = default) =>
        SendAsync<SALogEntry>(HttpMethod.Post, "/api/sa-log", entry, cancellationToken);

    public Task<ApiResult<SALogEntry>> UpdateLogEntryAsync(SALogEntry entry, CancellationToken cancellationToken = default) =>
        SendAsync<SALogEntry>(HttpMethod.Put, $"/api/sa-log/{entry.Id}", entry, cancellationToken);

    public Task<ApiResult> DeleteLogEntryAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendRawAsync(HttpMethod.Delete, $"/api/sa-log/{id}", null, cancellationToken);

    public Task<ApiResult<List<LogSummary>>> GetSummariesAsync(SituationQuery? query = null, CancellationToken cancellationToken = default) =>
        GetAsync<List<LogSummary>>("/api/summaries" + query?.ToQueryString(), cancellationToken);

    public Task<ApiResult<LogSummary>> GetSummaryAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<LogSummary>($"/api/summaries/{id}", cancellationToken);

    public Task<ApiResult<LogSummary>> UpdateSummaryAsync(LogSummary summary, CancellationToken cancellationToken = default) =>
        SendAsync<LogSummary>(HttpMethod.Put, $"/api/summaries/{summary.Id}",
            new { contents = summary.Contents, summaryType = summary.SummaryType }, cancellationToken);

    public Task<ApiResult<SummarizeResponse>> SummarizeAsync(SummaryType level, CancellationToken cancellationToken = default) =>
        SendAsync<SummarizeResponse>(HttpMethod.Post, "/api/situation/summarize", new SummarizeRequest(level.ToString()), cancellationToken);

    public Task<ApiResult<V1SituationReport>> ImportSituationV1Async(CancellationToken cancellationToken = default) =>
        SendAsync<V1SituationReport>(HttpMethod.Post, "/api/situation/import-v1", null, cancellationToken);

    public Task<ApiResult<AgentInstructionsResponse>> GetAgentInstructionsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<AgentInstructionsResponse>("/api/agent-instructions", cancellationToken);
}
