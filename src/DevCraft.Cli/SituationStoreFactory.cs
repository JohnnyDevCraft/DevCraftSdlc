namespace DevCraft.Cli;

/// <summary>
/// Opens a Version 1 MongoDB situational store for <c>devcraft migrate</c> only (TASK-074, TASK-086). File storage is
/// imported by <see cref="DevCraft.Core.Migration.V1SituationImporter"/>, so it has no store here.
/// </summary>
public static class SituationStoreFactory
{
    public static ISituationStore Create(string profileDirectory, DevCraftProfileConfiguration configuration)
    {
        if (configuration.SituationStorage != SituationStorage.Database)
        {
            throw new InvalidOperationException("Only Version 1 database storage is read through a situational store; file storage is imported directly.");
        }

        if (string.IsNullOrWhiteSpace(configuration.SituationConnection))
        {
            throw new InvalidOperationException("Situational awareness database storage needs a MongoDB connection string.");
        }

        return new MongoSituationStore(configuration.SituationConnection);
    }
}
