using System.Text;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Automation;

/// <summary>
/// Builds the default DevCraft prompt for each kind of run (AU-1, AU-3, AU-7, AU-9). Agents read the rest of their
/// context (documents, library, log) from the Local DevCraft API.
/// </summary>
public sealed class AgentPromptBuilder(AutomationOptions options)
{
    public const string PrCreationSkillName = "PR Creation";

    public string BuildStep(Feature feature, AgentBase agent, AgentRun run, string workingDirectory, string? prCreationSkill)
    {
        var text = Header(run, workingDirectory);
        text.AppendLine($"You are the DevCraft agent for the **{feature.Status}** step of a Feature.");
        Persona(text, agent);
        FeatureFacts(text, feature);
        text.AppendLine("## Your step").AppendLine();
        text.AppendLine(StepInstructions(feature.Status)).AppendLine();
        if (feature.Status == FeatureStatus.Implementation)
        {
            Implementation(text, feature, prCreationSkill);
        }

        Reporting(text, run, feature.Status == FeatureStatus.Implementation);
        return text.ToString();
    }

    public string BuildBlocked(Feature feature, AgentBase agent, AgentRun run, string workingDirectory)
    {
        var text = Header(run, workingDirectory);
        text.AppendLine("You are the DevCraft agent for **blocked** Features.");
        Persona(text, agent);
        FeatureFacts(text, feature);
        text.AppendLine("## Your step").AppendLine();
        text.AppendLine("""
            Read the Feature log (`GET /api/features/{id}/context`) and find why the Feature is blocked (the latest
            `Block` entry and the comments after it). If you can resolve the block yourself, do so, then call
            `POST /api/runs/{runId}/unblock` with a comment explaining what you did. If you cannot resolve it without the
            operator, call `POST /api/runs/{runId}/comment` with a short explanation of what the operator must do, and
            leave the Feature blocked.
            """).AppendLine();
        Endpoints(text, run);
        return text.ToString();
    }

    public string BuildReview(Feature feature, ReviewAgent agent, AgentRun run, string workingDirectory)
    {
        var text = Header(run, workingDirectory);
        text.AppendLine($"You are the DevCraft review agent **{agent.Name}**.");
        Persona(text, agent);
        FeatureFacts(text, feature);
        text.AppendLine("## Your step").AppendLine();
        text.AppendLine($"""
            Review pull request {feature.PullRequestUrl} for your purpose. Work in `{workingDirectory}`: if that folder is
            not on the pull request branch, run `gh pr checkout {feature.PullRequestUrl}` there first.
            Do not push, merge, approve or comment on GitHub. Record your review as one Markdown comment with
            `POST /api/runs/{run.Id}/comment` (findings with file and line, severity, and suggested fixes; say plainly
            if you found nothing). That call ends your run.
            """).AppendLine();
        Endpoints(text, run);
        return text.ToString();
    }

    public string BuildWorkInit(WorkItem workItem, AgentRun run, IEnumerable<Project> projects, string workingDirectory)
    {
        var text = Header(run, workingDirectory);
        text.AppendLine("You are the DevCraft **Work Init** agent (built in).").AppendLine();
        text.AppendLine($"Work Item: `{workItem.Id}` ({workItem.DisplayNumber}) - {workItem.Name}").AppendLine();
        text.AppendLine("Read it with `GET /api/workitems/{id}` (description, reproduction steps, acceptance criteria, dossier).").AppendLine();
        text.AppendLine("## Projects known to DevCraft").AppendLine();
        foreach (var project in projects)
        {
            text.AppendLine($"- `{project.Id}` {project.Name} ({project.RemoteRepoUrl}){(string.IsNullOrWhiteSpace(project.Description) ? "" : " - " + project.Description)}");
        }

        text.AppendLine().AppendLine("## Your step").AppendLine();
        text.AppendLine($$"""
            Decide which Projects this Work Item must change (written) and which it only needs to read. Create one
            Feature per written Project, each with a name, a one-paragraph description and an initial `spec` in Markdown
            (overview, goals, requirements, acceptance criteria). Then call:

            `POST /api/runs/{{run.Id}}/work-init` with JSON
            `{ "projects": [ { "projectId": "...", "writes": true } ], "features": [ { "projectId": "...", "name": "...", "description": "...", "spec": "..." } ] }`

            If the Work Item cannot be understood well enough, call `POST /api/runs/{{run.Id}}/fail` with
            `{ "reason": "..." }` instead. You must make exactly one of these calls.
            """).AppendLine();
        Endpoints(text, run);
        return text.ToString();
    }

    public string BuildImport(WorkItem workItem, AgentRun run, string skill, string reference, string workingDirectory)
    {
        var text = Header(run, workingDirectory);
        text.AppendLine($"You are the DevCraft **{workItem.System} import** agent (built in).").AppendLine();
        text.AppendLine($"Item reference given by the operator: `{reference}`").AppendLine();
        text.AppendLine("## Skill").AppendLine().AppendLine(skill).AppendLine();
        text.AppendLine("## Your step").AppendLine();
        text.AppendLine($$"""
            Using the skill and the tools in your shell, read the tracker item. Never change it. Then call
            `POST /api/runs/{{run.Id}}/import` with JSON
            `{ "externalId": "...", "externalUrl": "...", "title": "...", "description": "...", "acceptanceCriteria": "...", "reproSteps": "...", "dossier": "..." }`
            (Markdown values; omit what does not exist). If you cannot read the item, call `POST /api/runs/{{run.Id}}/fail`
            with `{ "reason": "..." }`.
            """).AppendLine();
        Endpoints(text, run);
        return text.ToString();
    }

    public static string StepInstructions(FeatureStatus status) => status switch
    {
        FeatureStatus.Discovery => "Understand the Feature: read the Work Item, its dossier and the Project documents. Write or improve the `Spec` document (overview, goals, non-goals, requirements, acceptance criteria, open questions).",
        FeatureStatus.Clarification => "Resolve the open questions in the `Spec` document. Answer what the documents and code answer; when only the operator can answer, block with the questions, each with options and a recommendation.",
        FeatureStatus.Research => "Research the current code, APIs and constraints the `Spec` depends on. Write the `Research` document with sources, findings, risks and the recommended direction.",
        FeatureStatus.Planning => "Write the `Tasks` document: phases, explicit tasks, and named red, green and refactor tests per phase.",
        FeatureStatus.Analysis => "Compare `Tasks` with `Spec` and `Research`. Write the `Analysis` document with each gap, inconsistency or risk and its resolution, and update `Spec` and `Tasks` to match. Block only for decisions that are the operator's.",
        FeatureStatus.Implementation => "Implement the `Tasks` with TDD (red test, green code, refactor). Record changes and red/green/refactor evidence in the `Results` document.",
        _ => "Do the work this status needs.",
    };

    private StringBuilder Header(AgentRun run, string workingDirectory)
    {
        var text = new StringBuilder();
        text.AppendLine("# DevCraft agent run").AppendLine();
        if (!string.IsNullOrWhiteSpace(options.Soul))
        {
            text.AppendLine("## Who you work for").AppendLine().AppendLine(options.Soul.Trim()).AppendLine();
        }

        text.AppendLine($"- Run ID: `{run.Id}`");
        text.AppendLine($"- Working directory: `{workingDirectory}`");
        text.AppendLine("- You run unattended with full access. Nobody is watching this session; talk to DevCraft only through its API.").AppendLine();
        return text;
    }

    private static void Persona(StringBuilder text, AgentBase agent)
    {
        if (!string.IsNullOrWhiteSpace(agent.PersonaPrompt))
        {
            text.AppendLine().AppendLine("## Persona").AppendLine().AppendLine(agent.PersonaPrompt.Trim());
        }

        text.AppendLine();
    }

    private static void FeatureFacts(StringBuilder text, Feature feature)
    {
        text.AppendLine("## Feature").AppendLine();
        text.AppendLine($"- Feature ID: `{feature.Id}`");
        text.AppendLine($"- Name: {feature.Name}");
        text.AppendLine($"- Work Item ID: `{feature.WorkItemId}`");
        text.AppendLine($"- Project ID: `{feature.ProjectId}`");
        if (!string.IsNullOrWhiteSpace(feature.Branch))
        {
            text.AppendLine($"- Branch: `{feature.Branch}`");
        }

        text.AppendLine();
        text.AppendLine("Start by reading `GET /api/features/{id}/context`: the Feature, its documents and log, the Work Item, the Project documents, the linked standards, architectures and governance, and your skills.").AppendLine();
    }

    private void Implementation(StringBuilder text, Feature feature, string? prCreationSkill)
    {
        text.AppendLine("### Branch and pull request").AppendLine();
        if (string.IsNullOrWhiteSpace(feature.Branch))
        {
            text.AppendLine("Create a new git branch for the Work Item before changing code.");
            if (!string.IsNullOrWhiteSpace(options.BranchTemplate))
            {
                text.AppendLine($"Name it with the branching strategy `{options.BranchTemplate}`.");
                foreach (var (name, value) in options.BranchVariables)
                {
                    text.AppendLine($"- `{{{name}}}` = `{value}`");
                }
            }
        }
        else
        {
            text.AppendLine($"Continue on the existing branch `{feature.Branch}`.");
        }

        var baseBranch = string.IsNullOrWhiteSpace(options.BaseBranch) ? "the repository's default branch" : $"`{options.BaseBranch}`";
        text.AppendLine($"Branch from {baseBranch}. Commit your work and push the branch to `origin`. Do not create the pull request yourself; DevCraft creates it.").AppendLine();
        if (!string.IsNullOrWhiteSpace(feature.PullRequestUrl))
        {
            text.AppendLine($"This Feature was returned from Approval. Its pull request is {feature.PullRequestUrl}. Read every comment in the Feature log since the last Implementation run (review agents' and the operator's) and fix what they raise.").AppendLine();
        }

        text.AppendLine("When you finish, report the pull request title and description with `POST /api/runs/{runId}/complete-implementation`:");
        text.AppendLine("`{ \"prTitle\": \"[WorkItemId] - Short Name For PR\", \"prDescription\": \"...\", \"branch\": \"...\" }`");
        text.AppendLine("Use the Work Item's `titleId` from the context for `[WorkItemId]`. The description describes the work completed, lists the files changed and why each changed, and links to the source ticket when the Work Item has one.").AppendLine();
        if (!string.IsNullOrWhiteSpace(prCreationSkill))
        {
            text.AppendLine($"### Skill: {PrCreationSkillName}").AppendLine().AppendLine(prCreationSkill.Trim()).AppendLine();
        }
    }

    private void Reporting(StringBuilder text, AgentRun run, bool implementation)
    {
        text.AppendLine("## Reporting").AppendLine();
        text.AppendLine(implementation
            ? "End with exactly one of: `complete-implementation`, or `block` when you need the operator."
            : "End with exactly one of: `POST /api/runs/{runId}/complete` with `{ \"comment\": \"...\" }` when the step is done (DevCraft then moves the Feature on), or `POST /api/runs/{runId}/block` with `{ \"comment\": \"...\" }` when only the operator can unblock you.");
        text.AppendLine("Save documents as you go with `PUT /api/features/{id}/docs/{type}` (types: Spec, Research, Tasks, Analysis, Issues, Results, Communication). If you exit without reporting, DevCraft blocks the Feature.").AppendLine();
        Endpoints(text, run);
    }

    private void Endpoints(StringBuilder text, AgentRun run)
    {
        text.AppendLine("## Local DevCraft API").AppendLine();
        text.AppendLine($"- Base URL: `{options.ApiBaseUrl}`");
        text.AppendLine($"- Every call needs the header `Authorization: Bearer {options.ApiToken}`.");
        text.AppendLine($"- Example: `curl -s -H \"Authorization: Bearer {options.ApiToken}\" {options.ApiBaseUrl}/api/runs/{run.Id}`");
        text.AppendLine($"- POST example: `curl -s -X POST -H \"Authorization: Bearer {options.ApiToken}\" -H \"Content-Type: application/json\" -d @body.json {options.ApiBaseUrl}/api/runs/{run.Id}/complete`");
        text.AppendLine($"- `{{runId}}` is `{run.Id}`.");
    }
}
