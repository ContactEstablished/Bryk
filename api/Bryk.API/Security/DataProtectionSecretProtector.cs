using Bryk.Application.Connections.Whoop;
using Microsoft.AspNetCore.DataProtection;

namespace Bryk.API.Security;

/// <summary>
/// <see cref="ISecretProtector"/> on ASP.NET Core Data Protection. Lives in the API host because Data
/// Protection ships with the ASP.NET Core shared framework, which Infrastructure does not reference. On a
/// Windows dev machine the key ring is in %LOCALAPPDATA%\ASP.NET\DataProtection-Keys, itself DPAPI-encrypted
/// to the Windows user.
/// </summary>
public class DataProtectionSecretProtector(IDataProtectionProvider provider) : ISecretProtector
{
    public const string Purpose = "Bryk.Connections.Tokens.v1";

    private readonly IDataProtector _protector = provider.CreateProtector(Purpose);

    public string Protect(string plaintext) => _protector.Protect(plaintext);

    public string Unprotect(string protectedText) => _protector.Unprotect(protectedText);
}
