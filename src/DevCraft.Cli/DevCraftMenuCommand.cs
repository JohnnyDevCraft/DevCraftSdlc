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
    private const string Features = "Features";
    private const string Skills = "Skills";
    private const string ConfigureDevCraft = "Configure DevCraft";
    private const string Back = "Back";
    private const string Edit = "Edit";
    private const string Exit = "Exit";
    private const string ListFeatures = "List features";
    private const string NewFeature = "Create new feature";
    private const string NewFeatureNameKey = "FeatureName";
    private const string EditSoul = "Edit Soul";
    private const string ImportSettings = "Import Settings";
    private const string ChangeFeatureStorage = "Change Repository-Level Feature Storage";
    private const string CreateSkill = "Create Skill";
    private const string CreateStandards = "Create Standards";
    private const string CreateArchitecture = "Create Architecture";
    private const string CreateProjectType = "Create Project Type";
    private const string ConfigureSupportedClients = "Configure Supported Clients";
    private const string AddDevCraftToDesktopAgent = "Add DevCraft To Desktop Agent";
    private const string ReturnToMenuPrompt = "Press Enter to return to the menu";
    public static void Run(
        StartupContext context,
        IConsoleInteraction console,
        IDevCraftAiSessionLauncher launcher,
        IFeatureAiSessionLauncher featureLauncher,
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
                    ? [Skills, ConfigureDevCraft, Exit]
                    : [ProjectManagement, Features, Skills, ConfigureDevCraft, Exit]);

            switch (selected)
            {
                case Exit:
                    return;
                case ProjectManagement:
                    notice = RunProjectManagementMenu(context, console, launcher, documentAgent, projectConfiguration);
                    break;
                case Features:
                    notice = LaunchClient(() => RunFeatureMenu(context, console, featureLauncher, gitRunner, documentAgent));
                    break;
                case Skills:
                    notice = RunSkillsMenu(context, console, launcher, projectConfiguration);
                    break;
                case ConfigureDevCraft:
                    notice = LaunchClient(() => RunConfigureDevCraft(context, console, launcher, projectConfiguration, gitRunner, profileHome));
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

    private static void RunConfigureDevCraft(
        StartupContext context,
        IConsoleInteraction console,
        IDevCraftAiSessionLauncher launcher,
        ProjectDevCraftConfiguration projectConfiguration,
        IGitRunner gitRunner,
        bool profileHome)
    {
        List<string> choices = [EditSoul, ImportSettings, ChangeFeatureStorage, ConfigureSupportedClients, GitToolingConfigurationCommand.ConfigureGitTooling, AddDevCraftToDesktopAgent, CreateSkill, CreateStandards, CreateArchitecture, CreateProjectType, Back];

        if (profileHome)
        {
            choices.Remove(ChangeFeatureStorage);
        }

        console.ShowMenuShell();
        string selected = console.Select("Configure DevCraft", choices);

        switch (selected)
        {
            case Back:
                return;
            case EditSoul:
                SoulEditCommand.Run(context, console);
                break;
            case ImportSettings:
                RunImportSettings(context, console, launcher, projectConfiguration);
                break;
            case ChangeFeatureStorage:
                FeatureStorageSelector.Change(context, console, projectConfiguration, gitRunner);
                break;
            case ConfigureSupportedClients:
                RunConfigureSupportedClients(context, console);
                break;
            case GitToolingConfigurationCommand.ConfigureGitTooling:
                GitToolingConfigurationCommand.Run(context, console, gitRunner);
                break;
            case AddDevCraftToDesktopAgent:
                ShowDesktopAgentInstructions(context, console);
                break;
            case CreateSkill:
                LaunchProfileCreationSkill(
                    context,
                    console,
                    launcher,
                    projectConfiguration,
                    "Create Skill",
                    "skills/Create-Skill.md",
                    "templates/skill-template.md",
                    "Design a new DevCraft skill with the user, write it to the profile skills folder, and update profile configure.json.");
                break;
            case CreateStandards:
                LaunchProfileCreationSkill(
                    context,
                    console,
                    launcher,
                    projectConfiguration,
                    "Create Standard",
                    "skills/Create-Standard.md",
                    "templates/standard-template.md",
                    "Design a new DevCraft standard with the user, write it to the profile standards folder, and update profile configure.json.");
                break;
            case CreateArchitecture:
                LaunchProfileCreationSkill(
                    context,
                    console,
                    launcher,
                    projectConfiguration,
                    "Create Architecture",
                    "skills/Create-Architecture.md",
                    "templates/architecture-template.md",
                    "Design a new DevCraft architecture with the user, write it to the profile architectures folder, and update profile configure.json.");
                break;
            case CreateProjectType:
                LaunchProfileCreationSkill(
                    context,
                    console,
                    launcher,
                    projectConfiguration,
                    "Create Project Type",
                    "skills/Create-Project-Type.md",
                    "templates/project-type-template.md",
                    "Design a new DevCraft project type with the user, write it to the profile project-types folder, and update profile configure.json.");
                break;
        }
    }

    private static void RunConfigureSupportedClients(StartupContext context, IConsoleInteraction console)
    {
        while (true)
        {
            DevCraftProfileConfiguration configuration = ProfileConfigurationReader.Read(context.ProfileDirectory);
            IReadOnlyList<SupportedTerminalClient> clients = configuration.SupportedClients;

            if (clients.Count == 0)
            {
                console.WriteStatus("There are no supported clients to configure.");
                return;
            }

            List<string> choices = clients.Select(ClientChoice).Append(Back).ToList();
            console.ShowMenuShell();
            string selected = console.Select("Configure Supported Clients", choices);

            if (selected == Back)
            {
                return;
            }

            SupportedTerminalClient client = clients.First(item => selected.EndsWith($"({item.Slug})", StringComparison.Ordinal));
            RunSupportedClientEditMenu(context, console, configuration, client);
        }
    }

    private static void RunSupportedClientEditMenu(
        StartupContext context,
        IConsoleInteraction console,
        DevCraftProfileConfiguration configuration,
        SupportedTerminalClient client)
    {
        console.ShowMenuShell();
        string selected = console.Select(ClientChoice(client), [Edit, Back]);

        if (selected == Back)
        {
            return;
        }

        FieldEditResult fields = console.EditFields(new FieldEditOptions(
            "Supported Client",
            [
                new FieldEditField("name", "Client name", client.Name, Required: true),
                new FieldEditField("slug", "Client slug", client.Slug, Required: true),
                new FieldEditField("scanBinary", "Scan binary path", client.Scan.BinaryPath, Required: true),
                new FieldEditField("sessionBinary", "Session binary path", client.Session.BinaryPath, Required: true),
            ]));
        TextEditResult description = console.EditText(new TextEditOptions("Client Description", client.Description));
        TextEditResult scanDescription = console.EditText(new TextEditOptions("Scan Operation Description", client.Scan.Description));
        TextEditResult scanArguments = console.EditText(new TextEditOptions("Scan Arguments", string.Join(Environment.NewLine, client.Scan.Arguments)));
        TextEditResult sessionDescription = console.EditText(new TextEditOptions("Session Operation Description", client.Session.Description));
        TextEditResult sessionArguments = console.EditText(new TextEditOptions("Session Arguments", string.Join(Environment.NewLine, client.Session.Arguments)));

        if (!fields.Saved || !description.Saved || !scanDescription.Saved || !scanArguments.Saved || !sessionDescription.Saved || !sessionArguments.Saved)
        {
            console.WriteStatus("Supported client was not changed.");
            return;
        }

        string name = FieldValue(fields, "name");
        string slug = FieldValue(fields, "slug");
        string scanBinary = FieldValue(fields, "scanBinary");
        string sessionBinary = FieldValue(fields, "sessionBinary");

        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(slug) || string.IsNullOrWhiteSpace(scanBinary) || string.IsNullOrWhiteSpace(sessionBinary))
        {
            console.WriteStatus("Supported client was not changed. Name, slug, scan binary, and session binary are required.");
            return;
        }

        SupportedTerminalClient updated = new(
            slug.Trim(),
            name.Trim(),
            description.Text.Trim(),
            new TerminalClientOperation(
                scanDescription.Text.Trim(),
                scanBinary.Trim(),
                ParseArgumentLines(scanArguments.Text)),
            new TerminalClientOperation(
                sessionDescription.Text.Trim(),
                sessionBinary.Trim(),
                ParseArgumentLines(sessionArguments.Text)));
        List<SupportedTerminalClient> clients = configuration.SupportedClients.ToList();
        int index = clients.FindIndex(item => item.Slug.Equals(client.Slug, StringComparison.OrdinalIgnoreCase));

        if (index >= 0)
        {
            clients[index] = updated;
        }
        else
        {
            clients.Add(updated);
        }

        DevCraftProfileConfigurationWriter.Write(context.ProfileDirectory, configuration with { SupportedClients = clients });
        console.WriteStatus("Supported client updated.");
    }

    private static IReadOnlyList<string> ParseArgumentLines(string value)
    {
        return value
            .Split(["\r\n", "\n"], StringSplitOptions.None)
            .Select(argument => argument.Trim())
            .Where(argument => argument.Length > 0)
            .ToList();
    }

    private static string FieldValue(FieldEditResult result, string key)
    {
        return result.Values.TryGetValue(key, out string? value)
            ? value.Trim()
            : string.Empty;
    }

    private static void ShowDesktopAgentInstructions(StartupContext context, IConsoleInteraction console)
    {
        console.WriteStatus("Copy and paste this text into your desktop agent's instructions:");
        console.WriteStatus(DesktopAgentInstructionsBuilder.Build(context.ProfileDirectory));
        console.WaitForEnter(ReturnToMenuPrompt);
    }

    private static void RunImportSettings(
        StartupContext context,
        IConsoleInteraction console,
        IDevCraftAiSessionLauncher launcher,
        ProjectDevCraftConfiguration projectConfiguration)
    {
        console.ShowMenuShell();
        string importPath = console.Ask("What folder do you want to import from?");
        string importSkillPath = Path.Combine(context.ProfileDirectory, "skills", "DevCraft-Import.md");

        launcher.Launch(
            context,
            projectConfiguration,
            SelectHandoff(context, console),
            $"""
            Import DevCraft settings from a local documentation repository into the profile-level DevCraft folder.

            Import source folder: {importPath}
            DevCraft Import skill: {importSkillPath}
            Profile DevCraft folder: {context.ProfileDirectory}
            Profile configure file: {Path.Combine(context.ProfileDirectory, "configure.json")}

            Read the DevCraft Import skill first. Then inspect the import source folder for these folders:
            - standards
            - architectures
            - project-types
            - skills

            Copy valid Markdown files into the matching profile-level DevCraft folders and update profile configure.json with every imported item.
            """);
    }

    private static void LaunchProfileCreationSkill(
        StartupContext context,
        IConsoleInteraction console,
        IDevCraftAiSessionLauncher launcher,
        ProjectDevCraftConfiguration projectConfiguration,
        string skillName,
        string skillRelativePath,
        string templateRelativePath,
        string task)
    {
        string skillPath = ProfilePath(context, skillRelativePath);
        string templatePath = ProfilePath(context, templateRelativePath);

        launcher.Launch(
            context,
            projectConfiguration,
            SelectHandoff(context, console),
            $"""
            Configure DevCraft: {skillName}.

            Task: {task}

            Skill file: {skillPath}
            Template file: {templatePath}
            Profile DevCraft folder: {context.ProfileDirectory}
            Profile configure file: {Path.Combine(context.ProfileDirectory, "configure.json")}
            Repository configure file: {ProjectDevCraftConfigurationStore.PathFor(context.CurrentDirectory)}
            Current repository: {context.CurrentDirectory}

            Read the three core DevCraft files, the skill file, and the template file before asking questions or writing files.

            Before creating the new item, ask the user where it should be created:
            - Current repository: create it in this repository as reusable library content for other people to use later.
            - Profile DevCraft folder: create it in the profile-level DevCraft folder and update the profile configure.json catalog immediately.

            If the user chooses the current repository, use the matching repository library folder for the item type and do not silently add it to the profile catalog.
            If the user chooses the profile DevCraft folder, write it to the matching profile folder and update profile configure.json with the new slug, name, description, and path.
            """);
    }

    private static string? RunFeatureMenu(
        StartupContext context,
        IConsoleInteraction console,
        IFeatureAiSessionLauncher featureLauncher,
        IGitRunner gitRunner,
        IRepositoryDocumentAgent documentAgent)
    {
        console.ShowMenuShell();
        string selected = console.Select("Feature options", [ListFeatures, NewFeature, Back]);

        if (selected == Back)
        {
            return null;
        }

        if (selected == ListFeatures)
        {
            ProjectDevCraftConfiguration? projectConfiguration = ProjectDevCraftConfigurationReader.Read(context.CurrentDirectory);

            if (projectConfiguration is null)
            {
                return null;
            }

            FeatureStorageSelector.EnsureSelected(context, console, projectConfiguration);
            FeatureCommand.Run(
                context,
                ["list"],
                console,
                featureLauncher,
                selectHandoff: () => SelectHandoff(context, console),
                gitRunner: gitRunner,
                commitAgent: documentAgent);
            return null;
        }

        FieldEditResult form = WorkItemForm.Edit(
            console,
            "New Feature",
            [new FieldEditField(NewFeatureNameKey, "Feature name", Required: true), .. WorkItemForm.Fields(null, null, null)]);
        string featureName = WorkItemForm.Value(form, NewFeatureNameKey) ?? string.Empty;

        if (!form.Saved || featureName.Length == 0)
        {
            return "Feature was not created.";
        }

        ProjectDevCraftConfiguration? configuration = ProjectDevCraftConfigurationReader.Read(context.CurrentDirectory);

        if (configuration is null)
        {
            return null;
        }

        FeatureStorageSelector.EnsureSelected(context, console, configuration);
        FeatureCommand.Run(
            context,
            ["new", featureName],
            console,
            featureLauncher,
            SelectHandoff(context, console),
            gitRunner: gitRunner,
            workItemId: WorkItemForm.Value(form, WorkItemForm.WorkItemIdKey),
            workItemUrl: WorkItemForm.Value(form, WorkItemForm.WorkItemUrlKey),
            workItemTitle: WorkItemForm.Value(form, WorkItemForm.WorkItemTitleKey));
        return null;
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
