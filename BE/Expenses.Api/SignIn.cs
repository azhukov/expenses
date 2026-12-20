using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;

namespace Expenses.Api;

/// <summary>
/// Who may use the HTTP interface: a request must carry a Google ID token for an allowed address
/// (add-google-sign-in). This file reads and validates the settings; the host refuses to start on
/// anything it cannot use, because a sign-in setting that silently fell back to "open" would
/// reopen a public ledger.
/// </summary>
public static class SignIn
{
    public const string ModeKey = "Authentication:Mode";

    public const string ClientIdKey = "Authentication:Google:ClientId";

    public const string AllowedEmailsKey = "Authentication:AllowedEmails";

    /// <summary>Where Google publishes its discovery document and the keys it signs ID tokens with.</summary>
    public const string GoogleAuthority = "https://accounts.google.com";

    /// <summary>
    /// The longest a token may be past its expiry and still be accepted: a clock disagreement between
    /// this host and Google, not a longer sign-in.
    /// </summary>
    public static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(5);

    /// <summary>Google issues ID tokens under both spellings, so accepting one would refuse the other at random.</summary>
    private static readonly string[] s_googleIssuers = [GoogleAuthority, "accounts.google.com"];

    private const string GoogleMode = "Google";

    private const string OffMode = "Off";

    /// <summary>
    /// The settings the host will run with. An absent mode means Google: leaving the section out
    /// never turns sign-in off (D3).
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The mode is unknown; sign-in is off outside Development; or sign-in is required and the
    /// client ID is missing, no address is allowed, or an allowed entry is not an email address.
    /// The message names the setting or value at fault.
    /// </exception>
    public static SignInSettings Read(IConfiguration configuration, IHostEnvironment environment)
    {
        string mode = configuration[ModeKey] is { Length: > 0 } configured ? configured : GoogleMode;

        if (string.Equals(mode, OffMode, StringComparison.OrdinalIgnoreCase))
        {
            // Judged against the host's environment rather than a second setting, so that no single
            // variable can open a deployed host (D3).
            return environment.IsDevelopment()
                ? new SignInSettings(Required: false, ClientId: string.Empty, AllowedEmails: [])
                : throw new InvalidOperationException(
                    $"{ModeKey} is '{mode}', but sign-in can be switched off only in Development. This host runs in the '{environment.EnvironmentName}' environment.");
        }

        if (!string.Equals(mode, GoogleMode, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"'{mode}' under {ModeKey} is not a sign-in mode. Use '{GoogleMode}', or '{OffMode}' in Development.");
        }

        string clientId = configuration[ClientIdKey]?.Trim() ?? string.Empty;

        if (clientId.Length == 0)
        {
            throw new InvalidOperationException(
                $"Sign-in is required and no Google OAuth client ID is configured. Set {ClientIdKey}.");
        }

        string[] allowed = [.. configuration.GetSection(AllowedEmailsKey).Get<string[]>() ?? []];

        if (allowed.Length == 0)
        {
            throw new InvalidOperationException(
                $"Sign-in is required and no email address is allowed in. Set {AllowedEmailsKey} (for example {AllowedEmailsKey}:0 or Authentication__AllowedEmails__0).");
        }

        foreach (string entry in allowed)
        {
            if (!IsEmailAddress(entry))
            {
                throw new InvalidOperationException(
                    $"'{entry}' under {AllowedEmailsKey} is not an email address.");
            }
        }

        return new SignInSettings(Required: true, clientId, allowed);
    }

    /// <summary>
    /// Registers Google ID token validation and a fallback policy that admits only allowed addresses
    /// (add-google-sign-in D1). Nothing is registered when sign-in is off.
    /// </summary>
    /// <remarks>
    /// The two refusals differ on purpose. A token that is not Google's, not for this client, expired,
    /// or without a verified address fails authentication: 401, "sign in again". A valid token for
    /// an address not on the list fails authorization: 403, "this account may not use the ledger".
    /// The client renews on the first and does not on the second.
    /// </remarks>
    public static IServiceCollection AddExpensesSignIn(this IServiceCollection services, SignInSettings settings)
    {
        if (!settings.Required)
        {
            return services;
        }

        var allowed = new HashSet<string>(settings.AllowedEmails, StringComparer.OrdinalIgnoreCase);

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.Authority = GoogleAuthority;

                // Claim names stay as Google wrote them ("email", "email_verified", "sub"), rather than
                // being renamed to the long XML-namespace forms.
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuers = s_googleIssuers,
                    ValidAudience = settings.ClientId,
                    ClockSkew = ClockSkew,
                };
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = context =>
                    {
                        // An unverified address proves nothing about who holds it, so it is a failed
                        // sign-in rather than a forbidden one.
                        if (!string.Equals(context.Principal?.FindFirst("email_verified")?.Value, "true", StringComparison.OrdinalIgnoreCase))
                        {
                            context.Fail("The token's email address is not verified.");
                        }

                        return Task.CompletedTask;
                    },
                    OnChallenge = async context =>
                    {
                        // Replaces the default answer, which would name the failed check in its
                        // WWW-Authenticate header; the reason goes to the log instead (D2).
                        context.HandleResponse();

                        if (context.AuthenticateFailure is { } failure)
                        {
                            context.HttpContext.RequestServices.GetRequiredService<ILogger<SignInRefusals>>().LogInformation(
                                "Refused {Method} {Path}: the token was not accepted. {Reason}",
                                context.Request.Method,
                                context.Request.Path,
                                failure.Message);
                        }

                        await SignInRefusals.WriteUnauthenticated(context.HttpContext);
                    },
                };
            });

        // The fallback policy, so an endpoint added later is protected without anyone remembering an
        // attribute; the health probes opt out explicitly.
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, SignInRefusals>();
        services.AddAuthorizationBuilder().SetFallbackPolicy(new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser()
            .RequireAssertion(context => context.User.FindFirst("email")?.Value is { } email && allowed.Contains(email))
            .Build());

        return services;
    }

    /// <summary>Authentication then authorization, when sign-in is required.</summary>
    public static WebApplication UseExpensesSignIn(this WebApplication app, SignInSettings settings)
    {
        if (settings.Required)
        {
            app.UseAuthentication();
            app.UseAuthorization();
        }

        return app;
    }

    /// <summary>
    /// A deliberately plain check: one <c>@</c> with something either side and no whitespace. Its job
    /// is to catch a value pasted into the wrong variable, not to validate mail syntax.
    /// </summary>
    private static bool IsEmailAddress(string entry)
    {
        int at = entry.IndexOf('@', StringComparison.Ordinal);

        return at > 0
            && at < entry.Length - 1
            && entry.IndexOf('@', at + 1) < 0
            && !entry.Any(char.IsWhiteSpace);
    }
}
