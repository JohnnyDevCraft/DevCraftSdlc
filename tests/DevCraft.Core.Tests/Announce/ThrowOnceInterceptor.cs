using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace DevCraft.Core.Tests.Announce;

/// <summary>Fails the first save with a DbUpdateException, as a log sequence clash does, so the context retries once.</summary>
internal sealed class ThrowOnceInterceptor : SaveChangesInterceptor
{
    private bool _thrown;

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (_thrown)
        {
            return result;
        }

        _thrown = true;
        throw new DbUpdateException("sequence clash");
    }
}
