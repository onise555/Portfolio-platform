using Folio.Infrastructure.Persistence;

namespace Folio.Api.Infrastructure;

/// <summary>
/// Reports how many SQL statements a request ran, in a header, when explicitly enabled.
///
/// <para>Off unless <c>Diagnostics:ExposeQueryCount</c> says otherwise. The count is an
/// implementation detail and a mild fingerprint of the schema, so it is not something to publish
/// by default - but it is exactly what a guardrail needs in order to hold a route to a budget.</para>
/// </summary>
public static class QueryBudget
{
    public const string HeaderName = "X-Folio-Queries";

    public static IApplicationBuilder UseFolioQueryBudget(this IApplicationBuilder app, bool enabled) =>
        !enabled ? app : app.Use(async (context, next) =>
        {
            var counter = QueryCountingInterceptor.Begin();

            // On the response-starting callback: once the first byte ships the headers are gone,
            // and this is measured across the whole request rather than up to some earlier point.
            context.Response.OnStarting(() =>
            {
                context.Response.Headers[HeaderName] =
                    counter.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
                return Task.CompletedTask;
            });

            try
            {
                await next(context);
            }
            finally
            {
                QueryCountingInterceptor.End();
            }
        });
}
