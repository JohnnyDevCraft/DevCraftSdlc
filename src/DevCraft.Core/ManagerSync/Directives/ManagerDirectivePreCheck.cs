using System.Text;
using System.Text.Json;
using DevCraft.Core.Automation;
using DevCraft.Core.Data;
using DevCraft.Core.ManagerSync.Api;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.ManagerSync.Directives;

/// <summary>
/// The checks made just before a directive runs (R28, R29, A9, A10): a known type with no payload-only parameters, not
/// expired in Manager's clock converted with the heartbeat offset, a target that exists, the expected status, and the
/// expected revision against a fresh single-record scan of the target. Changes nothing except the target's scan row.
/// </summary>
public sealed class ManagerDirectivePreCheck(IDbContextFactory<DevCraftDbContext> factory, ManagerChangeScanner scanner, IClock clock)
{
    /// <summary>
    /// The most remote text (instructions, which are also a comment's text) a directive may carry, in UTF-8 bytes: remote
    /// text reaches the Feature log that unattended agents read (security review finding 1).
    /// </summary>
    public const int MaxInstructionsBytes = 8 * 1024;

    /// <summary>Why the directive must not run, in plain words; null when it may run.</summary>
    public async Task<string?> RejectionAsync(ManagerSyncDirective directive, ManagerServerClock serverClock, CancellationToken cancellationToken = default)
    {
        if (!ManagerDirectiveTypes.IsKnown(directive.Type))
        {
            return ManagerDirectiveMessages.UnknownType(directive.Type);
        }

        if (directive.Payload is { ValueKind: not (JsonValueKind.Null or JsonValueKind.Undefined) })
        {
            return ManagerDirectiveMessages.PayloadNotAccepted;
        }

        if (directive.Instructions is { } instructions && Encoding.UTF8.GetByteCount(instructions) > MaxInstructionsBytes)
        {
            return ManagerDirectiveMessages.InstructionsTooLong;
        }

        if (RemoteInstructionText.ImitatesMarkers(directive.Instructions))
        {
            return ManagerDirectiveMessages.InstructionsImitateMarkers;
        }

        if (serverClock.HasExpired(directive.ExpiresAt, clock.UtcNow))
        {
            return ManagerDirectiveMessages.Expired;
        }

        if (ManagerDirectiveTarget.Of(directive) is not { } target)
        {
            return ManagerDirectiveMessages.NoTarget(directive.Type);
        }

        var status = await CurrentStatusAsync(target, cancellationToken);
        if (status is null)
        {
            return ManagerDirectiveMessages.TargetMissing(target.Noun);
        }

        if (!string.IsNullOrWhiteSpace(directive.ExpectedStatus)
            && !string.Equals(directive.ExpectedStatus, status, StringComparison.OrdinalIgnoreCase))
        {
            return ManagerDirectiveMessages.StatusChanged(target.Noun, status, directive.ExpectedStatus);
        }

        if (directive.ExpectedSourceRevision is { } expected)
        {
            var row = await scanner.ScanOneAsync(target.Type, target.Id, cancellationToken);
            if (row?.Revision != expected)
            {
                return ManagerDirectiveMessages.RevisionChanged(target.Noun, row?.Revision, expected);
            }
        }

        return null;
    }

    private async Task<string?> CurrentStatusAsync(ManagerDirectiveTarget target, CancellationToken cancellationToken)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        if (target.IsFeature)
        {
            var feature = await db.Features.AsNoTracking().Where(f => f.Id == target.Id).Select(f => new { f.Status }).FirstOrDefaultAsync(cancellationToken);
            return feature?.Status.ToString();
        }

        var item = await db.WorkItems.AsNoTracking().Where(w => w.Id == target.Id).Select(w => new { w.Status }).FirstOrDefaultAsync(cancellationToken);
        return item?.Status.ToString();
    }
}
