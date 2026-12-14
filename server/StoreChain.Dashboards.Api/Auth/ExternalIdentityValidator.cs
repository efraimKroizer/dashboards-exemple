using Google.Apis.Auth;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using StoreChain.Dashboards.Api.Options;

namespace StoreChain.Dashboards.Api.Auth;

public sealed record ExternalIdentity(string Provider, string Email, string? Name);

public sealed class ExternalAuthException(string message) : Exception(message);

/// <summary>Verifies ID tokens issued by Google (Identity Services) and Microsoft (Entra ID / MSAL).</summary>
public sealed class ExternalIdentityValidator
{
    private readonly AuthOptions _options;
    private readonly ConfigurationManager<OpenIdConnectConfiguration>? _microsoftConfig;

    public ExternalIdentityValidator(IOptions<AuthOptions> options)
    {
        _options = options.Value;
        if (!string.IsNullOrWhiteSpace(_options.MicrosoftClientId))
        {
            var tenant = string.IsNullOrWhiteSpace(_options.MicrosoftTenant) ? "common" : _options.MicrosoftTenant;
            _microsoftConfig = new ConfigurationManager<OpenIdConnectConfiguration>(
                $"https://login.microsoftonline.com/{tenant}/v2.0/.well-known/openid-configuration",
                new OpenIdConnectConfigurationRetriever(),
                new HttpDocumentRetriever { RequireHttps = true });
        }
    }

    public async Task<ExternalIdentity> ValidateGoogleAsync(string credential)
    {
        if (string.IsNullOrWhiteSpace(_options.GoogleClientId))
            throw new ExternalAuthException("כניסה עם Google אינה מוגדרת בשרת");
        try
        {
            var payload = await GoogleJsonWebSignature.ValidateAsync(credential, new GoogleJsonWebSignature.ValidationSettings
            {
                Audience = new[] { _options.GoogleClientId },
            });
            if (string.IsNullOrWhiteSpace(payload.Email) || !payload.EmailVerified)
                throw new ExternalAuthException("כתובת הדוא״ל בחשבון Google אינה מאומתת");
            return new ExternalIdentity("google", payload.Email, payload.Name);
        }
        catch (InvalidJwtException ex)
        {
            throw new ExternalAuthException("אסימון Google אינו תקין: " + ex.Message);
        }
    }

    // Tenant id that issues tokens for personal Microsoft accounts (outlook.com, hotmail.com...).
    private const string PersonalAccountsTenantId = "9188040d-6c67-4c5b-b112-36a304b66dad";

    private static bool IsMultiTenant(string? tenant) =>
        string.IsNullOrWhiteSpace(tenant) || tenant.Trim().ToLowerInvariant() is "common" or "organizations" or "consumers";

    public async Task<ExternalIdentity> ValidateMicrosoftAsync(string idToken, CancellationToken ct)
    {
        if (_microsoftConfig is null)
            throw new ExternalAuthException("כניסה עם Microsoft אינה מוגדרת בשרת");

        var config = await _microsoftConfig.GetConfigurationAsync(ct);
        var multiTenant = IsMultiTenant(_options.MicrosoftTenant);
        var parameters = new TokenValidationParameters
        {
            ValidAudience = _options.MicrosoftClientId,
            IssuerSigningKeys = config.SigningKeys,
            ValidateLifetime = true,
            IssuerValidator = (issuer, token, _) =>
            {
                // Single tenant: the issuer must be exactly that tenant's issuer.
                if (!multiTenant)
                {
                    if (string.Equals(issuer, config.Issuer, StringComparison.OrdinalIgnoreCase)) return issuer;
                    throw new SecurityTokenInvalidIssuerException($"Unexpected issuer {issuer}");
                }
                // common / organizations / consumers: the issuer carries the user's own tenant id.
                var tid = (token as Microsoft.IdentityModel.JsonWebTokens.JsonWebToken)?.TryGetPayloadValue<string>("tid", out var t) == true ? t : null;
                var expected = $"https://login.microsoftonline.com/{tid}/v2.0";
                if (tid is not null && string.Equals(issuer, expected, StringComparison.OrdinalIgnoreCase)) return issuer;
                throw new SecurityTokenInvalidIssuerException($"Unexpected issuer {issuer}");
            },
        };

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(idToken, parameters);
        if (!result.IsValid)
            throw new ExternalAuthException("אסימון Microsoft אינו תקין: " + result.Exception?.Message);

        string? Claim(string type) => result.Claims.TryGetValue(type, out var v) ? v?.ToString() : null;

        string? email;
        if (!multiTenant)
        {
            // Our own tenant: its administrators control the addresses, so the sign-in name is trusted.
            email = Claim("email") ?? Claim("preferred_username") ?? Claim("upn");
        }
        else if (string.Equals(Claim("tid"), PersonalAccountsTenantId, StringComparison.OrdinalIgnoreCase))
        {
            // Personal Microsoft account: Microsoft verifies the address.
            email = Claim("email") ?? Claim("preferred_username");
        }
        else if (string.Equals(Claim("xms_edov"), "true", StringComparison.OrdinalIgnoreCase)
                 || string.Equals(Claim("xms_edov"), "1", StringComparison.OrdinalIgnoreCase))
        {
            // Another organisation's tenant: trust the e-mail only when Microsoft marks its domain as verified.
            email = Claim("email");
        }
        else
        {
            // Any tenant owner can type any address into a user's profile, so it cannot identify the user.
            throw new ExternalAuthException("לא ניתן לאמת את כתובת הדוא״ל של חשבון Microsoft זה");
        }

        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
            throw new ExternalAuthException("לא נמצאה כתובת דוא״ל בחשבון Microsoft");
        return new ExternalIdentity("microsoft", email, Claim("name"));
    }
}
