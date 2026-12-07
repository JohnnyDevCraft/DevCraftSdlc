using DevCraft.Core.Data;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>
/// Schema version 11 (2.0.0-beta.14) adds the Manager sync tables and <c>FeatureLogs.Origin</c> (R34, D9, D10). Released
/// beta.13 installs are at version 10; the live Mac database is at version 8, so the upgrade is tested from 8, 9 and 10.
/// </summary>
public class SchemaUpgradeV11Tests
{
    private static readonly string[] NewTables = ["ManagerSyncSettings", "ManagerSyncStates", "ManagerSyncRecords", "ManagerDirectiveJournal"];

    [Fact]
    public void UpgradesFromV10KeepingData() => UpgradesKeepingData(10);

    [Fact]
    public void UpgradesFromV9KeepingData() => UpgradesKeepingData(9);

    [Fact]
    public void UpgradesFromV8KeepingData() => UpgradesKeepingData(8);

    private static void UpgradesKeepingData(int fromVersion)
    {
        using var directory = new TestDirectory();
        IReadOnlyDictionary<string, string> shapeBefore;
        SortedDictionary<string, string[]> dataBefore;
        using (var context = directory.CreateContext())
        {
            SchemaUpgradeSeed.Representative(context);
            SchemaShapes.ShapeAsVersion(context, fromVersion);
            shapeBefore = SchemaShapes.Describe(context);
            dataBefore = SchemaUpgradeSeed.Snapshot(context, shapeBefore);
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
        }

        using (var context = directory.CreateContext())
        {
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Select(s => s.Version).Single());
            var shapeAfter = SchemaShapes.Describe(context);
            foreach (var table in NewTables)
            {
                Assert.True(shapeAfter.ContainsKey(table), $"Table {table} is missing after the upgrade.");
            }

            Assert.Contains("Origin", shapeAfter["FeatureLogs"].Split(','));
            var unchanged = new Dictionary<string, string>(shapeBefore.Where(t => t.Key != "SchemaInfo"));
            Assert.Equal(
                SchemaUpgradeSeed.Snapshot(context, unchanged),
                new SortedDictionary<string, string[]>(dataBefore.Where(t => t.Key != "SchemaInfo").ToDictionary()));
            Assert.Contains(dataBefore["FeatureLogs"], row => row.Contains("Content=Looks good"));
        }
    }
}
