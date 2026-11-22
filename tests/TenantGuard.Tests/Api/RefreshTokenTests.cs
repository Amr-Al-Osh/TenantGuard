using System.Net;
using System.Net.Http.Json;
using TenantGuard.Api.Data;
using TenantGuard.Api.Endpoints;

namespace TenantGuard.Tests.Api;

public sealed class RefreshTokenTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private readonly HttpClient _client;

    public RefreshTokenTests() => _client = _factory.CreateClient();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task A_refresh_token_returns_a_new_pair_and_works_only_once()
    {
        var first = await SignInAsync();

        var second = await RefreshAsync(first.RefreshToken);
        var again = await _client.PostAsJsonAsync("/auth/refresh", new RefreshRequest(first.RefreshToken));

        Assert.NotEqual(first.RefreshToken, second.RefreshToken);
        Assert.NotEqual(first.AccessToken, second.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, again.StatusCode);
    }

    [Fact]
    public async Task Reusing_an_old_token_revokes_the_whole_family()
    {
        var stolen = await SignInAsync();
        var legitimate = await RefreshAsync(stolen.RefreshToken);

        // The attacker replays the token the user already used...
        var replay = await _client.PostAsJsonAsync("/auth/refresh", new RefreshRequest(stolen.RefreshToken));
        // ...which also ends the user's current session, because the family is compromised.
        var afterReplay = await _client.PostAsJsonAsync("/auth/refresh", new RefreshRequest(legitimate.RefreshToken));

        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, afterReplay.StatusCode);
    }

    [Fact]
    public async Task Signing_out_revokes_the_session()
    {
        var tokens = await SignInAsync();

        var signOut = await _client.PostAsJsonAsync("/auth/sign-out", new RefreshRequest(tokens.RefreshToken));
        var refresh = await _client.PostAsJsonAsync("/auth/refresh", new RefreshRequest(tokens.RefreshToken));

        Assert.Equal(HttpStatusCode.NoContent, signOut.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task Another_sign_in_is_a_separate_family()
    {
        var phone = await SignInAsync();
        var laptop = await SignInAsync();
        await RefreshAsync(phone.RefreshToken);

        await _client.PostAsJsonAsync("/auth/refresh", new RefreshRequest(phone.RefreshToken));

        // Reuse on the phone's family leaves the laptop signed in.
        var laptopRefresh = await _client.PostAsJsonAsync("/auth/refresh", new RefreshRequest(laptop.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, laptopRefresh.StatusCode);
    }

    [Fact]
    public async Task An_unknown_token_is_rejected()
    {
        var response = await _client.PostAsJsonAsync("/auth/refresh", new RefreshRequest("not-a-real-token"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task<TokenResponse> SignInAsync()
    {
        var response = await _client.PostAsJsonAsync("/auth/sign-in", new SignInRequest("admin@northwind.test", DemoData.Password));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<TokenResponse>())!;
    }

    private async Task<TokenResponse> RefreshAsync(string refreshToken)
    {
        var response = await _client.PostAsJsonAsync("/auth/refresh", new RefreshRequest(refreshToken));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<TokenResponse>())!;
    }
}
