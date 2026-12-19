namespace EventGO.Infrastructure.Storage;

public sealed class MinioOptions
{
    public const string SectionName = "Minio";

    public string Endpoint { get; set; } = "localhost:9000";

    public string AccessKey { get; set; } = "minioadmin";

    public string SecretKey { get; set; } = "minioadmin";

    public string BucketName { get; set; } = "eventgo-media";

    public bool UseSsl { get; set; }

    public string NormalizedEndpoint
    {
        get
        {
            var raw = Endpoint.Trim();
            if (Uri.TryCreate(raw, UriKind.Absolute, out var uri)
                && !string.IsNullOrWhiteSpace(uri.Host))
            {
                return uri.IsDefaultPort ? uri.Host : $"{uri.Host}:{uri.Port}";
            }

            return raw.TrimEnd('/');
        }
    }

    public bool EffectiveUseSsl
    {
        get
        {
            var raw = Endpoint.Trim();
            if (raw.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (raw.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return UseSsl;
        }
    }
}
