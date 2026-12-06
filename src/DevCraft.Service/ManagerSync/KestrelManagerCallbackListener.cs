using System.Net;
using DevCraft.Core.ManagerSync.Connection;

namespace DevCraft.Service.ManagerSync;

/// <summary>
/// The sign-in callback listener (TASK-072, D3): a small, separate Kestrel host bound to <c>127.0.0.1</c> only, started
/// for one pending sign-in and stopped after the matching callback or when the sign-in expires. It has no logging, so
/// the callback URL (which carries the code) is never written anywhere. A taken port gives the R10 message and leaves the
/// main service running. The port is 53682 in production; tests pass a free one.
/// </summary>
public sealed class KestrelManagerCallbackListener(int port = ManagerOAuthDefaults.CallbackPort) : IManagerCallbackListener, IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Session? _session;

    public bool IsListening => Volatile.Read(ref _session) is not null;

    public async Task StartAsync(ManagerCallbackRegistration registration, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await StopCoreAsync();
            var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
            builder.WebHost.UseKestrelCore().ConfigureKestrel(options =>
            {
                options.AddServerHeader = false;
                options.Listen(IPAddress.Loopback, port);
            });
            var app = builder.Build();
            var session = new Session(app, new ManagerCallbackGate(registration), new CancellationTokenSource());
            app.Run(context => HandleAsync(context, session));
            try
            {
                await app.StartAsync(cancellationToken);
            }
            catch (Exception exception)
            {
                // Whatever went wrong, release the host and its timer (S4); bind failures become the R10 port message.
                await app.DisposeAsync();
                session.Lifetime.Dispose();
                var mapped = ManagerCallbackBindFailure.Map(exception, port);
                if (ReferenceEquals(mapped, exception))
                {
                    throw;
                }

                throw mapped;
            }

            Volatile.Write(ref _session, session);
            session.Lifetime.Token.Register(() => _ = ExpireAsync(session, registration));
            session.Lifetime.CancelAfter(registration.Lifetime);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task StopAsync()
    {
        await _gate.WaitAsync();
        try
        {
            await StopCoreAsync();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync() => await StopAsync();

    private async Task HandleAsync(HttpContext context, Session session)
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        context.Response.Headers.ContentSecurityPolicy = ManagerCallbackPage.ContentSecurityPolicy;
        if (!HttpMethods.IsGet(context.Request.Method) || context.Request.Path != ManagerOAuthDefaults.CallbackPath)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        var query = context.Request.Query;
        // Not the request's token: the sign-in finishes even if the browser tab is closed meanwhile.
        var reply = await session.Gate.HandleAsync(query["state"], query["code"], query["error"], CancellationToken.None);
        var finished = reply is ManagerCallbackReply.Completed or ManagerCallbackReply.Failed;
        context.Response.StatusCode = finished ? StatusCodes.Status200OK : StatusCodes.Status400BadRequest;
        context.Response.ContentType = ManagerCallbackPage.ContentType;
        if (finished)
        {
            context.Response.OnCompleted(() =>
            {
                _ = StopSessionAsync(session);
                return Task.CompletedTask;
            });
        }

        await context.Response.WriteAsync(ManagerCallbackPage.For(reply));
    }

    private async Task StopSessionAsync(Session session)
    {
        await _gate.WaitAsync();
        try
        {
            if (ReferenceEquals(_session, session))
            {
                await StopCoreAsync();
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task ExpireAsync(Session session, ManagerCallbackRegistration registration)
    {
        var expired = false;
        await _gate.WaitAsync();
        try
        {
            if (ReferenceEquals(_session, session) && !session.Gate.Handled)
            {
                await StopCoreAsync();
                expired = true;
            }
        }
        finally
        {
            _gate.Release();
        }

        if (expired)
        {
            await registration.OnExpiredAsync();
        }
    }

    /// <summary>Stops and releases the current host, with the gate held. <see cref="IsListening"/> turns false once the port is closed.</summary>
    private async Task StopCoreAsync()
    {
        var session = _session;
        if (session is null)
        {
            return;
        }

        await session.App.StopAsync(CancellationToken.None);
        await session.App.DisposeAsync();
        session.Lifetime.Dispose();
        Volatile.Write(ref _session, null);
    }

    private sealed record Session(WebApplication App, ManagerCallbackGate Gate, CancellationTokenSource Lifetime);
}
