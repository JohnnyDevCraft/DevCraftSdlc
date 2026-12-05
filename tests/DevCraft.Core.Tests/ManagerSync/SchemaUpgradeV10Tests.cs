using DevCraft.Core.Data;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>
/// Schema version 10 adds the Manager sync tables and <c>FeatureLogs.Origin</c> (R34, D9, D10). The live Mac database is
/// at version 8, so the upgrade is tested from 8 as well as from 9.
/// </summary>
public class SchemaUpgradeV10Tests
{
    private static readonly string[] NewTables = ["ManagerSyncSettings", "ManagerSyncStates", "ManagerSyncRecords", "ManagerDirectiveJournal"];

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
            Assert.Equal(10, context.SchemaInfo.Select(s => s.Version).Single());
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
