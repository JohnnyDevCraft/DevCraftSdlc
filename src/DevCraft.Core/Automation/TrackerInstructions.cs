using DevCraft.Core.Domain;

namespace DevCraft.Core.Automation;

/// <summary>
/// Built-in instructions for reading a tracker item, used when the library has no
/// <c>&lt;System&gt; WorkItem Dossier</c> skill. DevCraft stores no tracker credentials; agents use the operator's shell.
/// </summary>
public static class TrackerInstructions
{
    public static string For(WorkItemSystem system) => system switch
    {
        WorkItemSystem.ADO => "Use the Azure CLI (`az boards work-item show --id <id> --org https://dev.azure.com/<org> --expand all`). Without it, call the REST API with `curl` and the personal access token in `AZURE_DEVOPS_EXT_PAT`. Read the title, description, acceptance criteria, repro steps, state and links; never change the item.",
        WorkItemSystem.Jira => "Use `jira issue view <KEY> --raw` (jira-cli) or `acli`. Without them, call `GET https://<site>/rest/api/3/issue/<KEY>?expand=renderedFields` with `curl` and the environment variables `JIRA_EMAIL` and `JIRA_API_TOKEN`. Read the summary, description, acceptance criteria and steps to reproduce; never change the issue.",
        WorkItemSystem.Trello => "Call `GET https://api.trello.com/1/cards/<shortLink>?fields=all&checklists=all` with `curl` and the environment variables `TRELLO_KEY` and `TRELLO_TOKEN`. The card's short link is the code after `/c/` in its URL. Read the name, description and checklists; never change the card.",
        _ => "",
    };
}
