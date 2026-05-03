namespace eShop.WebApp.Services;

public class AnonymousIdService : IAnonymousIdService
{
    public const string AnonymousIdCookieName = ".eshop_anonymous_id";
    private const int CookieExpirationDays = 14;

    public string GetOrCreateAnonymousId(HttpContext context)
    {
        var anonymousId = GetAnonymousId(context);
        if (!string.IsNullOrEmpty(anonymousId))
        {
            return anonymousId;
        }

        anonymousId = Guid.NewGuid().ToString("N");
        SetAnonymousIdCookie(context, anonymousId);
        return anonymousId;
    }

    public string? GetAnonymousId(HttpContext context)
    {
        return context.Request.Cookies[AnonymousIdCookieName];
    }

    public void ClearAnonymousId(HttpContext context)
    {
        context.Response.Cookies.Delete(AnonymousIdCookieName);
    }

    private static void SetAnonymousIdCookie(HttpContext context, string anonymousId)
    {
        var cookieOptions = new CookieOptions
        {
            HttpOnly = true,
            Secure = context.Request.IsHttps,
            Expires = DateTimeOffset.UtcNow.AddDays(CookieExpirationDays),
            SameSite = SameSiteMode.Lax
        };

        context.Response.Cookies.Append(AnonymousIdCookieName, anonymousId, cookieOptions);
    }
}
