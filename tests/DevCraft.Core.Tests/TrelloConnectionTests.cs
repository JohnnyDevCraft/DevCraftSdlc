using DevCraft.Core.Secrets;
using DevCraft.Core.Watchers;

namespace DevCraft.Core.Tests;

internal sealed class MemorySecretStore : ISecretStore
{
    public Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);
    public bool Unavailable { get; set; }

    public string? Get(string name) => Unavailable ? throw new SecretStoreException("keychain locked") : Values.GetValueOrDefault(name);

    public void Set(string name, string value)
    {
        if (Unavailable)
        {
            throw new SecretStoreException("keychain locked");
        }

        Values[name] = value;
    }

    public void Delete(string name) => Values.Remove(name);
}

internal sealed class FakeTrelloApiFactory(FakeTrelloApi api) : ITrelloApiFactory
{
    public List<(string Key, string Token)> Created { get; } = [];

    public ITrelloApi Create(string key, string token)
    {
        Created.Add((key, token));
        return api;
    }
}

public class TrelloConnectionTests
{
    private const string Key = "0123456789abcdef0123456789abcdef";
    private const string Token = "ATTA0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string Callback = "http://127.0.0.1:5517";

    private readonly MemorySecretStore _secrets = new();
    private readonly FakeTrelloApi _api = new();
    private readonly FakeClock _clock = new();

    private TrelloConnection Connection() => new(_secrets, new FakeTrelloApiFactory(_api), _clock);

    private static string StateOf(string authorizeUrl)
    {
        var returnUrl = Uri.UnescapeDataString(authorizeUrl.Split("return_url=")[1].Split('&')[0]);
        return returnUrl[(returnUrl.LastIndexOf('/') + 1)..];
    }

    [Fact]
    public void Start_WithoutKey_AsksForOne()
    {
        var result = Connection().Start(null, Callback);

        Assert.False(result.Ok);
        Assert.Contains("API key", result.Error);
    }

    [Fact]
    public void Start_WithKey_SavesKeyAndReturnsTrelloAuthorizeUrl()
    {
        var result = Connection().Start(Key, Callback);

        Assert.True(result.Ok, result.Error);
        Assert.Equal(Key, _secrets.Values[TrelloConnection.ApiKeySecret]);
        Assert.StartsWith("https://trello.com/1/authorize?", result.AuthorizeUrl);
        Assert.Contains($"key={Key}", result.AuthorizeUrl);
        Assert.Contains("response_type=token", result.AuthorizeUrl);
        Assert.Contains("scope=read%2Cwrite", result.AuthorizeUrl);
        Assert.Contains("expiration=never", result.AuthorizeUrl);
        Assert.Contains("callback_method=fragment", result.AuthorizeUrl);
        Assert.Contains(Uri.EscapeDataString(Callback + "/trello/callback/"), result.AuthorizeUrl);
        Assert.Equal(32, StateOf(result.AuthorizeUrl!).Length);
    }

    [Fact]
    public void Start_SavedKey_IsReused()
    {
        _secrets.Values[TrelloConnection.ApiKeySecret] = Key;

        var result = Connection().Start(null, Callback);

        Assert.True(result.Ok, result.Error);
        Assert.Contains($"key={Key}", result.AuthorizeUrl);
    }

    [Theory]
    [InlineData("short")]
    [InlineData("0123456789abcdef0123456789abcdef&x=1")]
    [InlineData("0123456789abcdef 0123456789abcdef")]
    public void Start_MalformedKey_IsRejectedAndNotSaved(string key)
    {
        var result = Connection().Start(key, Callback);

        Assert.False(result.Ok);
        Assert.Empty(_secrets.Values);
    }

    [Fact]
    public async Task Complete_ValidStateAndToken_ChecksWithTrelloAndSavesToken()
    {
        var connection = Connection();
        var state = StateOf(connection.Start(Key, Callback).AuthorizeUrl!);

        var result = await connection.CompleteAsync(state, Token);

        Assert.True(result.Ok, result.Error);
        Assert.Equal(Token, _secrets.Values[TrelloConnection.TokenSecret]);
        var status = await connection.StatusAsync();
        Assert.True(status.Connected);
        Assert.True(status.HasApiKey);
        Assert.Equal("operator", status.Username);
    }

    [Fact]
    public async Task Complete_StateIsSingleUse()
    {
        var connection = Connection();
        var state = StateOf(connection.Start(Key, Callback).AuthorizeUrl!);
        await connection.CompleteAsync(state, Token);

        var second = await connection.CompleteAsync(state, Token);

        Assert.False(second.Ok);
    }

    [Fact]
    public async Task Complete_UnknownState_IsRejected()
    {
        var connection = Connection();
        connection.Start(Key, Callback);

        var result = await connection.CompleteAsync("ffffffffffffffffffffffffffffffff", Token);

        Assert.False(result.Ok);
        Assert.False(_secrets.Values.ContainsKey(TrelloConnection.TokenSecret));
    }

    [Fact]
    public async Task Complete_ExpiredState_IsRejected()
    {
        var connection = Connection();
        var state = StateOf(connection.Start(Key, Callback).AuthorizeUrl!);
        _clock.Advance(TrelloConnection.StateLifetime + TimeSpan.FromSeconds(1));

        var result = await connection.CompleteAsync(state, Token);

        Assert.False(result.Ok);
        Assert.Contains("expired", result.Error);
    }

    [Fact]
    public async Task Complete_TokenTrelloRejects_IsNotSaved()
    {
        _api.RejectToken = true;
        var connection = Connection();
        var state = StateOf(connection.Start(Key, Callback).AuthorizeUrl!);

        var result = await connection.CompleteAsync(state, Token);

        Assert.False(result.Ok);
        Assert.False(_secrets.Values.ContainsKey(TrelloConnection.TokenSecret));
    }

    [Theory]
    [InlineData("")]
    [InlineData("ATTA<script>")]
    public async Task Complete_MalformedToken_IsRejected(string token)
    {
        var connection = Connection();
        var state = StateOf(connection.Start(Key, Callback).AuthorizeUrl!);

        var result = await connection.CompleteAsync(state, token);

        Assert.False(result.Ok);
        Assert.False(_secrets.Values.ContainsKey(TrelloConnection.TokenSecret));
    }

    [Fact]
    public async Task Status_NothingSaved_IsNotConnected()
    {
        var status = await Connection().StatusAsync();

        Assert.False(status.HasApiKey);
        Assert.False(status.Connected);
        Assert.Null(status.Error);
    }

    [Fact]
    public async Task Status_SavedTokenRejected_ReportsNotConnected()
    {
        _secrets.Values[TrelloConnection.ApiKeySecret] = Key;
        _secrets.Values[TrelloConnection.TokenSecret] = Token;
        _api.RejectToken = true;

        var status = await Connection().StatusAsync();

        Assert.False(status.Connected);
        Assert.Contains("401", status.Error);
    }

    [Fact]
    public async Task Status_KeychainUnavailable_ReportsError()
    {
        _secrets.Unavailable = true;

        var status = await Connection().StatusAsync();

        Assert.False(status.Connected);
        Assert.Contains("keychain locked", status.Error);
    }

    [Fact]
    public void Api_UsesSavedKeyAndToken()
    {
        _secrets.Values[TrelloConnection.ApiKeySecret] = Key;
        _secrets.Values[TrelloConnection.TokenSecret] = Token;
        var factory = new FakeTrelloApiFactory(_api);

        var api = new TrelloConnection(_secrets, factory, _clock).Api();

        Assert.NotNull(api);
        Assert.Equal([(Key, Token)], factory.Created);
    }

    [Fact]
    public void Api_NotConnected_IsNull()
    {
        _secrets.Values[TrelloConnection.ApiKeySecret] = Key;

        Assert.Null(Connection().Api());
    }

    [Fact]
    public void Disconnect_RemovesTokenKeepsKey()
    {
        _secrets.Values[TrelloConnection.ApiKeySecret] = Key;
        _secrets.Values[TrelloConnection.TokenSecret] = Token;

        Connection().Disconnect();

        Assert.True(_secrets.Values.ContainsKey(TrelloConnection.ApiKeySecret));
        Assert.False(_secrets.Values.ContainsKey(TrelloConnection.TokenSecret));
    }
}
