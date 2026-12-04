using DevCraft.Cli.Menus;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;

namespace DevCraft.Cli.Board;

/// <summary>Writes the Feature's Markdown export to a file the operator picks, by default <c>./&lt;feature-slug&gt;.md</c> (TASK-026).</summary>
public sealed class FeatureExporter(CliSession session)
{
    public const string Cancelled = "Export cancelled; nothing was written.";
    public const string EmptyExport = "The service returned an empty export; nothing was written.";

    public static string DefaultFileName(FeatureCard card) => $"{SlugGenerator.Create(card.Name)}.md";

    public string? Export(FeatureCard card)
    {
        string suggested = Path.Combine(session.LaunchDirectory, DefaultFileName(card));
        ValueEditResult answer = session.Console.EditValue($"Export {card.Name}", "File", suggested, required: true);
        string chosen = answer.Value.Trim().Trim('"', '\'');
        if (!answer.Saved || chosen.Length == 0)
        {
            session.Console.WriteStatus(Cancelled);
            return null;
        }

        string path = Path.GetFullPath(chosen, session.LaunchDirectory);
        if (File.Exists(path) && !session.Confirm($"{path} already exists. Replace it?"))
        {
            session.Console.WriteStatus(Cancelled);
            return null;
        }

        ApiResult<string> export = session.Call(ct => session.Client.ExportFeatureAsync(card.Id, ct));
        if (!export.IsSuccess)
        {
            session.Report(export);
            return null;
        }

        if (string.IsNullOrWhiteSpace(export.Value))
        {
            session.Console.WriteStatus(EmptyExport);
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
