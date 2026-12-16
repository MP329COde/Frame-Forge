using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace FrameForge.Server.Persistence;

public sealed class ServerAccessKeyStore(IDbContextFactory<ServerDbContext> contextFactory)
{
    private static readonly string[] SupportedScopes = ["read", "write"];

    public async Task<CreatedAccessKey> CreateAsync(
        string name,
        IReadOnlyCollection<string> scopes,
        DateTime? expiresAtUtc,
        CancellationToken cancellationToken = default)
    {
        var normalizedName = name.Trim();
        if (normalizedName.Length is 0 or > 100)
        {
            throw new ArgumentException("Le nom doit contenir entre 1 et 100 caractères.", nameof(name));
        }

        var normalizedScopes = NormalizeScopes(scopes);
        var now = DateTime.UtcNow;
        if (expiresAtUtc is not null)
        {
            if (expiresAtUtc.Value.Kind == DateTimeKind.Unspecified)
            {
                throw new ArgumentException("L'expiration doit inclure un fuseau horaire.", nameof(expiresAtUtc));
            }

            expiresAtUtc = expiresAtUtc.Value.ToUniversalTime();
            if (expiresAtUtc <= now)
            {
                throw new ArgumentException("L'expiration doit être dans le futur.", nameof(expiresAtUtc));
            }
        }

        var id = Guid.NewGuid().ToString("N");
        var secretBytes = RandomNumberGenerator.GetBytes(32);
        var secret = Convert.ToBase64String(secretBytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var token = $"ffk_{id}.{secret}";
        var key = new ServerAccessKey
        {
            Id = id,
            Name = normalizedName,
            TokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))),
            Scopes = string.Join(' ', normalizedScopes),
            CreatedAtUtc = now,
            ExpiresAtUtc = expiresAtUtc
        };

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        context.AccessKeys.Add(key);
        context.AuditEntries.Add(new ServerAuditEntry
        {
            KeyId = id,
            Action = "key.created",
            Scope = string.Join(' ', normalizedScopes),
            OccurredAtUtc = now,
            Succeeded = true
        });
        await context.SaveChangesAsync(cancellationToken);

        return new CreatedAccessKey(ToInfo(key), token);
    }

    public async Task<IReadOnlyList<AccessKeyInfo>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var keys = await context.AccessKeys.AsNoTracking()
            .OrderBy(key => key.CreatedAtUtc)
            .Select(key => new AccessKeyInfo(
                key.Id,
                key.Name,
                key.Scopes,
                key.CreatedAtUtc,
                key.ExpiresAtUtc,
                key.RevokedAtUtc))
            .ToListAsync(cancellationToken);
        context.AuditEntries.Add(new ServerAuditEntry
        {
            Action = "key.listed",
            Scope = string.Empty,
            OccurredAtUtc = DateTime.UtcNow,
            Succeeded = true
        });
        await context.SaveChangesAsync(cancellationToken);
        return keys;
    }

    public async Task<bool> RevokeAsync(string id, CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParseExact(id, "N", out var parsedId))
        {
            await using var invalidContext = await contextFactory.CreateDbContextAsync(cancellationToken);
            invalidContext.AuditEntries.Add(new ServerAuditEntry
            {
                Action = "key.revoke.failed",
                Scope = string.Empty,
                OccurredAtUtc = DateTime.UtcNow,
                Succeeded = false
            });
            await invalidContext.SaveChangesAsync(cancellationToken);
            return false;
        }

        var normalizedId = parsedId.ToString("N");
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var key = await context.AccessKeys.SingleOrDefaultAsync(
            candidate => candidate.Id == normalizedId, cancellationToken);
        var now = DateTime.UtcNow;
        var succeeded = key is not null && key.RevokedAtUtc is null;
        if (succeeded)
        {
            key!.RevokedAtUtc = now;
        }

        context.AuditEntries.Add(new ServerAuditEntry
        {
            KeyId = key?.Id,
            Action = succeeded ? "key.revoked" : "key.revoke.failed",
            Scope = key?.Scopes ?? string.Empty,
            OccurredAtUtc = now,
            Succeeded = succeeded
        });
        await context.SaveChangesAsync(cancellationToken);
        return succeeded;
    }

    public async Task<AccessCheckResult> CheckAccessAsync(
        string? token,
        string requiredScope,
        CancellationToken cancellationToken = default)
    {
        if (!SupportedScopes.Contains(requiredScope, StringComparer.Ordinal))
        {
            throw new ArgumentException("La portée demandée n'est pas prise en charge.", nameof(requiredScope));
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var keyId = ParseKeyId(token);
        var key = keyId is null
            ? null
            : await context.AccessKeys.SingleOrDefaultAsync(candidate => candidate.Id == keyId, cancellationToken);

        var now = DateTime.UtcNow;
        var validHash = key is not null && token is not null && MatchesHash(key.TokenHash, token);
        var active = validHash
            && key!.RevokedAtUtc is null
            && (key.ExpiresAtUtc is null || key.ExpiresAtUtc > now);
        var hasScope = active && key!.Scopes.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Contains(requiredScope, StringComparer.Ordinal);
        var authenticated = active;
        var succeeded = hasScope;
        var action = succeeded
            ? "authorization.allowed"
            : active
                ? "authorization.denied"
                : "authentication.failed";

        context.AuditEntries.Add(new ServerAuditEntry
        {
            KeyId = validHash ? key!.Id : null,
            Action = action,
            Scope = requiredScope,
            OccurredAtUtc = now,
            Succeeded = succeeded
        });
        await context.SaveChangesAsync(cancellationToken);
        return new AccessCheckResult(authenticated, succeeded);
    }

    private static string? ParseKeyId(string? token)
    {
        if (token is null || token.Length > 128 || !token.StartsWith("ffk_", StringComparison.Ordinal))
        {
            return null;
        }

        var separator = token.IndexOf('.');
        if (separator != 36 || !Guid.TryParseExact(token.AsSpan(4, 32), "N", out var id)
            || separator == token.Length - 1)
        {
            return null;
        }

        return id.ToString("N");
    }

    private static bool MatchesHash(string storedHash, string token)
    {
        try
        {
            var expected = Convert.FromHexString(storedHash);
            var actual = SHA256.HashData(Encoding.UTF8.GetBytes(token));
            return CryptographicOperations.FixedTimeEquals(expected, actual);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static string[] NormalizeScopes(IReadOnlyCollection<string> scopes)
    {
        var normalized = scopes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        if (normalized.Length == 0 || normalized.Any(scope => !SupportedScopes.Contains(scope, StringComparer.Ordinal)))
        {
            throw new ArgumentException("Choisissez au moins une portée parmi read et write.", nameof(scopes));
        }

        return normalized;
    }

    private static AccessKeyInfo ToInfo(ServerAccessKey key) =>
        new(key.Id, key.Name, key.Scopes, key.CreatedAtUtc, key.ExpiresAtUtc, key.RevokedAtUtc);
}

public sealed record AccessKeyInfo(
    string Id,
    string Name,
    string Scopes,
    DateTime CreatedAtUtc,
    DateTime? ExpiresAtUtc,
    DateTime? RevokedAtUtc);

public sealed record CreatedAccessKey(AccessKeyInfo Key, string Secret);

public sealed record AccessCheckResult(bool Authenticated, bool Authorized);
