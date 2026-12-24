using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BiznetX.Customer;

public sealed record UnsubscribeEvent(
    string Type,
    Guid WorkspaceId,
    Guid EventId,
    string CustomerId,
    string Email,
    string Source,
    DateTimeOffset OccurredAt,
    DateTimeOffset RecordedAt,
    [property: JsonRequired] long? ConsentContextRevision,
    [property: JsonRequired] long? ConsentSourceVersion,
    long UnsubscribeVersion
);

public static class UnsubscribeWebhook
{
    // Verify an individual delivery. The receiver must also commit a unique (workspace, event) inbox entry.
    public static UnsubscribeEvent? Verify(
        ReadOnlySpan<byte> body,
        string? timestamp,
        string? eventId,
        string? signature,
        ReadOnlySpan<byte> signingKey,
        Guid workspaceId,
        DateTimeOffset now
    )
    {
        if (
            body.Length is 0 or > 65536
            || signingKey.Length != 32
            || workspaceId == Guid.Empty
            || timestamp is not { Length: > 0 and <= 12 }
            || !long.TryParse(
                timestamp,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var seconds
            )
            || Math.Abs(now.ToUnixTimeSeconds() - seconds) > 300
            || !Guid.TryParseExact(eventId, "D", out var id)
            || id == Guid.Empty
            || signature is not { Length: 67 }
            || !signature.StartsWith("v1=", StringComparison.Ordinal)
        )
            return null;
        using var mac = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, signingKey);
        mac.AppendData(Encoding.ASCII.GetBytes($"v1.{timestamp}.{eventId}."));
        mac.AppendData(body);
        try
        {
            if (
                !CryptographicOperations.FixedTimeEquals(
                    mac.GetHashAndReset(),
                    Convert.FromHexString(signature.AsSpan(3))
                )
            )
                return null;
            var data = JsonSerializer.Deserialize<UnsubscribeEvent>(body, Options);
            return
                data
                    is {
                        Type: "marketing.unsubscribed",
                        Source: "footer" or "one_click" or "provider",
                        UnsubscribeVersion: > 0
                    }
                && data.EventId == id
                && data.WorkspaceId == workspaceId
                && data.OccurredAt != default
                && data.RecordedAt != default
                && !string.IsNullOrWhiteSpace(data.CustomerId)
                && !string.IsNullOrWhiteSpace(data.Email)
                && data.ConsentContextRevision is not <= 0
                && data.ConsentSourceVersion is not <= 0
                ? data
                : null;
        }
        catch (FormatException)
        {
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}
