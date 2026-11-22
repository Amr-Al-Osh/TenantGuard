using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using TenantGuard.Api.Auth;
using TenantGuard.Api.Data;
using TenantGuard.Api.Endpoints;
using TenantGuard.Api.Tenancy;

namespace TenantGuard.Tests.Api;

public sealed class AuthorizationTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Theory]
    [InlineData("/projects")]
    [InlineData("/audit")]
    public async Task Tenant_data_needs_a_signed_in_user(string path)
    {
        var anonymous = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task Each_endpoint_checks_its_own_permission()
    {
        var viewer = await _factory.SignedInAsync("viewer@northwind.test");

        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync("/projects")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync("/projects", new ProjectRequest("Not allowed", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync("/audit")).StatusCode);
    }

    [Fact]
    public async Task A_token_signed_with_another_key_is_rejected()
    {
        var forged = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "tenantguard",
            Audience = "tenantguard",
            Subject = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                new Claim(TenantClaimTypes.TenantId, DemoData.Contoso.ToString()),
                .. Permissions.All.Select(p => new Claim(Permissions.ClaimType, p)),
            ]),
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes("an-attacker-chosen-key-0123456789abcdef")), SecurityAlgorithms.HmacSha256),
        });
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", forged);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/projects")).StatusCode);
    }

    [Fact]
    public async Task Wrong_passwords_lock_the_account_even_against_the_right_one()
    {
        var client = _factory.CreateClient();

        for (var i = 0; i < SignInService.MaxFailedAttempts; i++)
        {
            var wrong = await client.PostAsJsonAsync("/auth/sign-in", new SignInRequest("admin@contoso.test", "wrong"));
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        }

        var right = await client.PostAsJsonAsync("/auth/sign-in", new SignInRequest("admin@contoso.test", DemoData.Password));

        Assert.Equal(HttpStatusCode.Unauthorized, right.StatusCode);
    }

    [Fact]
    public async Task An_unknown_email_gets_the_same_answer_as_a_wrong_password()
    {
        var client = _factory.CreateClient();

        var unknown = await client.PostAsJsonAsync("/auth/sign-in", new SignInRequest("nobody@example.test", "whatever"));
        var wrong = await client.PostAsJsonAsync("/auth/sign-in", new SignInRequest("admin@northwind.test", "whatever"));

        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        Assert.Equal(wrong.StatusCode, unknown.StatusCode);
    }
}
