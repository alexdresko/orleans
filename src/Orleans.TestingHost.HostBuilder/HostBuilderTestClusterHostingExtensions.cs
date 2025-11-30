using System;
using Microsoft.AspNetCore.Builder;

namespace Orleans.TestingHost;

/// <summary>
/// Extension methods for configuring <see cref="HostBuilderTestCluster"/> using an existing <see cref="WebApplicationBuilder"/>.
/// </summary>
public static class HostBuilderTestClusterHostingExtensions
{
    /// <summary>
    /// Adds an Orleans test cluster to the provided <see cref="WebApplicationBuilder"/>.
    /// </summary>
    /// <param name="builder">The application builder.</param>
    /// <param name="configureOptions">Optional options callback.</param>
    /// <returns>A cluster host wrapper used to build and deploy the cluster.</returns>
    public static HostBuilderTestClusterHost AddHostBuilderTestCluster(this WebApplicationBuilder builder, Action<HostBuilderTestClusterOptions> configureOptions = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var clusterBuilder = new HostBuilderTestClusterBuilder(builder);
        configureOptions?.Invoke(clusterBuilder.Options);
        return new HostBuilderTestClusterHost(clusterBuilder);
    }
}
