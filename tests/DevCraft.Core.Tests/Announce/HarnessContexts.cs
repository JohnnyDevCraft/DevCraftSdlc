using DevCraft.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Tests.Announce;

/// <summary>New contexts on a test directory's database, as the announcer opens its own (WI-140 TASK-053).</summary>
internal sealed class HarnessContexts(TestDirectory directory, Action? onCreate = null) : IDbContextFactory<DevCraftDbContext>
{
    public DevCraftDbContext CreateDbContext()
    {
        onCreate?.Invoke();
        return directory.CreateContext();
    }
}
