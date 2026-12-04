using DevCraft.Cli.Menus;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;

namespace DevCraft.Cli.Board;

/// <summary>Writes the Feature's Markdown export to a file the operator picks, by default <c>./&lt;feature-slug&gt;.md</c> (TASK-026).</summary>
public sealed class FeatureExporter(CliSession session)
{
    public static string DefaultFileName(FeatureCard card) => $"{SlugGenerator.Create(card.Name)}.md";

    public string? Export(FeatureCard card)
    {
        string answer = session.Console.Ask($"Export to which file? (Enter for ./{DefaultFileName(card)})").Trim().Trim('"', '\'');
        string path = Path.GetFullPath(answer.Length == 0 ? DefaultFileName(card) : answer, session.LaunchDirectory);

        ApiResult<string> export = session.Call(ct => session.Client.ExportFeatureAsync(card.Id, ct));
        if (!export.IsSuccess || export.Value is null)
        {
            session.Report(export);
            return null;
        }

        try
        {
            if (Path.GetDirectoryName(path) is { Length: > 0 } folder)
            {
                Directory.CreateDirectory(folder);
            }

            File.WriteAllText(path, export.Value);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            session.Console.WriteStatus($"Could not write {path}: {exception.Message}");
            return null;
        }

        session.Console.WriteStatus($"Exported {card.Name} to {path}.");
        return path;
    }
}
