namespace DevCraft.Cli;

public static class DevCraftInstaller
{
    public static DevCraftInstallationResult Install(
        string projectDirectory,
        ProjectProfile? projectProfile = null,
        string? profileDirectory = null)
    {
        return Write(projectDirectory, ResolveProjectProfile(projectDirectory, projectProfile), profileDirectory, writeVersion: true);
    }

    // Restores control files missing from an existing install, such as a clone where git dropped the empty
    // features folder. The version file is left alone so `devcraft -force` still sees an older or missing version.
    public static DevCraftInstallationResult Repair(string projectDirectory, string? profileDirectory = null)
    {
        ProjectProfile profile = RecordedProjectProfile(projectDirectory)
            ?? ResolveProjectProfile(projectDirectory, null);

        return Write(projectDirectory, profile, profileDirectory, writeVersion: false);
    }

    private static ProjectProfile? RecordedProjectProfile(string projectDirectory)
    {
        try
        {
            return ProjectDevCraftConfigurationReader.Read(projectDirectory)?.ProjectProfile;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private static DevCraftInstallationResult Write(
        string projectDirectory,
        ProjectProfile profile,
        string? profileDirectory,
        bool writeVersion)
    {
        string controlDirectory = Path.Combine(projectDirectory, ".devcraft");
        ProfileFolderGuard.ThrowIfProfile(controlDirectory);

        if (profileDirectory is not null && ProfileHome.Is(projectDirectory, profileDirectory))
        {
            throw new InvalidOperationException(
                $"Refusing to install DevCraft in the folder that holds the DevCraft profile ({profileDirectory}). Run devcraft from a project folder.");
        }
        List<string> createdPaths = [];
        List<string> preservedPaths = [];

        CreateDirectory(controlDirectory, projectDirectory, createdPaths, preservedPaths);
        CreateDirectory(Path.Combine(controlDirectory, "features"), projectDirectory, createdPaths, preservedPaths);

        WriteIfMissing(Path.Combine(controlDirectory, "AGENT.md"), Template(profileDirectory, "AGENT.template.md", ControlAgent(profile), profile), projectDirectory, createdPaths, preservedPaths);
        WriteIfMissing(Path.Combine(controlDirectory, "README.md"), Template(profileDirectory, "README.template.md", Readme(profile), profile), projectDirectory, createdPaths, preservedPaths);
        WriteIfMissing(Path.Combine(controlDirectory, "DISCOVERY.md"), Template(profileDirectory, "DISCOVERY.template.md", Discovery(profile), profile), projectDirectory, createdPaths, preservedPaths);
        WriteIfMissing(Path.Combine(controlDirectory, "ARCH.md"), Template(profileDirectory, "ARCH.template.md", Architecture(), profile), projectDirectory, createdPaths, preservedPaths);
        WriteIfMissing(Path.Combine(controlDirectory, "GOV.md"), Template(profileDirectory, "GOV.template.md", Governance(), profile), projectDirectory, createdPaths, preservedPaths);
        WriteIfMissing(Path.Combine(controlDirectory, "MODEL.md"), Template(profileDirectory, "MODEL.template.md", Model(), profile), projectDirectory, createdPaths, preservedPaths);
        WriteIfMissing(Path.Combine(controlDirectory, "THEME.md"), Template(profileDirectory, "THEME.template.md", Theme(), profile), projectDirectory, createdPaths, preservedPaths);
        WriteIfMissing(Path.Combine(controlDirectory, "DESIGN.md"), Template(profileDirectory, "DESIGN.template.md", Design(), profile), projectDirectory, createdPaths, preservedPaths);
        WriteProjectConfiguration(controlDirectory, profile, projectDirectory, createdPaths, preservedPaths);
        if (writeVersion)
        {
            WriteVersion(projectDirectory, createdPaths, preservedPaths);
        }

        return new DevCraftInstallationResult(
            RelativePath(projectDirectory, controlDirectory),
            createdPaths,
            preservedPaths);
    }

    private static void WriteVersion(
        string projectDirectory,
        List<string> createdPaths,
        List<string> preservedPaths)
    {
        string path = DevCraftRepositoryVersionStore.PathFor(projectDirectory);
        bool existed = File.Exists(path);

        DevCraftRepositoryVersionStore.Write(projectDirectory, DevCraftCurrentVersionProvider.Get());

        if (existed)
        {
            preservedPaths.Add(RelativePath(projectDirectory, path));
        }
        else
        {
            createdPaths.Add(RelativePath(projectDirectory, path));
        }
    }

    private static void WriteProjectConfiguration(
        string controlDirectory,
        ProjectProfile profile,
        string projectDirectory,
        List<string> createdPaths,
        List<string> preservedPaths)
    {
        string path = Path.Combine(controlDirectory, "configure.json");

        if (File.Exists(path))
        {
            preservedPaths.Add(RelativePath(projectDirectory, path));
            return;
        }

        ProjectDevCraftConfigurationWriter.WriteIfMissing(controlDirectory, profile);
        createdPaths.Add(RelativePath(projectDirectory, path));
    }

    private static ProjectProfile ResolveProjectProfile(string projectDirectory, ProjectProfile? projectProfile)
    {
        if (projectProfile is not null)
        {
            return projectProfile;
        }

        string projectName = Path.GetFileName(Path.GetFullPath(projectDirectory).TrimEnd(Path.DirectorySeparatorChar));

        return new ProjectProfile(projectName, "Pending.", "Pending.");
    }

    private static void CreateDirectory(
        string path,
        string projectDirectory,
        List<string> createdPaths,
        List<string> preservedPaths)
    {
        if (Directory.Exists(path))
        {
            preservedPaths.Add(RelativePath(projectDirectory, path));
            return;
        }

        Directory.CreateDirectory(path);
        createdPaths.Add(RelativePath(projectDirectory, path));
    }

    private static void WriteIfMissing(
        string path,
        string content,
        string projectDirectory,
        List<string> createdPaths,
        List<string> preservedPaths)
    {
        if (File.Exists(path))
        {
            preservedPaths.Add(RelativePath(projectDirectory, path));
            return;
        }

        File.WriteAllText(path, content);
        createdPaths.Add(RelativePath(projectDirectory, path));
    }

    private static string RelativePath(string root, string path)
    {
        return Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
    }

    private static string Template(
        string? profileDirectory,
        string templateFileName,
        string fallback,
        ProjectProfile profile)
    {
        string? templatePath = profileDirectory is null
            ? null
            : Path.Combine(profileDirectory, "templates", templateFileName);
        string content = templatePath is not null && File.Exists(templatePath)
            ? File.ReadAllText(templatePath)
            : fallback;

        return ApplyProjectProfile(content, profile);
    }

    private static string ApplyProjectProfile(string content, ProjectProfile profile)
    {
        return content
            .Replace("# Project Name", $"# {profile.Name}", StringComparison.Ordinal)
            .Replace("- Project Name:", $"- Project Name: {profile.Name}", StringComparison.Ordinal)
            .Replace("- Primary Goal:", $"- Primary Goal: {profile.Purpose}", StringComparison.Ordinal)
            .Replace("- Core project purpose:", $"- Core project purpose: {profile.Purpose}", StringComparison.Ordinal)
            .Replace("- Primary problem solved:", $"- Primary problem solved: {profile.Description}", StringComparison.Ordinal)
            .Replace("- MVP outcome:", $"- MVP outcome: {profile.Purpose}", StringComparison.Ordinal)
            .Replace("Describe the project and what problem it solves.", profile.Description, StringComparison.Ordinal)
            .Replace("Describe the project, what it does, and who it serves.", profile.Description, StringComparison.Ordinal)
            .Replace("- Goal 1", $"- {profile.Purpose}", StringComparison.Ordinal);
    }

    private static string ControlAgent(ProjectProfile profile)
    {
        return $"""
            # AGENT.md

            ## Project Context

            - Active Mode: `DevCraft`
            - DevCraft Control Folder: `.devcraft/`
            - Project Name: {profile.Name}
            - Primary Goal: {profile.Purpose}
            - Project Status: Discovery
            - Valid Project Statuses: Discovery | Active | Maintenance

            ## Work Management

            - Work Item Store: DevCraft artifacts under `.devcraft/`
            - Work Item Tooling: DevCraft

            ## Working Agreements

            - DevCraft control files live under `.devcraft/`.
            - New projects begin in project status `Discovery`.
            - Every DevCraft feature starts with `spec.md`.
            - Features may only move to the next state when the operator explicitly asks.
            - Code is only allowed while the active feature state is `Implementation`.
            - Context files must be updated as part of completed work.

            """;
    }

    private static string Readme(ProjectProfile profile)
    {
        return $"""
            # {profile.Name}

            ## Overview

            {profile.Description}

            ## Goals

            - {profile.Purpose}
            - Keep project context explicit with DevCraft.
            - Track feature intent, plans, implementation, and results.

            """;
    }

    private static string Discovery(ProjectProfile profile)
    {
        return $"""
            # Discovery

            ## Discovery Status

            - Project Status: Discovery
            - Discovery Stage: Brainstorming
            - Valid Discovery Stages: Brainstorming | Architecture Planning | Model Design | Brand and Theming | Governance Design | Complete

            ## MVP Definition

            - Core project purpose: {profile.Purpose}
            - Primary problem solved: Pending.
            - MVP outcome: Pending.

            ## Project Description

            {profile.Description}

            ## Ubiquitous Language

            - Term: Operator
            - Meaning: The human decision-maker who controls DevCraft state transitions and implementation approval.

            """;
    }

    private static string Architecture()
    {
        return """
            # Architecture

            ## Purpose

            Track the chosen architecture and important design decisions for this project.

            ## Selected Architecture

            - Primary Architecture: Undecided during project discovery

            ## Notes

            Architecture will be refined as discovery progresses.

            """;
    }

    private static string Governance()
    {
        return """
            # Governance

            ## Purpose

            Track rules, controls, approvals, and operational boundaries for this project.

            ## AI Governance

            - Implementation starts only after the operator approves the feature for implementation.
            - DevCraft files are part of the auditable project record.

            """;
    }

    private static string Model()
    {
        return """
            # Data Model

            ## Purpose

            Track the current model structure for this project.

            ## Notes

            The model will be refined during project discovery.

            """;
    }

    private static string Theme()
    {
        return """
            # Theme

            ## Purpose

            Track visual theme, design choices, and reusable theme assets for this project.

            ## Notes

            Theme decisions are pending.

            """;
    }

    private static string Design()
    {
        return """
            # DESIGN.md

            ## Purpose

            Define repeatable UI element designs and layouts for the project.

            ## Notes

            Design patterns are pending.

            """;
    }
}
