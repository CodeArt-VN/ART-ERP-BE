namespace CA.Gateway;

public sealed class RateLimitConfig
{
    public int PermitsPerPeriod { get; set; } = 100;
    public string Period { get; set; } = "00:01:00";
    public int QueueLimit { get; set; } = 10;
}