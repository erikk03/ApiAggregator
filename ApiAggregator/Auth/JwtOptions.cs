namespace ApiAggregator.Auth;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; init; } = "ApiAggregator";
    public string Audience { get; init; } = "ApiAggregatorClients";
    public string SigningKey { get; init; } = string.Empty;
    public int ExpirationMinutes { get; init; } = 60;
    public string DemoUsername { get; init; } = "admin";
    public string DemoPassword { get; init; } = "password123";
}
