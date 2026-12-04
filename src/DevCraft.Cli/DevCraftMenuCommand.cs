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
    private const string Logging = "Logging";
    private const string SituationalConversation = "Situational Conversation";
    private const string Features = "Features";
    private const string Skills = "Skills";
    private const string Back = "Back";
    private const string Exit = "Exit";
    private const string ListFeatures = "List features";
    private const string NewFeature = "Create new feature";
    private const string NewFeatureNameKey = "FeatureName";
    private const string ManagePeople = "Manage People";
    private const string ManageLogs = "Manage Logs";
    private const string ListPeople = "List People";
    private const string ListLogEntries = "List Log Entries";
    private const string ListSummaries = "List Summaries";
    private const string AddPerson = "Add Person";
    private const string AddLogEntry = "Add Log Entry";
    private const string NewLogEntry = "New Log Entry";
    private const string Edit = "Edit";
    private const string GoBack = "Go Back";
    private const string EditName = "Edit Name";
    private const string EditContact = "Edit Contact";
    private const string EditPosition = "Edit Position";
    private const string EditRelationship = "Edit Relationship";
    private const string MakeInactive = "Make Inactive";
    private const string MakeActive = "Make Active";
    private const string CompressWeek = "Compress Week";
    private const string CompressSprint = "Compress Sprint";
    private const string CompressMonth = "Compress Month";
    private const string CompressQuarter = "Compress Quarter";
    private const string CompressYear = "Compress Year";

    public static void Run(
        StartupContext context,
        IConsoleInteraction console,
        IDevCraftAiSessionLauncher launcher,
        IFeatureAiSessionLauncher featureLauncher,
        ISituationSummaryGenerator? summaryGenerator = null,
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
                    ? [Logging, SituationalConversation, Skills, Exit]
                    : [ProjectManagement, Logging, SituationalConversation, Features, Skills, Exit]);

            switch (selected)
            {
                case Exit:
                    return;
                case ProjectManagement:
                    notice = RunProjectManagementMenu(context, console, launcher, documentAgent, projectConfiguration);
                    break;
                case Logging:
                    notice = RunLoggingMenu(context, console, summaryGenerator ?? new TerminalSituationSummaryGenerator());
                    break;
                case SituationalConversation:
                    notice = RunSituationalConversation(context, console, launcher, projectConfiguration);
                    break;
                case Features:
                    notice = LaunchClient(() => RunFeatureMenu(context, console, featureLauncher, gitRunner, documentAgent));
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

    private static string? RunSituationalConversation(
        StartupContext context,
        IConsoleInteraction console,
        IDevCraftAiSessionLauncher launcher,
        ProjectDevCraftConfiguration projectConfiguration)
    {
        DevCraftProfileConfiguration configuration = ProfileConfigurationReader.Read(context.ProfileDirectory);

        if (!configuration.SituationEnabled)
        {
            return "Situational awareness is currently disabled. Use Configure DevCraft > Configure Situational Awareness to enable it.";
        }

        return LaunchClient(
            () => launcher.Launch(
                context,
                projectConfiguration,
                SelectHandoff(context, console),
                $"""
                Start a situational conversation with the user.

                This is not a repository implementation or feature workflow. Use it to help the user plan the day, remember past context that is available through situational awareness, and turn that context into a practical next-step conversation.

                First, ask the user what they want to accomplish today. Use the situational-awareness guidance in the DevCraft handoff to read relevant people, log entries, and summaries directly when useful. Do not claim that situational awareness is loaded unless the records are actually available to you through the provided file or database access.

                For conversational project and feature tracking, read the profile projects index at {Path.Combine(context.ProfileDirectory, "features", "projects.json")} when it is relevant. It tracks projects by id, name, repo-name, repo-remote, and working-copies (path, branch, last-seen), and features with id, feature-name, description, storage-type, work-item-id, work-item-title, external-reference (the work item URL), branch, and status. Re-read it right before editing and change only the values you mean to change; other DevCraft sessions may be writing it. The canonical DevCraft feature statuses are Discovery, Clarification, Research, Planning, Analysis, Implementation, and Complete. Update tracked project and feature information only when the conversation establishes a real change; do not manufacture projects, features, work item IDs, or status changes just to fill the index. Setting a status records the actual DevCraft state only and does not authorize implementation or bypass DevCraft gates.
                """));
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

    private static string? RunLoggingMenu(
        StartupContext context,
        IConsoleInteraction console,
        ISituationSummaryGenerator summaryGenerator)
    {
        DevCraftProfileConfiguration configuration = ProfileConfigurationReader.Read(context.ProfileDirectory);

        if (!configuration.SituationEnabled)
        {
            return "Situational awareness is currently disabled. Use Configure DevCraft > Configure Situational Awareness to enable it.";
        }

        ISituationStore store;

        try
        {
            store = SituationStoreFactory.Create(context.ProfileDirectory, configuration);
        }
        catch (InvalidOperationException exception)
        {
            return exception.Message;
        }

        List<string> choices = [ManagePeople, ManageLogs];

        if (configuration.SituationScale == SituationScale.Weeks)
        {
            choices.Add(CompressWeek);
            choices.Add(CompressMonth);
        }
        else
        {
            choices.Add(CompressSprint);
        }

        choices.Add(CompressQuarter);
        choices.Add(CompressYear);
        choices.Add(Back);

        console.ShowMenuShell();
        string selected = console.Select("Logging", choices);

        if (selected == Back)
        {
            return null;
        }

        if (selected == ManagePeople)
        {
            return RunManagePeopleMenu(console, store);
        }

        if (selected == ManageLogs)
        {
            return RunManageLogsMenu(console, store);
        }

        string type = selected switch
        {
            CompressWeek => "week",
            CompressSprint => "sprint",
            CompressMonth => "month",
            CompressQuarter => "quarter",
            CompressYear => "year",
            _ => throw new InvalidOperationException($"Unsupported logging option: {selected}."),
        };

        try
        {
            return new SituationCompressionService(store, summaryGenerator)
                .Compress(context, SelectAiClient(context, console), configuration, type);
        }
        catch (InvalidOperationException exception)
        {
            return exception.Message;
        }
    }

    private static string? RunManagePeopleMenu(IConsoleInteraction console, ISituationStore store)
    {
        while (true)
        {
            console.ShowMenuShell();
            string selected = console.Select("Manage People", [ListPeople, AddPerson, Back]);

            if (selected == Back)
            {
                return null;
            }

            if (selected == AddPerson)
            {
                AddSituationPerson(console, store);
                continue;
            }

            if (selected == ListPeople)
            {
                RunPeopleListMenu(console, store);
            }
        }
    }

    private static void AddSituationPerson(IConsoleInteraction console, ISituationStore store)
    {
        FieldEditResult fields = console.EditFields(new FieldEditOptions(
            "Person Details",
            [
                new FieldEditField("firstName", "First name", Required: true),
                new FieldEditField("lastName", "Last name"),
                new FieldEditField("email", "Email"),
                new FieldEditField("phone", "Phone"),
                new FieldEditField("jobTitle", "Job Title"),
                new FieldEditField("assignedTeam", "Assigned Team"),
                new FieldEditField("organization", "Organization"),
            ]));

        if (!fields.Saved)
        {
            console.WriteStatus("Person was not added.");
            return;
        }

        TextEditResult relation = console.EditText(new TextEditOptions("Relationship Details", string.Empty));

        if (!relation.Saved)
        {
            console.WriteStatus("Person was not added.");
            return;
        }

        string status = console.Select("Status", ["ACTIVE", "INACTIVE"]);
        DateTimeOffset? inactiveDate = null;

        if (status == "INACTIVE")
        {
            inactiveDate = AskInactiveDate(console);

            if (inactiveDate is null)
            {
                console.WriteStatus("Invalid inactive date. Person was not added.");
                return;
            }
        }

        store.AddPerson(new SituationPerson(
            Guid.NewGuid().ToString("N"),
            FieldValue(fields, "firstName"),
            FieldValue(fields, "lastName"),
            FieldValue(fields, "email"),
            FieldValue(fields, "phone"),
            relation.Text.Trim(),
            status,
            FieldValue(fields, "jobTitle"),
            FieldValue(fields, "assignedTeam"),
            FieldValue(fields, "organization"),
            inactiveDate));
        console.WriteStatus("Person added to situational awareness.");
    }

    private static void RunPeopleListMenu(IConsoleInteraction console, ISituationStore store)
    {
        while (true)
        {
            IReadOnlyList<SituationPerson> people = store
                .Read(false)
                .People
                .OrderBy(person => person.FirstName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(person => person.LastName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (people.Count == 0)
            {
                console.WriteStatus("No people are tracked yet.");
                return;
            }

            List<string> menuChoices = [GoBack];
            menuChoices.AddRange(people.Select(PersonChoice));

            console.ShowMenuShell();
            string selected = console.Select(ListPeople, menuChoices);

            if (selected == GoBack)
            {
                return;
            }

            int selectedIndex = menuChoices.IndexOf(selected) - 1;
            RunPersonEditMenu(console, store, people[selectedIndex]);
        }
    }

    private static void RunPersonEditMenu(IConsoleInteraction console, ISituationStore store, SituationPerson person)
    {
        while (true)
        {
            person = store.Read(false).People.First(current => current.RowId.Equals(person.RowId, StringComparison.OrdinalIgnoreCase));
            console.WriteStatus(PersonDetails(person));
            bool inactive = person.Status.Equals("INACTIVE", StringComparison.OrdinalIgnoreCase);
            string statusAction = inactive ? MakeActive : MakeInactive;

            console.ShowMenuShell();
            string selected = console.Select(PersonChoice(person), [EditName, EditContact, EditPosition, EditRelationship, statusAction, GoBack]);

            if (selected == GoBack)
            {
                return;
            }

            if (selected == EditName)
            {
                FieldEditResult fields = console.EditFields(new FieldEditOptions(
                    "Edit Name",
                    [
                        new FieldEditField("firstName", "First name", person.FirstName, Required: true),
                        new FieldEditField("lastName", "Last name", person.LastName),
                    ]));

                if (!fields.Saved)
                {
                    console.WriteStatus("Person was not changed.");
                    continue;
                }

                person = person with
                {
                    FirstName = FieldValue(fields, "firstName"),
                    LastName = FieldValue(fields, "lastName"),
                };
            }
            else if (selected == EditContact)
            {
                FieldEditResult fields = console.EditFields(new FieldEditOptions(
                    "Edit Contact",
                    [
                        new FieldEditField("email", "Email", person.Email),
                        new FieldEditField("phone", "Phone", person.Phone),
                    ]));

                if (!fields.Saved)
                {
                    console.WriteStatus("Person was not changed.");
                    continue;
                }

                person = person with
                {
                    Email = FieldValue(fields, "email"),
                    Phone = FieldValue(fields, "phone"),
                };
            }
            else if (selected == EditPosition)
            {
                FieldEditResult fields = console.EditFields(new FieldEditOptions(
                    "Edit Position",
                    [
                        new FieldEditField("jobTitle", "Job Title", person.JobTitle),
                        new FieldEditField("assignedTeam", "Assigned Team", person.AssignedTeam),
                        new FieldEditField("organization", "Organization", person.Organization),
                    ]));

                if (!fields.Saved)
                {
                    console.WriteStatus("Person was not changed.");
                    continue;
                }

                person = person with
                {
                    JobTitle = FieldValue(fields, "jobTitle"),
                    AssignedTeam = FieldValue(fields, "assignedTeam"),
                    Organization = FieldValue(fields, "organization"),
                };
            }
            else if (selected == EditRelationship)
            {
                TextEditResult relation = console.EditText(new TextEditOptions("Relationship Details", person.Relation));

                if (!relation.Saved)
                {
                    console.WriteStatus("Person was not changed.");
                    continue;
                }

                person = person with { Relation = relation.Text.Trim() };
            }
            else if (selected == MakeInactive)
            {
                DateTimeOffset? inactiveDate = AskInactiveDate(console);

                if (inactiveDate is null)
                {
                    console.WriteStatus("Invalid inactive date. Person status was not changed.");
                    continue;
                }

                person = person with
                {
                    Status = "INACTIVE",
                    InactiveDate = inactiveDate,
                };
            }
            else if (selected == MakeActive)
            {
                person = person with
                {
                    Status = "ACTIVE",
                    InactiveDate = null,
                };
            }

            store.UpsertPerson(person);
            console.WriteStatus("Person updated.");
        }
    }

    private static DateTimeOffset? AskInactiveDate(IConsoleInteraction console)
    {
        ValueEditResult result = console.EditValue("Inactive Date", "Inactive date", DateTime.Today.ToString("yyyy-MM-dd"), required: true);

        if (!result.Saved)
        {
            return null;
        }

        return DateTime.TryParse(result.Value, out DateTime date)
            ? new DateTimeOffset(DateTime.SpecifyKind(date.Date, DateTimeKind.Unspecified), TimeSpan.Zero)
            : null;
    }

    private static string PersonChoice(SituationPerson person)
    {
        return $"{person.FirstName} {person.LastName} ({person.Email}) | {person.JobTitle} | {person.AssignedTeam} | {person.Organization}";
    }

    private static string PersonDetails(SituationPerson person)
    {
        return $"""
            Name: {person.FirstName} {person.LastName}
            Contact: {person.Email} | {person.Phone}
            Position: {person.JobTitle} | {person.AssignedTeam} | {person.Organization}
            Relationship: {person.Relation}
            Status: {PersonStatusDisplay(person)}
            """;
    }

    private static string PersonStatusDisplay(SituationPerson person)
    {
        if (person.Status.Equals("INACTIVE", StringComparison.OrdinalIgnoreCase) && person.InactiveDate is not null)
        {
            return $"INACTIVE ({person.InactiveDate.Value.Date:M/d/yyyy})";
        }

        return person.Status;
    }

    private static string? RunManageLogsMenu(IConsoleInteraction console, ISituationStore store)
    {
        while (true)
        {
            console.ShowMenuShell();
            string selected = console.Select("Manage Logs", [ListLogEntries, NewLogEntry, ListSummaries, Back]);

            if (selected == Back)
            {
                return null;
            }

            if (selected == NewLogEntry)
            {
                AddSituationLogEntry(console, store);
            }
            else if (selected == ListLogEntries)
            {
                RunLogEntryListMenu(console, store);
            }
            else if (selected == ListSummaries)
            {
                RunSummaryTypeMenu(console, store);
            }
        }
    }

    private static void AddSituationLogEntry(IConsoleInteraction console, ISituationStore store)
    {
        TextEditResult result = console.EditText(new TextEditOptions("New Log Entry", string.Empty));

        if (!result.Saved)
        {
            console.WriteStatus("Log entry was not added.");
            return;
        }

        if (string.IsNullOrWhiteSpace(result.Text))
        {
            console.WriteStatus("Empty log entries are ignored.");
            return;
        }

        store.AddLogEntry(new SituationLogEntry(Guid.NewGuid().ToString("N"), DateTimeOffset.Now, result.Text.Trim(), false));
        console.WriteStatus("Log entry added to situational awareness.");
    }

    private static void RunLogEntryListMenu(IConsoleInteraction console, ISituationStore store)
    {
        while (true)
        {
            IReadOnlyList<SituationLogEntry> entries = store
                .Read(true)
                .LogEntries
                .OrderByDescending(entry => entry.DateTime)
                .ToList();

            if (entries.Count == 0)
            {
                console.WriteStatus("No uncompressed log entries are tracked yet.");
                return;
            }

            List<string> choices = [GoBack];
            choices.AddRange(entries.Select(LogEntryChoice));
            console.ShowMenuShell();
            string selected = console.Select(ListLogEntries, choices);

            if (selected == GoBack)
            {
                return;
            }

            int selectedIndex = choices.IndexOf(selected) - 1;
            RunLogEntryEditMenu(console, store, entries[selectedIndex]);
        }
    }

    private static void RunLogEntryEditMenu(IConsoleInteraction console, ISituationStore store, SituationLogEntry entry)
    {
        while (true)
        {
            entry = store.Read(false).LogEntries.First(current => current.RowId.Equals(entry.RowId, StringComparison.OrdinalIgnoreCase));
            console.ShowMenuShell();
            string selected = console.Select(LogEntryChoice(entry), [Edit, GoBack]);

            if (selected == GoBack)
            {
                return;
            }

            // Log entry dates are not editable for now; editing goes straight to the content.
            TextEditResult content = console.EditText(new TextEditOptions("Edit Log Entry Content", entry.LogData));

            if (!content.Saved)
            {
                console.WriteStatus("Log entry was not changed.");
                continue;
            }

            entry = entry with
            {
                LogData = content.Text.Trim(),
            };
            store.UpsertLogEntry(entry);
            console.WriteStatus("Log entry updated.");
        }
    }

    private static void RunSummaryTypeMenu(IConsoleInteraction console, ISituationStore store)
    {
        while (true)
        {
            console.ShowMenuShell();
            string selected = console.Select("List Summaries", ["Week", "Month", "Sprint", "Quarter", "Year", GoBack]);

            if (selected == GoBack)
            {
                return;
            }

            RunSummaryListMenu(console, store, selected.ToLowerInvariant());
        }
    }

    private static void RunSummaryListMenu(IConsoleInteraction console, ISituationStore store, string type)
    {
        while (true)
        {
            IReadOnlyList<SituationSummary> summaries = store
                .Read(true)
                .Summaries
                .Where(summary => summary.Type.Equals(type, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(summary => summary.DateTime)
                .ToList();

            if (summaries.Count == 0)
            {
                console.WriteStatus($"No uncompressed {type} summaries are tracked yet.");
                return;
            }

            List<string> choices = [GoBack];
            choices.AddRange(summaries.Select(SummaryChoice));
            console.ShowMenuShell();
            string selected = console.Select($"{type} summaries", choices);

            if (selected == GoBack)
            {
                return;
            }

            int selectedIndex = choices.IndexOf(selected) - 1;
            RunSummaryEditMenu(console, store, summaries[selectedIndex]);
        }
    }

    private static void RunSummaryEditMenu(IConsoleInteraction console, ISituationStore store, SituationSummary summary)
    {
        while (true)
        {
            summary = store.Read(false).Summaries.First(current => current.RowId.Equals(summary.RowId, StringComparison.OrdinalIgnoreCase));
            console.ShowMenuShell();
            string selected = console.Select(SummaryChoice(summary), [Edit, GoBack]);

            if (selected == GoBack)
            {
                return;
            }

            DateTimeOffset? dateTime = EditDateTime(console, "Edit Summary Date", summary.DateTime);

            if (dateTime is null)
            {
                console.WriteStatus("Summary was not changed.");
                continue;
            }

            TextEditResult content = console.EditText(new TextEditOptions("Edit Summary Content", summary.SummaryData));

            if (!content.Saved)
            {
                console.WriteStatus("Summary was not changed.");
                continue;
            }

            summary = summary with
            {
                DateTime = dateTime.Value,
                SummaryData = content.Text.Trim(),
            };
            store.UpsertSummary(summary);
            console.WriteStatus("Summary updated.");
        }
    }

    private static DateTimeOffset? EditDateTime(IConsoleInteraction console, string title, DateTimeOffset current)
    {
        string initialValue = current.ToString("u");
        ValueEditResult result = console.EditValue(title, "Date/time", initialValue, required: true);

        if (!result.Saved)
        {
            return null;
        }

        if (result.Value.Trim() == initialValue)
        {
            return current;
        }

        return DateTimeOffset.TryParse(result.Value, out DateTimeOffset parsed)
            ? parsed
            : null;
    }

    private static string LogEntryChoice(SituationLogEntry entry)
    {
        return $"{entry.DateTime:yyyy-MM-dd HH:mm} | {SingleLinePreview(entry.LogData)}";
    }

    private static string SummaryChoice(SituationSummary summary)
    {
        return $"{summary.DateTime:yyyy-MM-dd HH:mm} | {SingleLinePreview(summary.SummaryData)}";
    }

    private static string SingleLinePreview(string value)
    {
        string preview = value.ReplaceLineEndings(" ").Trim();

        return preview.Length <= 80 ? preview : $"{preview[..77]}...";
    }

    private static string FieldValue(FieldEditResult result, string key)
    {
        return result.Values.TryGetValue(key, out string? value)
            ? value.Trim()
            : string.Empty;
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
