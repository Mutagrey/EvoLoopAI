using System.Security.Cryptography;
using System.Text;

namespace Agent.Core.Server;

public static class LocalServerTokenValidator
{
    public static bool IsValid(string? localAgentTokenHeader, string? authorizationHeader, string expectedToken)
    {
        if (string.IsNullOrWhiteSpace(expectedToken))
        {
            return false;
        }

        if (MatchesToken(localAgentTokenHeader, expectedToken))
        {
            return true;
        }

        const string bearerPrefix = "Bearer ";
        if (authorizationHeader is null
            || !authorizationHeader.StartsWith(bearerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return MatchesToken(authorizationHeader[bearerPrefix.Length..], expectedToken);
    }

    private static bool MatchesToken(string? candidate, string expectedToken)
    {
        if (string.IsNullOrWhiteSpace(candidate))
        {
            return false;
        }

        var candidateBytes = Encoding.UTF8.GetBytes(candidate.Trim());
        var expectedBytes = Encoding.UTF8.GetBytes(expectedToken);

        return candidateBytes.Length == expectedBytes.Length
               && CryptographicOperations.FixedTimeEquals(candidateBytes, expectedBytes);
    }
}
