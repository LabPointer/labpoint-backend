namespace Services;

public sealed class PostQuantumJwtSettings
{
    public string Issuer { get; set; } = "labpoint-api";

    public string Audience { get; set; } = "labpoint-api";

    public string KeyId { get; set; } = "labpoint-mldsa65-v1";

    public int LifetimeMinutes { get; set; } = 15;
}
