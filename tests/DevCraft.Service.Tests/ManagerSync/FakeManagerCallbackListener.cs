using DevCraft.Core.ManagerSync.Connection;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>A callback listener that opens no port: the test delivers the browser's callback itself, through the real gate rules.</summary>
public sealed class FakeManagerCallbackListener : IManagerCallbackListener
{
    private ManagerCallbackGate? _gate;
    private ManagerCallbackRegistration? _registration;

    public bool IsListening { get; private set; }

    public int Starts { get; private set; }

    /// <summary>The static page the real listener would have returned for the last delivered callback.</summary>
    public string? LastPage { get; private set; }

    /// <summary>When set, the next start throws it instead of listening, as an unexpected bind failure would.</summary>
    public Exception? StartFailure { get; set; }

    public Task StartAsync(ManagerCallbackRegistration registration, CancellationToken cancellationToken)
    {
        Starts++;
        if (StartFailure is { } failure)
        {
            StartFailure = null;
            throw failure;
        }

        _registration = registration;
        _gate = new ManagerCallbackGate(registration);
        IsListening = true;
        return Task.CompletedTask;
    }

    public Task StopAsync()
    {
        IsListening = false;
        return Task.CompletedTask;
    }

    /// <summary>What the browser's redirect to <c>/callback?state=..&amp;code=..</c> would do.</summary>
    public async Task<ManagerCallbackReply> DeliverAsync(string? state, string? code, string? error = null)
    {
        if (!IsListening || _gate is null)
        {
            throw new InvalidOperationException("Nothing is listening.");
        }

        var reply = await _gate.HandleAsync(state, code, error, CancellationToken.None);
        LastPage = ManagerCallbackPage.For(reply);
        if (reply is ManagerCallbackReply.Completed or ManagerCallbackReply.Failed)
        {
            IsListening = false;
        }

        return reply;
    }

    /// <summary>What the real listener does when the sign-in lifetime runs out.</summary>
    public async Task ExpireAsync()
    {
        IsListening = false;
        await _registration!.OnExpiredAsync();
    }
}
