using System.IO;
using System.Text.Json;

namespace ClaudeFuel.Services;

/// <summary>
/// Login do Claude Code, lido de %USERPROFILE%\.claude\.credentials.json (ou de
/// %CLAUDE_CONFIG_DIR%, se definido). O ClaudeFuel só lê: quem renova o token é o
/// próprio Claude Code, e o arquivo é relido a cada consulta.
/// </summary>
public sealed record ClaudeCredentials(string AccessToken, DateTimeOffset? ExpiresAt, string? SubscriptionType, string? OrganizationId = null)
{
    public const string FileName = ".credentials.json";

    public static string Directory
    {
        get
        {
            var custom = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
            return !string.IsNullOrWhiteSpace(custom)
                ? custom
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
        }
    }

    public static string FilePath => Path.Combine(Directory, FileName);

    /// <summary>Expira em menos de um minuto: nem vale a pena consultar.</summary>
    public bool IsExpired => ExpiresAt is { } e && e <= DateTimeOffset.UtcNow.AddMinutes(1);

    /// <summary>"pro" → "Pro", "max" → "Max".</summary>
    public string PlanName => string.IsNullOrWhiteSpace(SubscriptionType)
        ? ""
        : char.ToUpperInvariant(SubscriptionType[0]) + SubscriptionType[1..];

    /// <summary>Lê o arquivo; null se não existir ou não tiver um login do Claude.ai.</summary>
    public static ClaudeCredentials? TryRead()
    {
        try
        {
            var path = FilePath;
            if (!File.Exists(path)) return null;

            // O Claude Code pode estar gravando o arquivo neste instante: permite leitura compartilhada.
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var doc = JsonDocument.Parse(stream);
            if (!doc.RootElement.TryGetProperty("claudeAiOauth", out var oauth) || oauth.ValueKind != JsonValueKind.Object)
                return null;

            var token = oauth.TryGetProperty("accessToken", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
            if (string.IsNullOrEmpty(token)) return null;

            DateTimeOffset? expires = oauth.TryGetProperty("expiresAt", out var e) && e.ValueKind == JsonValueKind.Number
                ? DateTimeOffset.FromUnixTimeMilliseconds(e.GetInt64())
                : null;
            var plan = oauth.TryGetProperty("subscriptionType", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;

            var org = oauth.TryGetProperty("organizationUuid", out var o) && o.ValueKind == JsonValueKind.String ? o.GetString() : null;

            return new ClaudeCredentials(token, expires, plan, org);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "ler credenciais do Claude Code");
            return null;
        }
    }

    // Nunca mostrar o token em logs.
    public override string ToString() => $"ClaudeCredentials(plan={SubscriptionType}, expires={ExpiresAt:u})";
}
