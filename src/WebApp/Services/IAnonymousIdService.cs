namespace eShop.WebApp.Services;

public interface IAnonymousIdService
{
    string GetOrCreateAnonymousId(HttpContext context);
    string? GetAnonymousId(HttpContext context);
    void ClearAnonymousId(HttpContext context);
}
