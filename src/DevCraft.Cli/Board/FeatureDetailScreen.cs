using DevCraft.Cli.Assist;
using DevCraft.Cli.Menus;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Board;

/// <summary>
/// A Feature's details and what the UI's detail page can do (Beta 12 TASK-023, TASK-024, TASK-026, R2.4 to R2.7):
/// view and edit documents, add a comment with images, export to Markdown, AI Assist and the card actions. The
/// Work Item Dossier, workflow fields and attachments are read-only. The Feature is fetched again on every pass.
/// </summary>
public sealed class FeatureDetailScreen(CliSession session, FeatureTools tools)
{
    public const string ViewDocument = "View a document";
    public const string EditDocument = "Edit a document";
    public const string AddComment = "Add comment";
    public const string Export = "Export to Markdown";
    public const string FeatureActions = "Feature actions";
    public const string Refresh = "Refresh";
    public const string Back = "Back";
    public const string Discarded = "Discarded; nothing was saved.";

    public static readonly IReadOnlyList<string> Choices =
        [ViewDocument, EditDocument, AddComment, Export, AssistAction.Label, FeatureActions, Refresh, Back];

    public void Run(Guid featureId)
    {
        while (true)
        {
            ApiResult<FeatureDetailResponse> detail = session.Call(ct => session.Client.GetFeatureAsync(featureId, ct));
            if (!detail.IsSuccess || detail.Value is null)
            {
                session.Report(detail);
                return;
            }

            FeatureDetailResponse feature = detail.Value;
            session.Console.WriteStatus(FeatureDetailView.Render(feature));
            string choice = session.Console.Select($"{feature.Card.Name} - what next?", Choices);
            switch (choice)
            {
                case Back:
                    return;
                case ViewDocument:
                    View(feature);
                    break;
                case EditDocument:
                    Edit(feature);
                    break;
                case AddComment:
                    new FeatureCommentComposer(session).Compose(feature.Card);
                    break;
                case Export:
                    new FeatureExporter(session).Export(feature.Card);
                    break;
                case AssistAction.Label:
                    new AssistAction(session).Run(AssistTargetType.Feature, feature.Card.Id);
                    break;
                case FeatureActions:
                    new CardMenu(session, tools).Run(feature.Card, includeDetails: false);
                    break;
            }
        }
    }

    private void View(FeatureDetailResponse feature)
    {
        List<(string Label, FeatureDocView Doc)> documents = feature.Docs
            .Where(d => d.Type != FileType.Attachment && !string.IsNullOrEmpty(d.Contents))
            .OrderBy(d => FeatureDocuments.Types.ToList().IndexOf(d.Type))
            .Select(d => (FeatureDocuments.Label(d.Type), d))
            .ToList();
        List<FeatureDocView> attachments = FeatureDetailView.Attachments(feature);
        for (int index = 0; index < attachments.Count; index++)
        {
            documents.Add(($"Attachment {index + 1}: {attachments[index].FileName ?? "Attachment"}", attachments[index]));
        }

        if (documents.Count == 0)
        {
            session.Console.WriteStatus("This Feature has no documents yet.");
            return;
        }

        string choice = session.Console.Select("View which document?", [.. documents.Select(d => d.Label), Back]);
        if (choice == Back)
        {
            return;
        }

        FeatureDocView doc = documents.First(d => d.Label == choice).Doc;
        string note = doc.Type == FileType.Attachment
            ? "Attached from the DevCraft 1.x feature folder. Read-only."
            : doc.Type == FileType.WorkItemDossier ? "Copied from the Work Item. Read-only." : "";
        session.Console.WriteStatus($"{choice}{(note.Length > 0 ? $" ({note})" : "")}\n\n{doc.Contents}");
        session.Console.WaitForEnter("Press Enter to return to the Feature");
    }

    /// <summary>Edits one of the editable document types; Save sends PUT, cancel discards (TASK-024).</summary>
    private void Edit(FeatureDetailResponse feature)
    {
        List<string> labels = FeatureDocuments.Editable.Select(FeatureDocuments.Label).ToList();
        string choice = session.Console.Select("Edit which document?", [.. labels, Back]);
        if (choice == Back)
        {
            return;
        }

        FileType type = FeatureDocuments.Editable[labels.IndexOf(choice)];
        string current = feature.Docs.FirstOrDefault(d => d.Type == type)?.Contents ?? "";
        TextEditResult edit = session.Console.EditText(new TextEditOptions($"{choice} - {feature.Card.Name}", current));
        if (!edit.Saved)
        {
            session.Console.WriteStatus(Discarded);
            return;
        }

        ApiResult saved = session.Call(ct => session.Client.SaveFeatureDocAsync(feature.Card.Id, type, edit.Text, ct));
        session.Report(saved, $"{choice} saved.");
    }
}
