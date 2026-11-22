using TenantGuard.Api.Auth;

namespace TenantGuard.Api.Endpoints;

public sealed record SignInRequest(string Email, string Password);

public sealed record TokenResponse(string AccessToken, DateTimeOffset ExpiresAt);

public static class AuthEndpoints
{
    public const string RateLimitPolicy = "auth";

    public static IEndpointRouteBuilder MapAuth(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/auth").WithTags("Auth").AllowAnonymous().RequireRateLimiting(RateLimitPolicy);

        auth.MapPost("/sign-in", async (SignInRequest request, SignInService signIn, TokenService tokens, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
            {
                return Results.Unauthorized();
            }

            var result = await signIn.SignInAsync(request.Email, request.Password, ct);
            if (result.User is null)
            {
                // The same answer for an unknown email, a wrong password and a locked account, so the
                // response never confirms that an account exists.
                return Results.Unauthorized();
            }

            var (token, expires) = tokens.CreateAccessToken(result.User);
            return Results.Ok(new TokenResponse(token, expires));
        });

        return app;
    }
}
