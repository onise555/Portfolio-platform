using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Folio.Api.Infrastructure;

/// <summary>
/// Traces and metrics, as SPEC 9 asks for, alongside the structured logs Serilog already writes.
///
/// <para>Enabled only when an OTLP endpoint is configured. Without one this registers nothing at
/// all rather than collecting telemetry that goes nowhere: instrumentation costs allocations on
/// every request, and paying for them to feed a dropped exporter is worse than not measuring.</para>
///
/// <para>Health checks are excluded from traces. An uptime monitor hitting <c>/healthz</c> every
/// ten seconds would otherwise be most of the trace volume, and none of it says anything.</para>
/// </summary>
public static class Telemetry
{
    public const string ServiceName = "folio-api";

    public static IServiceCollection AddFolioTelemetry(
        this IServiceCollection services, IConfiguration configuration)
    {
        var endpoint = configuration["OpenTelemetry:Endpoint"];

        if (string.IsNullOrWhiteSpace(endpoint)) return services;

        var resource = ResourceBuilder.CreateDefault()
            .AddService(ServiceName, serviceVersion: typeof(Telemetry).Assembly.GetName().Version?.ToString());

        services.AddOpenTelemetry()
            .WithTracing(tracing => tracing
                .SetResourceBuilder(resource)
                .AddAspNetCoreInstrumentation(options =>
                    options.Filter = context => !context.Request.Path.StartsWithSegments("/health"))
                .AddHttpClientInstrumentation()
                .AddEntityFrameworkCoreInstrumentation(options =>
                    // The statement text can contain what somebody typed into a form. It stays
                    // out of the trace: an observability tool is not a place for personal data.
                    options.SetDbStatementForText = false)
                .AddOtlpExporter(o => o.Endpoint = new Uri(endpoint)))
            .WithMetrics(metrics => metrics
                .SetResourceBuilder(resource)
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                // The application's own meter. Without this line the three instruments exist,
                // record, and are exported nowhere - which looks exactly like working.
                .AddMeter(Folio.Application.Common.FolioMetrics.MeterName)
                .AddOtlpExporter(o => o.Endpoint = new Uri(endpoint)));

        return services;
    }
}
