using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Logging;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.Library;

/// <summary>
/// Imports the bundled profile library on service start when the product version or the library content has changed
/// since the last import (R8, CL-007). Failures are logged and never stop the service.
/// </summary>
public static class BundledLibraryImport
{
    public const string Source = "bundled";

    /// <summary>The import report, or null when nothing changed, there is no profile library, or the import failed.</summary>
    public static LibraryImportReport? Run(DevCraftDbContext db, string profileFolder, string version, IServiceActivityLog log)
    {
        try
        {
            var hash = LibraryCatalogImporter.ContentHash(profileFolder);
            if (hash is null)
            {
                return null;
            }

            var marker = $"{version}|{hash}";
            var info = db.SchemaInfo.SingleOrDefault();
            if (info?.LibraryMarker == marker)
            {
                return null;
            }

            using var scope = log.Begin("Library", "bundled-import", $"Importing the bundled library from {profileFolder}");
            LibraryImportReport report;
            try
            {
                report = new LibraryCatalogImporter(db).Import(profileFolder, Source);
            }
            catch (Exception exception)
            {
                scope.Fail(exception, $"The bundled library import from {profileFolder} failed: {exception.Message}");
                return null;
            }

            if (info is null)
            {
                info = new SchemaInfo { Id = 1, Version = DatabaseInitializer.CurrentSchemaVersion };
                db.SchemaInfo.Add(info);
            }

            info.LibraryMarker = marker;
            db.SaveChanges();
            scope.Complete($"Bundled library import ({version}): {report.Summary()}.", report.Failed > 0 ? LogLevel.Warning : LogLevel.Information);
            return report;
        }
        catch (Exception exception)
        {
            log.Log(LogLevel.Error, "Library", "bundled-import", $"The bundled library import failed: {exception.Message}", exception);
            return null;
        }
    }
}
