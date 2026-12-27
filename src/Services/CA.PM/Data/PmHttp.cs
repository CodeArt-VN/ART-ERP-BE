namespace CA.PM.Data;

internal static class PmHttp
{
    public static string UserName(HttpContext http) => http.User.Identity?.Name ?? "system";

    public static Dictionary<string, string> Query(HttpRequest request) => QueryMap.From(request);
}
