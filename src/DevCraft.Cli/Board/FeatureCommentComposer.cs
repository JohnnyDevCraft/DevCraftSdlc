using DevCraft.Cli.Menus;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;

namespace DevCraft.Cli.Board;

/// <summary>
/// A new Feature log entry, as the UI's log entry form (Beta 12 TASK-026, R2.7): write it, add images from file paths
/// (the returned Markdown is appended to the draft), then post it. Comments reach the agent on its next run.
/// </summary>
public sealed class FeatureCommentComposer(CliSession session)
{
    public const string PostEntry = "Post entry";
    public const string AddImage = "Add Image";
    public const string EditEntry = "Edit entry";
    public const string Discard = "Discard";
    public const string ImagePathPrompt = "Image file path";

    public static readonly IReadOnlyList<string> ImageExtensions = [".png", ".jpg", ".jpeg", ".gif", ".webp"];

    /// <summary>Appends uploaded image Markdown to an entry, separated by a blank line (the UI's appendMarkdown).</summary>
    public static string AppendMarkdown(string text, string markdown)
    {
        string trimmed = text.TrimEnd();
        return trimmed.Length > 0 ? $"{trimmed}\n\n{markdown}" : markdown;
    }

    public bool Compose(FeatureCard card)
    {
        string draft = "";
        if (!Write(card, ref draft))
        {
            return false;
        }

        while (true)
        {
            string choice = session.Console.Select($"New log entry for {card.Name}:\n\n{draft}", [PostEntry, AddImage, EditEntry, Discard]);
            switch (choice)
            {
                case Discard:
                    session.Console.WriteStatus("Log entry discarded.");
                    return false;
                case EditEntry:
                    if (!Write(card, ref draft))
                    {
                        return false;
                    }

                    break;
                case AddImage:
                    if (Upload(card) is { } markdown)
                    {
                        draft = AppendMarkdown(draft, markdown);
                    }

                    break;
                case PostEntry:
                    if (draft.Trim().Length == 0)
                    {
                        session.Console.WriteStatus("Content is required.");
                        break;
                    }

                    ApiResult posted = session.Call(ct => session.Client.AddFeatureLogAsync(card.Id, draft.Trim(), ct));
                    session.Report(posted, "Log entry posted.");
                    if (posted.IsSuccess)
                    {
                        return true;
                    }

                    break;
            }
        }
    }

    /// <summary>Uploads an image from a path; returns its Markdown, or null when cancelled or the file is missing or not an image.</summary>
    public string? Upload(FeatureCard card)
    {
        ValueEditResult answer = session.Console.EditValue($"Add Image - {card.Name}", ImagePathPrompt, "");
        string path = answer.Value.Trim().Trim('"', '\'');
        if (!answer.Saved || path.Length == 0)
        {
            return null;
        }

        string full = Path.GetFullPath(path, session.LaunchDirectory);
        if (!File.Exists(full))
        {
            session.Console.WriteStatus($"No file at {full}; nothing was uploaded.");
            return null;
        }

        if (!ImageExtensions.Contains(Path.GetExtension(full).ToLowerInvariant()))
        {
            session.Console.WriteStatus("Only PNG, JPEG, GIF and WebP images are accepted.");
            return null;
        }

        ApiResult<FeatureImageUpload> uploaded = session.Call(ct => session.Client.UploadFeatureImageAsync(card.Id, full, ct));
        if (!uploaded.IsSuccess || uploaded.Value is null)
        {
            session.Report(uploaded);
            return null;
        }

        session.Console.WriteStatus($"Uploaded {Path.GetFileName(full)}.");
        return uploaded.Value.Markdown;
    }

    private bool Write(FeatureCard card, ref string draft)
    {
        TextEditResult edit = session.Console.EditText(new TextEditOptions($"New log entry - {card.Name}", draft));
        if (!edit.Saved)
        {
            session.Console.WriteStatus("Log entry discarded.");
            return false;
        }

        draft = edit.Text;
        return true;
    }
}
