using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using DevCraft.Core.Data;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.Logging;
using DevCraft.Core.ManagerSync.Api;
using DevCraft.Core.Secrets;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.ManagerSync.Connection;

/// <summary>
/// Connect and Disconnect (TASK-074, TASK-075; R4, R6, R10 to R15). Connect checks protected storage, resolves the
/// Manager's desktop client, creates the PKCE pair and a single-use state, starts the loopback listener and returns the
/// authorize URL; the client only opens it. The callback exchanges the code, saves the refresh token, registers the
/// installation, reads <c>installations/current</c> for <c>remote_directives_enabled</c> and wakes the sync loop. Disconnect tells Manager when
/// it can and always removes the local sign-in, keeping all local data and settings. Manager's contract carries no
/// account, so none is shown (R6). Every state change is announced through <see cref="IManagerSyncNotifier"/>.
/// </summary>
public sealed partial class ManagerConnectionService(
    ManagerSyncSettingsStore settingsStore,
    ManagerSyncStateStore stateStore,
    IManagerSyncApi api,
    ManagerTokenManager tokens,
    IManagerCallbackListener listener,
    OAuthStateStore states,
    ISecretStore secrets,
    ILogSecretRegistry logSecrets,
    IManagerSyncNotifier notifier,
    IServiceActivityLog log,
    ManagerSyncClientInfo clientInfo,
    ManagerSyncWakeup wakeup,
    IClock clock)
{
    private const string Category = "Manager";
    private const int OperatingSystemMaxLength = 100;
    private const int NameMaxLength = 255;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private PendingSignIn? _pending;

    public async Task<ManagerConnectResult> ConnectAsync(CancellationToken cancellationToken = default)
    {
        var settings = await settingsStore.GetAsync(cancellationToken);
        var origin = ManagerSyncSettingsStore.EffectiveOrigin(settings);
        var key = settings.InstallationKey!.Value;
        if (ManagerSyncSettingsStore.IsCustomOrigin(settings))
        {
            AnnounceCustomOrigin(origin, $"Connecting to a Manager that is not the default one: {origin}.");
        }

        var storageProblem = ProtectedStorageProblem(key);
        if (storageProblem is not null)
        {
            return Refuse($"Protected storage is unavailable, so DevCraft cannot keep a Manager sign-in: {storageProblem}");
        }

        var check = await ManagerDiscoveryValidator.ResolveAsync(
            api, origin, settings.ClientIdOverride, ManagerOriginRules.LoopbackHttpFromEnvironment(), cancellationToken);
        if (!check.Ok)
        {
            return Refuse(check.Error!);
        }

        var endpoints = check.Endpoints!;
        var pkce = PkceChallenge.Create();
        logSecrets.Register(pkce.Verifier);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var previous = (await stateStore.GetAsync(cancellationToken)).ConnectionStatus;
            var state = states.Create();
            var pending = new PendingSignIn(state, pkce.Verifier, endpoints, origin, key, previous);
            try
            {
                _pending = pending;

                // Written before the listener starts: Manager may redirect back the moment the browser opens (no consent screen on a repeat sign-in).
                await stateStore.UpdateAsync(s =>
                {
                    s.Origin = origin;
                    s.ConnectionStatus = ManagerSyncConnectionStatus.Connecting;
                    s.DiscoveredClientId = endpoints.Discovered ? endpoints.ClientId : null;
                    s.TokenUrl = endpoints.Discovered && endpoints.TokenUrl.AbsoluteUri.Length <= ManagerSyncState.TokenUrlMaxLength
                        ? endpoints.TokenUrl.AbsoluteUri
                        : null;
                    s.Capabilities = JsonSerializer.Serialize(endpoints.Capabilities);
                    s.ProtocolVersion = endpoints.ProtocolVersion;
                    s.LastCapabilityCheckAt = clock.UtcNow;
                    s.CapabilityWarning = null;
                    s.LastError = null;
                    s.LastErrorAt = null;
                }, cancellationToken);

                await listener.StartAsync(
                    new ManagerCallbackRegistration(state, CompleteAsync, () => ExpireAsync(pending), ManagerOAuthDefaults.SignInLifetime),
                    cancellationToken);
            }
            catch (Exception exception)
            {
                // Any failure before the listener runs (S4) leaves the earlier connection as it was: a Connected
                // installation keeps syncing instead of sitting at Connecting with a sign-in that can never finish.
                _pending = null;
                states.TryConsume(state);
                await stateStore.UpdateAsync(s => s.ConnectionStatus = previous, CancellationToken.None);
                if (exception is OperationCanceledException)
                {
                    throw;
                }

                if (exception is ManagerCallbackPortInUseException)
                {
                    return Refuse(exception.Message);
                }

                log.Log(LogLevel.Error, Category, "connect-failed", $"The sign-in listener could not start ({exception.GetType().Name}).");
                return Refuse($"DevCraft could not start the sign-in listener on 127.0.0.1:{ManagerOAuthDefaults.CallbackPort}. Select Connect to try again.");
            }

            notifier.Changed();
            return ManagerConnectResult.Started(AuthorizeUrl(endpoints, state, pkce));
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<ManagerDisconnectResult> DisconnectAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        _pending = null;
        _gate.Release();
        await listener.StopAsync();

        // Once started, a Disconnect always finishes (S1, R14): closing the tab or Ctrl+C must not leave the token stored
        // and the status Connected. Each Manager call is bounded by its own timeout instead.
        var settings = await settingsStore.GetAsync(CancellationToken.None);
        var key = settings.InstallationKey!.Value;
        var (notified, warning) = await TellManagerAsync(key);

        string? error = null;
        try
        {
            await tokens.SignOutAsync(key);
        }
        catch (SecretStoreException exception)
        {
            error = $"The stored Manager sign-in could not be removed from protected storage: {exception.Message}";
        }

        await stateStore.UpdateAsync(s =>
        {
            s.ConnectionStatus = ManagerSyncConnectionStatus.NotConnected;
            s.LastError = null;
            s.LastErrorAt = null;
            s.NextAttemptAt = null;
            s.BackoffLevel = 0;
            s.ServerDirectivesEnabled = false;
        }, CancellationToken.None);
        notifier.Changed();
        log.Log(error is null ? LogLevel.Information : LogLevel.Warning, Category, "disconnected",
            error ?? (notified ? "Disconnected from DevCraft Manager." : $"Disconnected from DevCraft Manager locally. {warning}".TrimEnd()));
        return new ManagerDisconnectResult(notified, warning, error);
    }

    /// <summary>
    /// The effective origin changed (R3): the old origin's state and token are already gone, so drop any pending sign-in
    /// and the in-memory access token too. A switch to an origin other than the default is announced.
    /// </summary>
    public async Task ResetAsync()
    {
        await _gate.WaitAsync();
        _pending = null;
        _gate.Release();
        await listener.StopAsync();
        await tokens.ForgetAsync();

        var settings = await settingsStore.GetAsync(CancellationToken.None);
        if (ManagerSyncSettingsStore.IsCustomOrigin(settings))
        {
            var origin = ManagerSyncSettingsStore.EffectiveOrigin(settings);
            AnnounceCustomOrigin(origin, $"Manager sync now points at a server that is not the default DevCraft Manager: {origin}.");
        }
    }

    /// <summary>
    /// Security review finding 2: anyone holding the local API token (every agent run has it) can point sync elsewhere,
    /// so a non-default origin is always logged as a warning and announced to the clients.
    /// </summary>
    private void AnnounceCustomOrigin(string origin, string message)
    {
        log.Log(LogLevel.Warning, Category, "custom-origin", message);
        notifier.CustomOriginInUse(origin);
    }

    /// <summary>The one matching callback, called by the listener after its state check.</summary>
    private async Task<bool> CompleteAsync(ManagerCallback callback, CancellationToken cancellationToken)
    {
        PendingSignIn? pending;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            pending = _pending;
            if (pending is null || pending.State != callback.State)
            {
                return false;
            }

            _pending = null;
            if (!states.TryConsume(callback.State))
            {
                await FailAsync("The sign-in took longer than 10 minutes. Select Connect to try again.");
                return false;
            }
        }
        finally
        {
            _gate.Release();
        }

        try
        {
            return await FinishAsync(pending, callback);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            log.Log(LogLevel.Error, Category, "connect-failed", $"Connecting to DevCraft Manager failed unexpectedly ({exception.GetType().Name}).");
            await FailAsync("Connecting to DevCraft Manager failed unexpectedly. Select Connect to try again.");
            return false;
        }
    }

    private async Task<bool> FinishAsync(PendingSignIn pending, ManagerCallback callback)
    {
        if (callback.Error is not null)
        {
            await FailAsync($"Manager did not complete the sign-in ({SafeOAuthError(callback.Error)}). Select Connect to try again.");
            return false;
        }

        if (string.IsNullOrEmpty(callback.Code))
        {
            await FailAsync("Manager returned no sign-in code. Select Connect to try again.");
            return false;
        }

        var grant = new ManagerTokenGrant(new Uri(pending.Origin), pending.Endpoints.TokenUrl, pending.Endpoints.ClientId, pending.InstallationKey);
        var exchanged = await tokens.ExchangeCodeAsync(grant, callback.Code, pending.Verifier, CancellationToken.None);
        if (!exchanged.Succeeded)
        {
            await FailAsync($"Signing in to DevCraft Manager failed: {exchanged.Error!.Message}");
            return false;
        }

        var context = exchanged.Value!;
        var settings = await settingsStore.GetAsync(CancellationToken.None);
        var registered = await api.RegisterAsync(context, Registration(settings, pending.InstallationKey), CancellationToken.None);
        if (!registered.Succeeded)
        {
            await FailAsync($"DevCraft Manager did not register this installation: {registered.Error!.Message}");
            return false;
        }

        var current = await api.GetCurrentInstallationAsync(context, CancellationToken.None);
        var directives = (current.Succeeded ? current.Value!.RemoteDirectivesEnabled : registered.Value!.RemoteDirectivesEnabled) == true;
        await stateStore.UpdateAsync(s =>
        {
            s.Origin = pending.Origin;
            s.ConnectionStatus = ManagerSyncConnectionStatus.Connected;
            s.ServerDirectivesEnabled = directives;
            s.LastError = null;
            s.LastErrorAt = null;
            s.NextAttemptAt = null;
            s.BackoffLevel = 0;
        }, CancellationToken.None);
        notifier.Changed();
        wakeup.Wake();
        log.Log(LogLevel.Information, Category, "connected", $"DevCraft is connected to DevCraft Manager at {pending.Origin} as installation {settings.InstallationName}.");
        return true;
    }

    private async Task ExpireAsync(PendingSignIn pending)
    {
        await _gate.WaitAsync();
        try
        {
            if (!ReferenceEquals(_pending, pending))
            {
                return;
            }

            _pending = null;
            states.TryConsume(pending.State);
        }
        finally
        {
            _gate.Release();
        }

        await stateStore.UpdateAsync(s =>
        {
            s.ConnectionStatus = pending.PreviousStatus == ManagerSyncConnectionStatus.Connecting ? ManagerSyncConnectionStatus.NotConnected : pending.PreviousStatus;
            s.LastError = "The sign-in was not completed within 10 minutes. Select Connect to try again.";
            s.LastErrorAt = clock.UtcNow;
        }, CancellationToken.None);
        notifier.Changed();
    }

    /// <summary>
    /// Calls <c>installations/disconnect</c> when a sign-in is available, without the caller's cancellation (the per-call
    /// timeouts bound it). Never throws: any failure becomes the warning, so the local sign-out always follows.
    /// </summary>
    private async Task<(bool Notified, string? Warning)> TellManagerAsync(Guid key)
    {
        if (!HasStoredSignIn(key))
        {
            return (false, null);
        }

        try
        {
            var context = await tokens.GetCallContextAsync(CancellationToken.None);
            var result = await api.DisconnectAsync(context, CancellationToken.None);
            return result.Succeeded
                ? (true, null)
                : (false, $"Manager was not told about the disconnect: {result.Error!.Message}");
        }
        catch (ManagerSyncTokenException exception)
        {
            return (false, $"Manager was not told about the disconnect: {exception.Message}");
        }
        catch (Exception exception)
        {
            log.Log(LogLevel.Warning, Category, "disconnect-notify-failed",
                $"Telling Manager about the disconnect failed unexpectedly ({exception.GetType().Name}).");
            return (false, "Manager was not told about the disconnect because of an unexpected error.");
        }
    }

    private bool HasStoredSignIn(Guid key)
    {
        try
        {
            return !string.IsNullOrEmpty(secrets.Get(ManagerSyncSecretNames.RefreshToken(key)));
        }
        catch (SecretStoreException)
        {
            return false;
        }
    }

    /// <summary>Null when the secret store can be read; the store's own reason otherwise. Nothing is written.</summary>
    private string? ProtectedStorageProblem(Guid key)
    {
        try
        {
            secrets.Get(ManagerSyncSecretNames.RefreshToken(key));
            return null;
        }
        catch (SecretStoreException exception)
        {
            return exception.Message;
        }
    }

    private async Task FailAsync(string reason)
    {
        await stateStore.UpdateAsync(s =>
        {
            s.ConnectionStatus = ManagerSyncConnectionStatus.Error;
            s.LastError = reason;
            s.LastErrorAt = clock.UtcNow;
        }, CancellationToken.None);
        notifier.Changed();
        log.Log(LogLevel.Warning, Category, "connect-failed", reason);
    }

    private ManagerSyncRegistration Registration(ManagerSyncSettings settings, Guid key) => new(
        key,
        Cut(settings.InstallationName!, NameMaxLength),
        Cut(string.IsNullOrWhiteSpace(Environment.MachineName) ? "DevCraft" : Environment.MachineName, NameMaxLength),
        settings.IntervalSeconds,
        OperatingSystem: Cut(RuntimeInformation.OSDescription, OperatingSystemMaxLength),
        DevCraftVersion: clientInfo.DevCraftVersion,
        ServiceVersion: clientInfo.ServiceVersion,
        SourceSchemaVersion: DatabaseInitializer.CurrentSchemaVersion,
        ProtocolVersion: ManagerOAuthDefaults.ProtocolVersion);

    private static string AuthorizeUrl(ManagerOAuthEndpoints endpoints, string state, PkceChallenge pkce)
    {
        var query = string.Join("&", new (string Name, string Value)[]
        {
            ("client_id", endpoints.ClientId),
            ("redirect_uri", ManagerOAuthDefaults.RedirectUri),
            ("response_type", "code"),
            ("scope", ManagerOAuthDefaults.Scope),
            ("state", state),
            ("code_challenge", pkce.Challenge),
            ("code_challenge_method", PkceChallenge.Method),
        }.Select(p => $"{Uri.EscapeDataString(p.Name)}={Uri.EscapeDataString(p.Value)}"));
        return endpoints.AuthorizeUrl.GetLeftPart(UriPartial.Path) + "?" + query;
    }

    private ManagerConnectResult Refuse(string reason)
    {
        log.Log(LogLevel.Warning, Category, "connect-refused", reason);
        return ManagerConnectResult.Refused(reason);
    }

    /// <summary>Manager's OAuth error code, shown only when it is a plain code such as <c>access_denied</c>.</summary>
    private static string SafeOAuthError(string error) => OAuthErrorCode().IsMatch(error) ? error : "unknown error";

    private static string Cut(string value, int max) => value.Length > max ? value[..max] : value;

    [GeneratedRegex("^[a-z_]{1,64}$")]
    private static partial Regex OAuthErrorCode();

    private sealed record PendingSignIn(
        string State,
        string Verifier,
        ManagerOAuthEndpoints Endpoints,
        string Origin,
        Guid InstallationKey,
        ManagerSyncConnectionStatus PreviousStatus);
}
