using DevCraft.Cli.Menus;
using DevCraft.Core.Api.Contracts;

namespace DevCraft.Cli.Library;

/// <summary>
/// Run Skill (TASK-064, R6.3): reads the skill from the service at launch, so an edit made in the UI a moment ago is the
/// text that runs, and starts an interactive agent with it in the current directory.
/// </summary>
public sealed class RunSkill(CliSession session, LibraryConversation conversation)
{
    public void Run(Guid skillId)
    {
        var skill = session.Call(ct => session.Client.GetLibraryItemAsync(LibraryKind.Skills, skillId, ct));
        if (!skill.IsSuccess)
        {
            session.Report(skill);
            return;
        }

        conversation.Run($"Which agent should run {skill.Value!.Name}?", Prompt(skill.Value), session.LaunchDirectory);
    }

    public static string Prompt(LibraryItemView skill) =>
        $"""
        Run the DevCraft skill "{skill.Name}" below with the operator, in this directory.

        {skill.Content}
        """;
}
