using System.Globalization;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Tests;

/// <summary>
/// Seeds one row in most tables before a database is shaped as an older schema version, and snapshots every value so
/// an upgrade test can prove nothing was lost or changed.
/// </summary>
internal static class SchemaUpgradeSeed
{
    public static readonly DateTime Monday = new(2026, 11, 23, 9, 0, 0, DateTimeKind.Utc);

    /// <summary>Rows across work, situational awareness, people, agents and Trello tables. Returns the ids tests check.</summary>
    public static (Guid EntryId, Guid WeeklyId) Representative(DevCraftDbContext context)
    {
        var (project, _, feature) = Seed.Feature(context, FeatureStatus.Implementation, AutomationLevel.None);
        var group = new RepoGroup { Name = "repos", Path = "/repos", SortOrder = 1 };
        var repo = new Repo { Project = project, RepoGroup = group, FolderName = "api" };
        context.Repos.Add(repo);
        context.FeatureDocs.Add(new FeatureDoc { FeatureId = feature.Id, Type = FileType.Spec, Contents = "# Spec" });
        context.FeatureLogs.Add(new FeatureLog
        {
            FeatureId = feature.Id, Type = LogType.Comment, Status = FeatureStatus.Implementation, Content = "Looks good", LogDate = Monday,
        });
        var entry = new SALogEntry { Contents = "Met the platform team", LogDate = Monday };
        var weekly = new LogSummary { Contents = "Week one", SummaryType = SummaryType.Weekly, DateCreated = Monday };
        context.SALogEntries.Add(entry);
        context.LogSummaries.Add(weekly);
        context.People.Add(new Person { FirstName = "Ada", LastName = "Lovelace", Company = "Analytical" });
        context.AgentSystems.Add(new AgentSystem { Name = "Claude Code", Executable = "claude", Arguments = "-p" });
        context.TrelloWatchers.Add(new TrelloWatcher
        {
            BoardId = "B1", BoardName = "Board", IntakeListId = "L1", IntakeListName = "In", ImportedListId = "L2", ImportedListName = "Done",
        });
        context.SaveChanges();
        return (entry.Id, weekly.Id);
    }

    /// <summary>
    /// Every row of every table in <paramref name="shape"/> (from <see cref="SchemaShapes.Describe"/>), limited to the
    /// columns listed there, so a snapshot taken before an upgrade can be compared with one taken after it.
    /// </summary>
    public static SortedDictionary<string, string[]> Snapshot(DevCraftDbContext context, IReadOnlyDictionary<string, string> shape)
    {
        var connection = context.Database.GetDbConnection();
        var opened = connection.State != System.Data.ConnectionState.Open;
        if (opened)
        {
            connection.Open();
        }

        try
        {
            var result = new SortedDictionary<string, string[]>(StringComparer.Ordinal);
            foreach (var (table, columnList) in shape)
            {
                var columns = columnList.Split(',', StringSplitOptions.RemoveEmptyEntries);
                using var command = connection.CreateCommand();
                command.CommandText = $"SELECT {string.Join(", ", columns.Select(c => $"\"{c}\""))} FROM \"{table}\"";
                using var reader = command.ExecuteReader();
                var rows = new List<string>();
                while (reader.Read())
                {
                    rows.Add(string.Join("|", columns.Select((c, i) => $"{c}={Text(reader.GetValue(i))}")));
                }

                rows.Sort(StringComparer.Ordinal);
                result[table] = [.. rows];
            }

            return result;
        }
        finally
        {
            if (opened)
            {
                connection.Close();
            }
        }
    }

    private static string Text(object value) => value is DBNull ? "<null>" : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
}
