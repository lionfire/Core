using LionFire.HostMetrics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LionFire.Hosting;

public static class HostMetricsServiceCollectionExtensions
{
    /// <summary>
    /// Registers the one process-wide <see cref="HostMetricsSampler"/> (singleton, also run as a hosted service) with
    /// <see cref="HostMetricsOptions"/> bound from <paramref name="section"/>, the host's own config section
    /// (e.g. <c>configuration.GetSection("Axi:Web:SystemMetrics")</c>). Inject <see cref="HostMetricsSampler"/> to read it.
    /// </summary>
    public static IServiceCollection AddHostMetrics(this IServiceCollection services, IConfiguration section)
    {
        services.Configure<HostMetricsOptions>(section);
        if (services.Any(d => d.ServiceType == typeof(HostMetricsSampler))) return services; // idempotent
        services.TryAddSingleton<HostMetricsSampler>();
        services.AddHostedService(sp => sp.GetRequiredService<HostMetricsSampler>());
        return services;
    }
}
