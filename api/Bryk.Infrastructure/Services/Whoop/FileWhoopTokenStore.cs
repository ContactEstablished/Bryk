using System.Security.Cryptography;
using System.Text.Json;
using Bryk.Application.Connections.Whoop;
using Microsoft.Extensions.Configuration;

namespace Bryk.Infrastructure.Services.Whoop;

/// <summary>
/// Dev-grade WHOOP token store, matching the Garmin bridge's on-disk approach: one encrypted file per
/// athlete under <c>Whoop:TokenDirectory</c> (default <c>%USERPROFILE%\.bryk\whoop</c>), outside the repo.
/// Contents are encrypted through <see cref="ISecretProtector"/>, never plain JSON. Production moves
/// tokens into the database, which needs a migration and its own design review.
/// </summary>
public class FileWhoopTokenStore(IConfiguration config, ISecretProtector protector) : IWhoopTokenStore
{
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    private string TokenDirectory => config["Whoop:TokenDirectory"] is { Length: > 0 } dir
        ? dir
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".bryk", "whoop");

    private string PathFor(Guid athleteId) => Path.Combine(TokenDirectory, $"{athleteId:N}.tokens");

    public async Task<WhoopTokens?> GetAsync(Guid athleteId, CancellationToken ct = default)
    {
        var path = PathFor(athleteId);
        if (!File.Exists(path))
        {
            return null;
        }

        var protectedText = await File.ReadAllTextAsync(path, ct);
        try
        {
            return JsonSerializer.Deserialize<WhoopTokens>(protector.Unprotect(protectedText));
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException)
        {
            // Encryption keys rotated away or the file is damaged: treat as not connected, so reconnecting fixes it.
            return null;
        }
    }

    public async Task SaveAsync(Guid athleteId, WhoopTokens tokens, CancellationToken ct = default)
    {
        await _writeLock.WaitAsync(ct);
        try
        {
            Directory.CreateDirectory(TokenDirectory);
            var path = PathFor(athleteId);
            var temp = path + ".tmp";
            await File.WriteAllTextAsync(temp, protector.Protect(JsonSerializer.Serialize(tokens)), ct);
            // Replace in one step: a crash mid-write must never leave a half-written (unusable) rotated token.
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task DeleteAsync(Guid athleteId, CancellationToken ct = default)
    {
        await _writeLock.WaitAsync(ct);
        try
        {
            File.Delete(PathFor(athleteId));
        }
        finally
        {
            _writeLock.Release();
        }
    }
}
