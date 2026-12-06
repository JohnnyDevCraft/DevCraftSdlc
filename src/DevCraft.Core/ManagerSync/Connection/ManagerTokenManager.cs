using DevCraft.Core.Logging;
using DevCraft.Core.ManagerSync.Api;
using DevCraft.Core.Secrets;

namespace DevCraft.Core.ManagerSync.Connection;

/// <summary>
/// Keeps the Manager grant alive without the UI (TASK-073, R11 to R13). Only the refresh token is stored, in the OS
/// secret store under <see cref="ManagerSyncSecretNames.RefreshToken"/>; the access token stays in memory. One token call
/// at a time: a refresh happens within <see cref="RefreshMargin"/> of expiry or after a 401, the rotated refresh token is
/// saved before the new access token is handed out, and a token call is never retried automatically. Only an OAuth
/// refusal (<c>invalid_grant</c>, and <c>invalid_client</c> as the documented exception) ends the grant; a 5xx, any other
/// 4xx, a timeout or a throttle backs off.
/// Every token, code and verifier is registered with the log redactor the moment it is seen (R15).
/// </summary>
public sealed class ManagerTokenManager(
    IManagerSyncApi api,
    ISecretStore secrets,
    ILogSecretRegistry logSecrets,
    IManagerGrantStore grants,
    IClock clock) : IManagerAccessTokenProvider
{
    public static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan FirstBackoff = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(15);

    private const string RevokedMessage = "The Manager sign-in is no longer valid. Connect to DevCraft Manager again.";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private ManagerTokenGrant? _grant;
    private string? _accessToken;
    private DateTime _expiresAt;
    private int _failures;
    private DateTime? _retryAfter;
    private ManagerSyncTokenException? _lastFailure;

    /// <summary>
    /// Exchanges the sign-in code (form-encoded, with the same redirect URI). On success the refresh token is already
    /// saved and the returned context carries the in-memory access token. Nothing is retried.
    /// </summary>
    public async Task<ManagerSyncResult<ManagerSyncCallContext>> ExchangeCodeAsync(
        ManagerTokenGrant grant, string code, string verifier, CancellationToken cancellationToken = default)
    {
        logSecrets.Register(code);
        logSecrets.Register(verifier);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            ForgetCore();
            // Never the caller's token (S3): only the 60 s token timeout ends a sent token call, so its answer is never dropped.
            var result = await api.ExchangeCodeAsync(
                new ManagerSyncCodeExchange(grant.TokenUrl, grant.ClientId, code, verifier, ManagerOAuthDefaults.RedirectUri), CancellationToken.None);
            if (!result.Succeeded)
            {
                return ManagerSyncResult<ManagerSyncCallContext>.Failure(result.Error!);
            }

            var tokens = result.Value!;
            if (string.IsNullOrEmpty(tokens.RefreshToken))
            {
                logSecrets.Register(tokens.AccessToken);
                return Failure(ManagerSyncErrorKind.ReconnectRequired, "Manager did not return a refresh token, so DevCraft cannot stay signed in.");
            }

            try
            {
                Accept(grant, tokens);
            }
            catch (ManagerSyncTokenException exception)
            {
                return Failure(exception.Kind, exception.Message);
            }

            return ManagerSyncResult<ManagerSyncCallContext>.Success(Context(), 200);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return HasFreshToken() ? _accessToken! : await RefreshCoreAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<string> RefreshAfterUnauthorizedAsync(CancellationToken cancellationToken)
    {
        var rejected = Volatile.Read(ref _accessToken);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            // Another caller already refreshed after the same 401: share its token.
            return _accessToken is not null && _accessToken != rejected && HasFreshToken()
                ? _accessToken
                : await RefreshCoreAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// The current call context (origin, access token, installation key) for an authenticated Manager call. Built in the
    /// same gated section as any refresh, so a concurrent Forget or Sign Out cannot leave it half empty (N5).
    /// </summary>
    public async Task<ManagerSyncCallContext> GetCallContextAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!HasFreshToken())
            {
                await RefreshCoreAsync(cancellationToken);
            }

            return Context();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Drops the in-memory access token and grant (origin change, new sign-in). The stored refresh token stays.</summary>
    public async Task ForgetAsync()
    {
        await _gate.WaitAsync();
        try
        {
            ForgetCore();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Drops the in-memory access token and deletes this installation's stored refresh token, and only that one (A16).
    /// Throws <see cref="SecretStoreException"/> when the store refuses; the in-memory token is gone either way (R14).
    /// </summary>
    public async Task SignOutAsync(Guid installationKey)
    {
        await _gate.WaitAsync();
        try
        {
            ForgetCore();
            secrets.Delete(ManagerSyncSecretNames.RefreshToken(installationKey));
        }
        finally
        {
            _gate.Release();
        }
    }

    private bool HasFreshToken() => _accessToken is not null && clock.UtcNow < _expiresAt - RefreshMargin;

    /// <summary>One refresh, called with the gate held. Never retried; failures other than an OAuth refusal back off.</summary>
    private async Task<string> RefreshCoreAsync(CancellationToken cancellationToken)
    {
        if (_retryAfter is { } retryAfter && clock.UtcNow < retryAfter && _lastFailure is not null)
        {
            throw _lastFailure;
        }

        var hadGrant = false;
        try
        {
            _grant ??= await grants.LoadAsync(cancellationToken);
            var grant = _grant;
            hadGrant = true;
            var refreshToken = ReadRefreshToken(grant);
            // Never the caller's token (S3, R12): Passport revokes the old refresh token as soon as it reads the request, so
            // dropping the answer on shutdown would lose the rotated one. The 60 s token timeout bounds the wait.
            var result = await api.RefreshTokenAsync(new ManagerSyncTokenRefresh(grant.TokenUrl, grant.ClientId, refreshToken), CancellationToken.None);
            if (!result.Succeeded)
            {
                throw result.Error!.Kind is ManagerSyncErrorKind.InvalidGrant or ManagerSyncErrorKind.OAuthRejected
                    ? new ManagerSyncTokenException(ManagerSyncErrorKind.ReconnectRequired, RevokedMessage)
                    : new ManagerSyncTokenException(ManagerSyncErrorKind.ServerFailure, $"Manager could not refresh the sign-in: {result.Error.Message}");
            }

            Accept(grant, result.Value!);
            _failures = 0;
            _retryAfter = null;
            _lastFailure = null;
            return _accessToken!;
        }
        catch (ManagerSyncTokenException exception) when (exception.Kind == ManagerSyncErrorKind.ReconnectRequired)
        {
            // The grant is gone (refused, missing or its rotation could not be saved): stop sync until the operator connects again.
            ForgetCore();
            if (hadGrant)
            {
                await grants.MarkReconnectRequiredAsync(exception.Message, CancellationToken.None);
            }

            throw;
        }
        catch (ManagerSyncTokenException exception)
        {
            _failures++;
            var delay = TimeSpan.FromTicks(Math.Min(MaxBackoff.Ticks, FirstBackoff.Ticks * (1L << Math.Min(_failures - 1, 20))));
            _retryAfter = clock.UtcNow + delay;
            _lastFailure = exception;
            throw;
        }
    }

    private string ReadRefreshToken(ManagerTokenGrant grant)
    {
        string? token;
        try
        {
            token = secrets.Get(ManagerSyncSecretNames.RefreshToken(grant.InstallationKey));
        }
        catch (SecretStoreException exception)
        {
            throw new ManagerSyncTokenException(ManagerSyncErrorKind.ServerFailure, $"The stored Manager sign-in could not be read: {exception.Message}");
        }

        if (string.IsNullOrEmpty(token))
        {
            throw new ManagerSyncTokenException(ManagerSyncErrorKind.ReconnectRequired, "No Manager sign-in is stored. Connect to DevCraft Manager.");
        }

        logSecrets.Register(token);
        return token;
    }

    /// <summary>Saves the rotated refresh token first (R12), then keeps the access token in memory. Throws when the store refuses.</summary>
    private void Accept(ManagerTokenGrant grant, ManagerSyncTokenResponse tokens)
    {
        logSecrets.Register(tokens.AccessToken);
        if (!string.IsNullOrEmpty(tokens.RefreshToken))
        {
            logSecrets.Register(tokens.RefreshToken);
            try
            {
                secrets.Set(ManagerSyncSecretNames.RefreshToken(grant.InstallationKey), tokens.RefreshToken);
            }
            catch (SecretStoreException exception)
            {
                ForgetCore();
                throw new ManagerSyncTokenException(ManagerSyncErrorKind.ReconnectRequired,
                    $"The Manager sign-in could not be saved in protected storage: {exception.Message}");
            }
        }

        _grant = grant;
        _accessToken = tokens.AccessToken;
        _expiresAt = clock.UtcNow + TimeSpan.FromSeconds(Math.Max(0, tokens.ExpiresIn));
    }

    private ManagerSyncCallContext Context() => new(_grant!.Origin, _accessToken!, _grant.InstallationKey);

    private void ForgetCore()
    {
        _grant = null;
        _accessToken = null;
        _expiresAt = default;
        _failures = 0;
        _retryAfter = null;
        _lastFailure = null;
    }

    private static ManagerSyncResult<ManagerSyncCallContext> Failure(ManagerSyncErrorKind kind, string message) =>
        ManagerSyncResult<ManagerSyncCallContext>.Failure(new ManagerSyncError(kind, null, message));
}
