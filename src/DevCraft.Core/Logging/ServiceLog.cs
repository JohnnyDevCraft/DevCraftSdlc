using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using DevCraft.Core.Configuration;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.Logging;

/// <summary>What an agent launch did, recorded with its log entry (R6.2, R10.3).</summary>
public sealed record AgentLogDetails(
    string Shell,
    string Command,
    string? ResolvedPath,
    string WorkingDirectory,
    string? ChildPath,
    int? ExitCode,
    bool TimedOut,
    string Output,
    string? RunLog);

/// <summary>One line of the service log (R6.2). <see cref="End"/> is null for instant events.</summary>
public sealed record ServiceLogEntry(
    Guid Id,
    DateTime Start,
    DateTime? End,
    LogLevel Level,
    string Category,
    string Action,
    string Message,
    string? Exception = null,
    IReadOnlyDictionary<string, string>? RelatedIds = null,
    AgentLogDetails? Agent = null);

/// <summary>Writes service actions and agent calls to the service log (R6).</summary>
public interface IServiceActivityLog
{
    void Write(ServiceLogEntry entry);

    /// <summary>Starts an action; disposing the scope writes one entry with its start and end time.</summary>
    ActivityScope Begin(string category, string action, string message, IReadOnlyDictionary<string, string>? relatedIds = null);

    DateTime Now { get; }
}

public static class ServiceActivityLogExtensions
{
    public static void Log(this IServiceActivityLog log, LogLevel level, string category, string action, string message,
        Exception? exception = null, IReadOnlyDictionary<string, string>? relatedIds = null, AgentLogDetails? agent = null) =>
        log.Write(new ServiceLogEntry(Guid.NewGuid(), log.Now, null, level, category, action, message, exception?.ToString(), relatedIds, agent));
}

/// <summary>An action in progress. Ends as Information unless <see cref="Fail"/> or a level is given.</summary>
public sealed class ActivityScope : IDisposable
{
    private readonly IServiceActivityLog _log;
    private readonly DateTime _start;
    private readonly string _category;
    private readonly string _action;
    private readonly IReadOnlyDictionary<string, string>? _related;
    private string _message;
    private LogLevel _level = LogLevel.Information;
    private string? _exception;
    private bool _written;

    internal ActivityScope(IServiceActivityLog log, string category, string action, string message, IReadOnlyDictionary<string, string>? related)
    {
        _log = log;
        _start = log.Now;
        _category = category;
        _action = action;
        _message = message;
        _related = related;
    }

    public void Complete(string? message = null, LogLevel level = LogLevel.Information)
    {
        _message = message ?? _message;
        _level = level;
    }

    public void Fail(Exception exception, string? message = null)
    {
        _level = LogLevel.Error;
        _exception = exception.ToString();
        _message = message ?? $"{_message} failed: {exception.Message}";
    }

    public void Dispose()
    {
        if (_written)
        {
            return;
        }

        _written = true;
        _log.Write(new ServiceLogEntry(Guid.NewGuid(), _start, _log.Now, _level, _category, _action, _message, _exception, _related));
    }
}

/// <summary>Creates scopes for other <see cref="IServiceActivityLog"/> implementations.</summary>
public static class ActivityScopes
{
    public static ActivityScope Create(IServiceActivityLog log, string category, string action, string message, IReadOnlyDictionary<string, string>? relatedIds = null) =>
        new(log, category, action, message, relatedIds);
}

/// <summary>Writes nothing; used where no service log is configured (tests, CLI).</summary>
public sealed class NullServiceActivityLog : IServiceActivityLog
{
    public static readonly NullServiceActivityLog Instance = new();

    public DateTime Now => DateTime.UtcNow;

    public void Write(ServiceLogEntry entry)
    {
    }

    public ActivityScope Begin(string category, string action, string message, IReadOnlyDictionary<string, string>? relatedIds = null) =>
        new(this, category, action, message, relatedIds);
}

internal static class ServiceLogJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public const string Prefix = "service-";
    public const string Extension = ".jsonl";

    /// <summary>The date of a <c>service-YYYY-MM-DD[-NNN].jsonl</c> file, or null for any other file.</summary>
    public static DateOnly? DateOf(string fileName)
    {
        if (!fileName.StartsWith(Prefix, StringComparison.Ordinal) || !fileName.EndsWith(Extension, StringComparison.Ordinal))
        {
            return null;
        }

        var stem = fileName[Prefix.Length..^Extension.Length];
        var datePart = stem.Length >= 10 ? stem[..10] : stem;
        return DateOnly.TryParseExact(datePart, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    }
}

/// <summary>
/// Appends JSON lines to <c>service-YYYY-MM-DD.jsonl</c> (UTC date) in the log folder, rolls to <c>-001</c>, <c>-002</c>…
/// at <see cref="LoggingSettings.MaxFileSizeMb"/>, drops entries below <see cref="LoggingSettings.MinimumLevel"/>,
/// deletes files older than <see cref="LoggingSettings.RetentionDays"/> and redacts secrets (R6, CL-011).
/// </summary>
public sealed class ServiceLogWriter : IServiceActivityLog, ILogSecretRegistry
{
    private readonly string _folder;
    private readonly Func<LoggingSettings> _settings;
    private readonly Func<DateTime> _now;
    private readonly Lock _gate = new();
    private readonly Lock _secretsGate = new();
    private readonly string[] _configuredSecrets;
    private readonly Queue<string> _registeredSecrets = new();
    private volatile string[] _secrets;
    private DateOnly _lastPurge;

    public ServiceLogWriter(string folder, Func<LoggingSettings> settings, Func<DateTime>? now = null, IEnumerable<string>? secrets = null)
    {
        _folder = folder;
        _settings = settings;
        _now = now ?? (() => DateTime.UtcNow);
        _configuredSecrets = (secrets ?? []).Where(s => !string.IsNullOrEmpty(s)).Distinct(StringComparer.Ordinal).ToArray();
        _secrets = _configuredSecrets;
    }

    public string Folder => _folder;

    /// <summary>
    /// How many runtime-registered secrets are kept (N7); the oldest is dropped first, so the list cannot grow with every
    /// refresh. Configured secrets (the API token) are always kept. 64 covers many days of Manager token rotations.
    /// </summary>
    public const int MaxRegisteredSecrets = 64;

    /// <summary>Masks <paramref name="secret"/> in every entry written from now on (R15); safe to call from any thread.</summary>
    public void Register(string secret)
    {
        if (string.IsNullOrEmpty(secret))
        {
            return;
        }

        lock (_secretsGate)
        {
            if (_secrets.Contains(secret, StringComparer.Ordinal))
            {
                return;
            }

            _registeredSecrets.Enqueue(secret);
            while (_registeredSecrets.Count > MaxRegisteredSecrets)
            {
                _registeredSecrets.Dequeue();
            }

            _secrets = [.. _configuredSecrets, .. _registeredSecrets];
        }
    }

    public DateTime Now => _now();

    public ActivityScope Begin(string category, string action, string message, IReadOnlyDictionary<string, string>? relatedIds = null) =>
        new(this, category, action, message, relatedIds);

    public void Write(ServiceLogEntry entry)
    {
        var settings = _settings();
        if (entry.Level < MinimumLevel(settings))
        {
            return;
        }

        var line = JsonSerializer.Serialize(Redact(entry), ServiceLogJson.Options);
        try
        {
            lock (_gate)
            {
                Directory.CreateDirectory(_folder);
                var today = DateOnly.FromDateTime(_now());
                if (today != _lastPurge)
                {
                    PurgeUnlocked(settings, today);
                    _lastPurge = today;
                }

                var path = CurrentFile(today, Math.Max(1, settings.MaxFileSizeMb) * 1024L * 1024L, Encoding.UTF8.GetByteCount(line) + 1);
                File.AppendAllText(path, line + "\n");
            }
        }
        catch (IOException)
        {
            // The log must never break the action it records.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Deletes log files older than the retention period.</summary>
    public void Purge()
    {
        lock (_gate)
        {
            PurgeUnlocked(_settings(), DateOnly.FromDateTime(_now()));
        }
    }

    private void PurgeUnlocked(LoggingSettings settings, DateOnly today)
    {
        if (!Directory.Exists(_folder))
        {
            return;
        }

        var oldest = today.AddDays(-Math.Max(1, settings.RetentionDays));
        foreach (var file in Directory.EnumerateFiles(_folder))
        {
            if (ServiceLogJson.DateOf(Path.GetFileName(file)) is { } date && date < oldest)
            {
                try
                {
                    File.Delete(file);
                }
                catch (IOException)
                {
                }
            }
        }
    }

    private string CurrentFile(DateOnly day, long maxBytes, int nextBytes)
    {
        var stem = $"{ServiceLogJson.Prefix}{day:yyyy-MM-dd}";
        string PathOf(int part) => Path.Combine(_folder, part == 0 ? stem + ServiceLogJson.Extension : $"{stem}-{part:000}{ServiceLogJson.Extension}");

        var last = 0;
        while (File.Exists(PathOf(last + 1)))
        {
            last++;
        }

        var current = PathOf(last);
        if (!File.Exists(current))
        {
            return current;
        }

        var length = new FileInfo(current).Length;
        return length == 0 || length + nextBytes <= maxBytes ? current : PathOf(last + 1);
    }

    public static LogLevel MinimumLevel(LoggingSettings settings) =>
        Enum.TryParse<LogLevel>(settings.MinimumLevel, ignoreCase: true, out var level) ? level : LogLevel.Debug;

    private ServiceLogEntry Redact(ServiceLogEntry entry)
    {
        var secrets = _secrets;
        return entry with
        {
            Message = ServiceLogRedactor.Redact(entry.Message, secrets),
            Exception = entry.Exception is null ? null : ServiceLogRedactor.Redact(entry.Exception, secrets),
            Agent = entry.Agent is null ? null : entry.Agent with
            {
                Command = ServiceLogRedactor.Redact(entry.Agent.Command, secrets),
                Output = ServiceLogRedactor.Redact(entry.Agent.Output, secrets),
            },
        };
    }
}

/// <summary>Masks secrets before anything is written to the service log (R6.7) and OAuth values (R15).</summary>
public static partial class ServiceLogRedactor
{
    private const string Mask = "***";

    public static string Redact(string text, IEnumerable<string> secrets)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        foreach (var secret in secrets)
        {
            if (!string.IsNullOrEmpty(secret))
            {
                text = text.Replace(secret, Mask, StringComparison.Ordinal);
            }
        }

        // Each pattern runs only when its key word is present: a vectorized search is far cheaper than a regex scan, and
        // Manager sync redacts every document on every scan (TEST-093 budget). Each check is a necessary condition for its
        // pattern, case-insensitive like the pattern, so the result is the same as running every pattern.
        if (Has(text, "authorization"))
        {
            text = AuthorizationPattern().Replace(text, m => m.Groups[1].Value + Mask);
        }

        if (Has(text, "bearer"))
        {
            text = BearerPattern().Replace(text, "Bearer " + Mask);
        }

        if (Has(text, "code=") || Has(text, "token=") || Has(text, "verifier=") || Has(text, "secret="))
        {
            text = OAuthFormPattern().Replace(text, m => m.Groups[1].Value + Mask);
        }

        if (Has(text, "token\"") || Has(text, "verifier\"") || Has(text, "secret\""))
        {
            text = OAuthJsonPattern().Replace(text, m => m.Groups[1].Value + Mask);
        }

        return Has(text, "password") || Has(text, "pwd")
            ? PasswordPattern().Replace(text, m => m.Groups[1].Value + Mask)
            : text;
    }

    private static bool Has(string text, string word) => text.Contains(word, StringComparison.OrdinalIgnoreCase);

    /// <summary>Query-string and form fields: <c>code=</c>, <c>access_token=</c>, <c>refresh_token=</c>, <c>code_verifier=</c>.</summary>
    [GeneratedRegex(@"(?i)(?<![A-Za-z0-9_])((?:code|access_token|refresh_token|id_token|code_verifier|client_secret)=)[^&\s""'<>]+")]
    private static partial Regex OAuthFormPattern();

    /// <summary>Token response bodies: <c>"access_token":"…"</c> and the like.</summary>
    [GeneratedRegex(@"(?i)(""(?:access_token|refresh_token|id_token|code_verifier|client_secret)""\s*:\s*"")[^""]*")]
    private static partial Regex OAuthJsonPattern();

    [GeneratedRegex(@"(?i)(authorization\s*[:=]\s*)[^\r\n""']+")]
    private static partial Regex AuthorizationPattern();

    [GeneratedRegex(@"(?i)bearer\s+(?!\*\*\*)[A-Za-z0-9._~+/=\-]{6,}")]
    private static partial Regex BearerPattern();

    [GeneratedRegex(@"(?i)((?:password|pwd)\s*=\s*)[^;""'\r\n]*")]
    private static partial Regex PasswordPattern();
}

public sealed class ServiceLogQuery
{
    /// <summary>A <c>yyyy-MM-dd</c> log date. With no date and no range, the newest date is read.</summary>
    public string? Date { get; init; }

    public DateTime? From { get; init; }
    public DateTime? To { get; init; }
    public LogLevel? Level { get; init; }

    /// <summary>Case-insensitive text found in the message, category, action, exception or agent block.</summary>
    public string? Contains { get; init; }

    /// <summary><c>start</c> (default), <c>end</c> or <c>level</c>.</summary>
    public string? Sort { get; init; }

    public bool Desc { get; init; } = true;
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 100;
}

public sealed record ServiceLogPage(int Total, int Page, int PageSize, IReadOnlyList<ServiceLogEntry> Items);

/// <summary>Reads the service log files for the API and the Settings viewer (R6.5, CL-011, CL-021).</summary>
public sealed class ServiceLogReader(string folder)
{
    public IReadOnlyList<string> Dates() =>
        Files().Select(f => f.Date).Distinct().OrderDescending().Select(d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToList();

    public ServiceLogPage Query(ServiceLogQuery query)
    {
        var pageSize = Math.Clamp(query.PageSize, 1, 500);
        var page = Math.Max(1, query.Page);
        var files = Files().ToList();
        IEnumerable<(string Path, DateOnly Date)> selected;
        if (!string.IsNullOrWhiteSpace(query.Date))
        {
            selected = DateOnly.TryParseExact(query.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                ? files.Where(f => f.Date == day)
                : [];
        }
        else if (query.From is not null || query.To is not null)
        {
            var from = query.From is { } f ? DateOnly.FromDateTime(f.ToUniversalTime()) : DateOnly.MinValue;
            var to = query.To is { } t ? DateOnly.FromDateTime(t.ToUniversalTime()) : DateOnly.MaxValue;
            selected = files.Where(x => x.Date >= from && x.Date <= to);
        }
        else
        {
            var newest = files.Count == 0 ? (DateOnly?)null : files.Max(x => x.Date);
            selected = files.Where(x => x.Date == newest);
        }

        var entries = selected.SelectMany(f => ReadFile(f.Path)).Where(e => Matches(e, query)).ToList();
        var sorted = Sort(entries, query.Sort, query.Desc).ToList();
        return new ServiceLogPage(sorted.Count, page, pageSize, sorted.Skip((page - 1) * pageSize).Take(pageSize).ToList());
    }

    private static bool Matches(ServiceLogEntry entry, ServiceLogQuery query)
    {
        if (query.From is { } from && entry.Start < from.ToUniversalTime())
        {
            return false;
        }

        if (query.To is { } to && entry.Start > to.ToUniversalTime())
        {
            return false;
        }

        if (query.Level is { } level && entry.Level != level)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(query.Contains))
        {
            return true;
        }

        var needle = query.Contains.Trim();
        return Has(entry.Message) || Has(entry.Category) || Has(entry.Action) || Has(entry.Exception)
               || (entry.Agent is { } agent && (Has(agent.Command) || Has(agent.Output) || Has(agent.ChildPath) || Has(agent.WorkingDirectory)))
               || (entry.RelatedIds?.Values.Any(Has) ?? false);

        bool Has(string? text) => text is not null && text.Contains(needle, StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<ServiceLogEntry> Sort(List<ServiceLogEntry> entries, string? sort, bool desc)
    {
        switch (sort?.Trim().ToLowerInvariant())
        {
            case "end":
                var withEnd = entries.Where(e => e.End is not null);
                var ordered = desc ? withEnd.OrderByDescending(e => e.End) : withEnd.OrderBy(e => e.End);
                return ordered.Concat(entries.Where(e => e.End is null).OrderByDescending(e => e.Start));
            case "level":
                return desc
                    ? entries.OrderByDescending(e => e.Level).ThenByDescending(e => e.Start)
                    : entries.OrderBy(e => e.Level).ThenByDescending(e => e.Start);
            default:
                return desc ? entries.OrderByDescending(e => e.Start) : entries.OrderBy(e => e.Start);
        }
    }

    private IEnumerable<(string Path, DateOnly Date)> Files()
    {
        if (!Directory.Exists(folder))
        {
            yield break;
        }

        foreach (var file in Directory.EnumerateFiles(folder))
        {
            if (ServiceLogJson.DateOf(Path.GetFileName(file)) is { } date)
            {
                yield return (file, date);
            }
        }
    }

    private static IEnumerable<ServiceLogEntry> ReadFile(string path)
    {
        string[] lines;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            lines = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        }
        catch (IOException)
        {
            yield break;
        }

        foreach (var line in lines)
        {
            ServiceLogEntry? entry;
            try
            {
                entry = JsonSerializer.Deserialize<ServiceLogEntry>(line, ServiceLogJson.Options);
            }
            catch (JsonException)
            {
                continue;
            }

            if (entry is not null)
            {
                yield return entry;
            }
        }
    }
}

/// <summary>Sends <see cref="ILogger"/> messages at Warning and above to the service log (TASK-011).</summary>
public sealed class ServiceLogLoggerProvider(IServiceActivityLog log) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new Logger(log, categoryName);

    public void Dispose()
    {
    }

    private sealed class Logger(IServiceActivityLog log, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            var shortCategory = category[(category.LastIndexOf('.') + 1)..];
            log.Log(logLevel, shortCategory, eventId.Name ?? "log", formatter(state, exception), exception);
        }
    }
}
