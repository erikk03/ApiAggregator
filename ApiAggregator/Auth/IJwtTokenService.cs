namespace ApiAggregator.Auth;

public sealed record TokenRequest(string Username, string Password);

public sealed record TokenResponse(
    string AccessToken,
    string TokenType,
    DateTimeOffset ExpiresAt);

public interface IJwtTokenService
{
    TokenResponse? Authenticate(TokenRequest request);
}
