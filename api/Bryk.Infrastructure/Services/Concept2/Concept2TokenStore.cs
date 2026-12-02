using System.Security.Cryptography;
using System.Text.Json;
using Bryk.Application.Connections.Concept2;
using Bryk.Application.Connections.Whoop;
using Microsoft.Extensions.Configuration;

namespace Bryk.Infrastructure.Services.Concept2;

public sealed class Concept2TokenStore(IConfiguration configuration, ISecretProtector protector) : IConcept2TokenStore
{
    private string FileFor(Guid athlete, string host)
    {
        var root = configuration["Concept2:TokenDirectory"] ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".bryk", "concept2");
        return Path.Combine(root, $"{host}-{athlete:N}.tokens");
    }

    public async Task<Concept2Tokens?> ReadAsync(Guid athlete, string host, CancellationToken ct)
    {
        var path = FileFor(athlete, host);
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<Concept2Tokens>(protector.Unprotect(await File.ReadAllTextAsync(path, ct)));
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or FileNotFoundException)
        {
            return null;
        }
    }

    public async Task WriteAsync(Guid athlete, string host, Concept2Tokens tokens, CancellationToken ct)
    {
        var path = FileFor(athlete, host);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            await File.WriteAllTextAsync(temp, protector.Protect(JsonSerializer.Serialize(tokens)), ct);
            File.Move(temp, path, overwrite: true);
        }
        finally { File.Delete(temp); }
    }

    public void Delete(Guid athlete, string host)
    {
        var path = FileFor(athlete, host);
        if (File.Exists(path)) File.Delete(path);
    }
}
