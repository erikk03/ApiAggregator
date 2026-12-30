using System.IdentityModel.Tokens.Jwt;
using System.Text;
using ApiAggregator.Auth;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.Tokens;

namespace ApiAggregator.Tests.Auth;

public sealed class JwtTokenServiceTests
{
    private const string TestSigningKey = "TestOnly-SuperSecret-SigningKey-WithAtLeast32Chars!";

    private readonly FakeTimeProvider _timeProvider = new(new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero));

    private readonly IOptions<JwtOptions> _options = Options.Create(new JwtOptions
    {
        Issuer = "ApiAggregatorTest",
        Audience = "ApiAggregatorTestClients",
        SigningKey = TestSigningKey,
        ExpirationMinutes = 30,
        DemoUsername = "admin",
        DemoPassword = "password123"
    });

    [Fact]
    public void Authenticate_WithValidCredentials_ReturnsVerifiableJwtWithExpectedClaims()
    {
        var sut = new JwtTokenService(_options, _timeProvider);

        var response = sut.Authenticate(new TokenRequest("admin", "password123"));

        Assert.NotNull(response);
        Assert.Equal("Bearer", response.TokenType);
        Assert.Equal(_timeProvider.GetUtcNow().AddMinutes(30), response.ExpiresAt);

        var handler = new JwtSecurityTokenHandler();
        var validationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = false,
            ValidateIssuerSigningKey = true,
            ValidIssuer = "ApiAggregatorTest",
            ValidAudience = "ApiAggregatorTestClients",
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestSigningKey))
        };

        var principal = handler.ValidateToken(response.AccessToken, validationParameters, out var securityToken);
        var jwt = Assert.IsType<JwtSecurityToken>(securityToken);

        Assert.Equal("admin", jwt.Subject);
        Assert.Equal(_timeProvider.GetUtcNow().AddMinutes(30).UtcDateTime, jwt.ValidTo);
        Assert.NotNull(principal.Identity);
    }

    [Theory]
    [InlineData("admin", "wrong-password")]
    [InlineData("wrong-user", "password123")]
    [InlineData("", "")]
    public void Authenticate_WithInvalidCredentials_ReturnsNull(string username, string password)
    {
        var sut = new JwtTokenService(_options, _timeProvider);

        var response = sut.Authenticate(new TokenRequest(username, password));

        Assert.Null(response);
    }
}
