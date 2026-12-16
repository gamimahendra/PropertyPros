using Microsoft.AspNetCore.Mvc;

namespace PropertyPro.Api.Extensions;

internal static class PublicSearchResponse
{
    // A newer search or navigation can abort the request while EF is reading rows.
    public static async Task<ActionResult<T>> RunAsync<T>(HttpContext context, Func<CancellationToken, Task<T>> search)
    {
        var aborted = context.RequestAborted;
        try
        {
            return await search(aborted);
        }
        catch (OperationCanceledException) when (aborted.IsCancellationRequested)
        {
            context.Response.Headers.CacheControl = "no-store";
            return new StatusCodeResult(StatusCodes.Status499ClientClosedRequest);
        }
    }
}
