namespace Syncro.Persistence.Redis;

public sealed class RedisOptions
{
    public const string Section = "Redis";
    public string ConnectionString { get; set; } = "localhost:6379";
}
