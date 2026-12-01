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
            if (read ? oauth && !enableWhoop : !(sameOrigin && (garminDisconnect || (enableWhoop && whoopWrite))))
            {
                ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            await next();
        });
    }
}
