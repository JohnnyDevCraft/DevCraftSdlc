namespace DevCraft.Cli;

public static class DevCraftMenuCommand
{
    public static Func<string, bool> CommandExists { get; set; } = CommandLocator.Exists;

    private const string ProjectManagement = "Project Management";
    private const string ProjectDiscovery = "Project discovery";
    private const string ProjectDesign = "Project design";
    private const string ProjectTheme = "Project theme";
    private const string ProjectSetup = "Project setup";
    private const string CreateProject = "Create Project";
    private const string ImportSpecKitConstitution = "Import SpecKit Constitution";
    private const string InferProjectDetails = "Infer Project Details";
    private const string Skills = "Skills";
    private const string Back = "Back";
    private const string Edit = "Edit";
    private const string Exit = "Exit";
    public static void Run(
        StartupContext context,
        IConsoleInteraction console,
        IDevCraftAiSessionLauncher launcher,
        IFeatureAiSessionLauncher featureLauncher, // unused since Beta 12 Package 2 (Features moved to the Board); goes with this legacy menu
        IRepositoryDocumentAgent? documentAgent = null,
        IGitRunner? gitRunner = null)
    {
        documentAgent ??= new TerminalRepositoryDocumentAgent();
        gitRunner ??= new ProcessGitRunner();

        // In the profile home the repository configuration path is the profile itself, so it is never read.
        bool profileHome = ProfileHome.Is(context);
        ProjectDevCraftConfiguration? projectConfiguration = profileHome
            ? ProfileHomeConfiguration()
            : ReadRepositoryConfiguration(context, console);

        if (projectConfiguration is null)
        {
            return;
        }

        string? notice = null;

        while (true)
        {
            projectConfiguration = profileHome
                ? projectConfiguration
                : ReadRepositoryConfiguration(context, console);

            if (projectConfiguration is null)
            {
                return;
            }

            console.ShowMenuShell();
            string title = notice is null
                ? "What do you want to work on?"
                : $"{notice}{Environment.NewLine}{Environment.NewLine}What do you want to work on?";
            notice = null;
            string selected = console.Select(
                title,
                profileHome
                    ? [Skills, Exit]
                    : [ProjectManagement, Skills, Exit]);

            switch (selected)
            {
                case Exit:
                    return;
                case ProjectManagement:
                    notice = RunProjectManagementMenu(context, console, launcher, documentAgent, projectConfiguration);
                    break;
                    break;
                case Skills:
                    notice = RunSkillsMenu(context, console, launcher, projectConfiguration);
                    break;
            }
        }
    }

    // The menu cannot run without the repository configuration, so say why instead of quietly exiting.
    private static ProjectDevCraftConfiguration? ReadRepositoryConfiguration(StartupContext context, IConsoleInteraction console)
    {
        try
        {
            ProjectDevCraftConfiguration? configuration = ProjectDevCraftConfigurationReader.Read(context.CurrentDirectory);

            if (configuration is null)
            {
                console.WriteStatus(".devcraft/configure.json is missing, so DevCraft stopped. Run devcraft again in this folder to restore it.");
            }

            return configuration;
        }
        catch (System.Text.Json.JsonException exception)
        {
            console.WriteStatus($".devcraft/configure.json is not valid JSON, so DevCraft stopped. Fix or delete the file, then run devcraft again. ({exception.Message})");
            return null;
        }
    }

    // Profile-wide actions launched from the profile home get this stand-in; it is never written anywhere.
    private static ProjectDevCraftConfiguration ProfileHomeConfiguration()
    {
        return new ProjectDevCraftConfiguration(
            string.Empty,
            null,
            "features.json",
            new ProjectProfile("DevCraft profile", "Profile-wide DevCraft work outside any project.", "Profile-wide DevCraft work outside any project."),
            []);
    }

    private static string? RunProjectManagementMenu(
        StartupContext context,
        IConsoleInteraction console,
        IDevCraftAiSessionLauncher launcher,
        IRepositoryDocumentAgent documentAgent,
        ProjectDevCraftConfiguration projectConfiguration)
    {
        console.ShowMenuShell();
        string selected = console.Select(
            ProjectManagement,
            [ProjectDiscovery, ProjectDesign, ProjectTheme, ProjectSetup, CreateProject, ImportSpecKitConstitution, InferProjectDetails, WorkingCopyCommand.RemoveWorkingCopy, Back]);

        return selected switch
        {
            Back => null,
            ProjectDiscovery => LaunchClient(
                () => launcher.Launch(
                    context,
                    projectConfiguration,
                    SelectHandoff(context, console),
                    "Work on project discovery. Use and maintain the repository DevCraft discovery artifact for this project.")),
            ProjectDesign => LaunchClient(
                () => launcher.Launch(
                    context,
                    projectConfiguration,
                    SelectHandoff(context, console),
                    "Work on project design and component design. Use and maintain the repository DevCraft design artifact for this project.")),
            ProjectTheme => LaunchClient(
                () => launcher.Launch(
                    context,
                    projectConfiguration,
                    SelectHandoff(context, console),
                    "Work on project theme. Use and maintain the repository DevCraft theme artifact for this project.")),
            ProjectSetup => LaunchClient(
                () => launcher.Launch(
                    context,
                    projectConfiguration,
                    SelectHandoff(context, console),
                    "Work on project setup. Use and maintain the repository DevCraft setup context for this project.")),
            CreateProject => RunCreateProject(context, console, launcher, projectConfiguration),
            ImportSpecKitConstitution => RepositoryDocumentCommand.ImportSpecKitConstitution(context, console, documentAgent),
            InferProjectDetails => RepositoryDocumentCommand.InferProjectDetails(context, console, documentAgent),
            WorkingCopyCommand.RemoveWorkingCopy => WorkingCopyCommand.Remove(context, console, projectConfiguration),
            _ => throw new InvalidOperationException($"Unsupported project management option: {selected}."),
        };
    }

    private static string? RunCreateProject(
        StartupContext context,
        IConsoleInteraction console,
        IDevCraftAiSessionLauncher launcher,
        ProjectDevCraftConfiguration projectConfiguration)
    {
        DevCraftProfileConfiguration profileConfiguration = ProfileConfigurationReader.Read(context.ProfileDirectory);

        if (profileConfiguration.ProjectTypes.Count == 0)
        {
            return "There are no project types in the catalog. Please add a project type and try again.";
        }

        console.ShowMenuShell();
        string selected = console.Select(
            "Select a project type",
            profileConfiguration.ProjectTypes.Select(ProjectTypeChoice).Append(Back).ToList());

        if (selected == Back)
        {
            return null;
        }

        ProfileCatalogDocument projectType = profileConfiguration.ProjectTypes.First(item => selected.EndsWith($"({item.Slug})", StringComparison.Ordinal));
        string projectTypePath = ProfilePath(context, projectType.Path);

        return LaunchClient(
            () => launcher.Launch(
                context,
                projectConfiguration,
                SelectHandoff(context, console),
                $"""
                Help the user create a project using the selected DevCraft project type.

                Selected project type:
                - Name: {projectType.Name}
                - Slug: {projectType.Slug}
                - Description: {projectType.Description}
                - Project type file: {projectTypePath}

                Read the selected project type Markdown file before making recommendations or creating project files.
                """));
    }

    private static string ProjectTypeChoice(ProfileCatalogDocument projectType)
    {
        return $"{projectType.Name} ({projectType.Slug})";
    }

    private static string? RunSkillsMenu(
        StartupContext context,
        IConsoleInteraction console,
        IDevCraftAiSessionLauncher launcher,
        ProjectDevCraftConfiguration projectConfiguration)
    {
        DevCraftProfileConfiguration profileConfiguration = ProfileConfigurationReader.Read(context.ProfileDirectory);

        if (profileConfiguration.Skills.Count == 0)
        {
            return "There are no skills in the catalog. Please add a skill and try again.";
        }

        console.ShowMenuShell();
        string selected = console.Select(
            "Select a skill",
            profileConfiguration.Skills.Select(SkillChoice).Append(Back).ToList());

        if (selected == Back)
        {
            return null;
        }

        ProfileCatalogDocument skill = profileConfiguration.Skills.First(item => selected.EndsWith($"({item.Slug})", StringComparison.Ordinal));
        string skillPath = ProfilePath(context, skill.Path);

        return LaunchClient(
            () => launcher.Launch(
                context,
                projectConfiguration,
                SelectHandoff(context, console),
                $"""
                Use the selected DevCraft skill with the user.

                Selected skill:
                - Name: {skill.Name}
                - Slug: {skill.Slug}
                - Description: {skill.Description}
                - Skill file: {skillPath}

                Read the selected skill file before acting. Start by telling the user you are ready to use the skill, then ask the user for the details required by that skill. Do not assume the missing inputs. Let the skill guide the conversation and any files you create or update.
                """));
    }

    private static string ProfilePath(StartupContext context, string relativePath)
    {
        // Catalog paths use forward slashes on every platform.
        return Path.Combine(context.ProfileDirectory, relativePath.Replace('/', Path.DirectorySeparatorChar));
    }

    private static string SkillChoice(ProfileCatalogDocument skill)
    {
        return $"{skill.Name} ({skill.Slug})";
    }

    private static AgentHandoff SelectHandoff(StartupContext context, IConsoleInteraction console)
    {
        return AgentHandoffPrompter.Resolve(console, () => SelectAiClient(context, console));
    }

    private static SupportedTerminalClient SelectAiClient(StartupContext context, IConsoleInteraction console)
    {
        IReadOnlyList<SupportedTerminalClient> clients = ProfileConfigurationReader
            .Read(context.ProfileDirectory)
            .SupportedClients
            .Where(IsSessionClientAvailable)
            .ToList();

        if (clients.Count == 0)
        {
            clients = SupportedTerminalClientCatalog
                .Create()
                .Where(IsSessionClientAvailable)
                .ToList();
        }

        if (clients.Count == 0)
        {
            throw new InvalidOperationException("No supported AI clients are installed or available on PATH.");
        }

        console.ShowMenuShell();
        string selected = console.Select("Which AI client should I use?", clients.Select(ClientChoice).ToList());

        return clients.First(client => selected.EndsWith($"({client.Slug})", StringComparison.Ordinal));
    }

    private static string ClientChoice(SupportedTerminalClient client)
    {
        return $"{client.Name} ({client.Slug})";
    }

    private static bool IsSessionClientAvailable(SupportedTerminalClient client)
    {
        return CommandExists(client.Session.BinaryPath);
    }

    private static string? LaunchClient(Action launch)
    {
        return LaunchClient(() =>
        {
            launch();

            return null;
        });
    }

    private static string? LaunchClient(Func<string?> launch)
    {
        try
        {
            return launch();
        }
        catch (AgentHandoffCancelledException exception)
        {
            return exception.Message;
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return $"Could not start the selected AI client: {exception.Message}";
        }
    }
}
