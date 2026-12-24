using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Xunit;

namespace BiznetX.Customer.Tests;

public sealed class UnsubscribeWebhookTests
{
    [Fact]
    public void Verification_binds_raw_bytes_headers_scope_and_five_minute_window()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var now = DateTimeOffset.UtcNow;
        var item = new UnsubscribeEvent(
            "marketing.unsubscribed",
            Guid.NewGuid(),
            Guid.NewGuid(),
            "player",
            "person@example.test",
            "footer",
            now,
            now,
            null,
            3,
            7
        );
        var body = JsonSerializer.SerializeToUtf8Bytes(
            item,
            new JsonSerializerOptions(JsonSerializerDefaults.Web)
        );
        var timestamp = now.ToUnixTimeSeconds()
            .ToString(System.Globalization.CultureInfo.InvariantCulture);
        var id = item.EventId.ToString("D");
        var signature =
            "v1="
            + Convert.ToHexString(
                HMACSHA256.HashData(
                    key.AsSpan(),
                    [.. Encoding.UTF8.GetBytes($"v1.{timestamp}.{id}."), .. body]
                )
            );
        Assert.Equal(
            item,
            UnsubscribeWebhook.Verify(
                body,
                timestamp,
                id,
                signature,
                key,
                item.WorkspaceId,
                now.AddSeconds(300)
            )
        );
        foreach (var seconds in new[] { -301, 301 })
            Assert.Null(
                UnsubscribeWebhook.Verify(
                    body,
                    timestamp,
                    id,
                    signature,
                    key,
                    item.WorkspaceId,
                    now.AddSeconds(seconds)
                )
            );
        Assert.Null(
            UnsubscribeWebhook.Verify(body, timestamp, id, signature, key, Guid.NewGuid(), now)
        );
        Assert.Null(
            UnsubscribeWebhook.Verify(
                body,
                timestamp,
                Guid.NewGuid().ToString(),
                signature,
                key,
                item.WorkspaceId,
                now
            )
        );
        Assert.Null(
            UnsubscribeWebhook.Verify(
                body,
                timestamp,
                id,
                "v1=" + new string('x', 64),
                key,
                item.WorkspaceId,
                now
            )
        );
        Assert.Null(
            UnsubscribeWebhook.Verify(
                body,
                timestamp,
                id,
                signature,
                RandomNumberGenerator.GetBytes(32),
                item.WorkspaceId,
                now
            )
        );
        Assert.Null(
            UnsubscribeWebhook.Verify(
                [.. body, 32],
                timestamp,
                id,
                signature,
                key,
                item.WorkspaceId,
                now
            )
        );
    }
}
