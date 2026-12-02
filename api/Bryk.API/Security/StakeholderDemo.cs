using System.Security.Cryptography;
using System.Text;
using Bryk.Application.Common;

namespace Bryk.API.Security;

// Single fictional athlete in the isolated stakeholder database. Normal hosts do not use this service.
public sealed class StakeholderDemoAthlete : ICurrentUserService
{
    public Guid GetCurrentAthleteId() => Guid.Parse("bd838935-0721-4822-b2a7-68135f315470");
}

public static class StakeholderDemo
{
    public static void UseStakeholderPreview(this WebApplication app)
    {
        var password = app.Configuration["StakeholderDemo:Password"];
        if (string.IsNullOrWhiteSpace(password) || password.Length < 24)
            throw new InvalidOperationException("The stakeholder preview requires a strong viewer password.");
        var expected = SHA256.HashData(Encoding.UTF8.GetBytes("Basic " +
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"stakeholder:{password}"))));

        const string whoop = "/api/v1/connections/whoop";
        var enableWhoop = app.Configuration.GetValue<bool>("StakeholderDemo:EnableWhoop");
        const string concept2 = "/api/v1/connections/concept2";
        var enableConcept2 = app.Configuration.GetValue<bool>("StakeholderDemo:EnableConcept2");
        var concept2Origin = Uri.TryCreate(app.Configuration["Concept2:RedirectUri"], UriKind.Absolute, out var callback)
            && callback.Scheme == Uri.UriSchemeHttps ? callback.GetLeftPart(UriPartial.Authority) : null;
        var whoopOrigin = Uri.TryCreate(app.Configuration["Whoop:RedirectUri"], UriKind.Absolute, out var redirect)
            && redirect.Scheme == Uri.UriSchemeHttps ? redirect.GetLeftPart(UriPartial.Authority) : null;

        app.Use(async (ctx, next) =>
        {
            ctx.Response.Headers.CacheControl = "private, no-store";
            ctx.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
            var supplied = SHA256.HashData(Encoding.UTF8.GetBytes(ctx.Request.Headers.Authorization.ToString()));
            if (!CryptographicOperations.FixedTimeEquals(expected, supplied))
            {
                ctx.Response.Headers.WWWAuthenticate = "Basic realm=\"Bryk DEV\"";
                ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            var request = ctx.Request;
            var path = request.Path;
            var read = HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method);
            var oauth = path.StartsWithSegments(whoop + "/authorize") || path.StartsWithSegments(whoop + "/callback");
            var whoopWrite = (HttpMethods.IsPost(request.Method) && path.Equals(whoop + "/sync"))
                || (HttpMethods.IsDelete(request.Method) && path.Equals(whoop));
            var sameOrigin = whoopOrigin != null && string.Equals(request.Headers.Origin.ToString(), whoopOrigin,
                StringComparison.OrdinalIgnoreCase);
            var garminDisconnect = HttpMethods.IsDelete(request.Method) && path.Equals("/api/v1/connections/garmin");
            var concept2OAuth = path.Equals(concept2 + "/authorize") || path.Equals(concept2 + "/callback");
            var concept2Write = (HttpMethods.IsPost(request.Method) && path.Equals(concept2 + "/sync"))
                || (HttpMethods.IsDelete(request.Method) && path.Equals(concept2))
                || (HttpMethods.IsPut(request.Method) && path.StartsWithSegments(concept2 + "/sessions")
                    && path.Value!.EndsWith("/machine", StringComparison.Ordinal));
            var allowConcept2Write = enableConcept2 && concept2Write && concept2Origin != null &&
                string.Equals(request.Headers.Origin.ToString(), concept2Origin, StringComparison.OrdinalIgnoreCase);
            var allowExistingWrite = sameOrigin && (garminDisconnect || (enableWhoop && whoopWrite));
            if (read ? (oauth && !enableWhoop) || (concept2OAuth && !enableConcept2) : !(allowConcept2Write || allowExistingWrite))
            {
                ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            await next();
        });
    }
}
