using System.IO;
using System.Text.Json;

namespace ClaudeFuel.Services;

/// <summary>
/// Última leitura de uso que o Claude Desktop gravou em plan-usage-history.json. Enquanto
/// está aberto, ele anota ali as porcentagens a cada ~15 minutos. Serve de reserva quando
/// não há login válido do Claude Code; não envolve nenhum token.
///
/// Formato: { "version": 2, "samples": [ { "t": 1798724117738, "org": "...", "u": { "fh": 42, "sd": 78 } } ] }
/// (fh = janela de 5 horas, sd = semanal). Não informa os horários de reinício.
/// </summary>
public sealed record DesktopUsage(DateTimeOffset At, string? OrganizationId, double? FiveHour, double? Weekly)
{
    public const string FileName = "plan-usage-history.json";

    /// <summary>Duas anotações perdidas: o Claude Desktop foi fechado ou parou de atualizar.</summary>
    static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(30);

    public bool IsRecent => DateTimeOffset.UtcNow - At <= MaxAge;

    /// <summary>Pastas de dados existentes: a normal e a redirecionada da versão MSIX.</summary>
    public static IReadOnlyList<string> Directories()
    {
        var found = new List<string>();
        try
        {
            var roaming = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Claude");
            if (Directory.Exists(roaming)) found.Add(roaming);

            var packages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
            if (Directory.Exists(packages))
                found.AddRange(Directory.EnumerateDirectories(packages, "Claude_*")
                    .Select(p => Path.Combine(p, "LocalCache", "Roaming", "Claude"))
                    .Where(Directory.Exists));
        }
        catch (Exception ex)
        {
            Log.Error(ex, "procurar o Claude Desktop");
        }
        return found;
    }

    /// <summary>A leitura mais nova entre as pastas; null se não houver nenhuma.</summary>
    public static DesktopUsage? TryRead() =>
        Directories().Select(d => TryRead(Path.Combine(d, FileName))).OfType<DesktopUsage>().MaxBy(u => u.At);

    internal static DesktopUsage? TryRead(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var doc = JsonDocument.Parse(stream);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("samples", out var samples) || samples.ValueKind != JsonValueKind.Array)
                return null;
            return samples.EnumerateArray().Select(ParseSample).OfType<DesktopUsage>().MaxBy(u => u.At);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "ler uso do Claude Desktop");
            return null;
        }
    }

    static DesktopUsage? ParseSample(JsonElement s)
    {
        if (s.ValueKind != JsonValueKind.Object
            || !s.TryGetProperty("t", out var t) || t.ValueKind != JsonValueKind.Number || !t.TryGetInt64(out var ms)
            || !s.TryGetProperty("u", out var u) || u.ValueKind != JsonValueKind.Object)
            return null;

        double? Percent(string name) =>
            u.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

        double? five = Percent("fh"), weekly = Percent("sd");
        if (five is null && weekly is null) return null;
        var org = s.TryGetProperty("org", out var o) && o.ValueKind == JsonValueKind.String ? o.GetString() : null;
        return new DesktopUsage(DateTimeOffset.FromUnixTimeMilliseconds(ms), org, five, weekly);
    }
}
