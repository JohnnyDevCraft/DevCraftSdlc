using DevCraft.Cli.Menus;
using DevCraft.Core.Api.Contracts;

namespace DevCraft.Cli.Agents;

/// <summary>Main menu > Agents: Agents, Review Agents and Agent Systems (Beta 12 TASK-058, R5.1).</summary>
public sealed class AgentsMenu : ICliSection
{
    public const string StepAgents = "Agents";
    public const string ReviewAgents = "Review Agents";
    public const string AgentSystems = "Agent Systems";
    public const string Back = "Back";

    public void Run(CliSession session)
    {
        while (true)
        {
            switch (session.Console.Select("Agents", [StepAgents, ReviewAgents, AgentSystems, Back]))
            {
                case StepAgents:
                    new AgentListScreen(session, AgentListKind.Step).Run();
                    break;
                case ReviewAgents:
                    new AgentListScreen(session, AgentListKind.Review).Run();
                    break;
                case AgentSystems:
                    new AgentSystemsScreen(session).Run();
                    break;
                default:
                    return;
            }
        }
    }
}
