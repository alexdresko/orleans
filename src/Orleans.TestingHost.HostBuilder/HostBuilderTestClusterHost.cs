using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;

namespace Orleans.TestingHost;

/// <summary>
/// Wrapper which applies <see cref="HostBuilderTestCluster"/> configuration to a <see cref="WebApplicationBuilder"/> and deploys the cluster.
/// </summary>
public sealed class HostBuilderTestClusterHost
{
    private readonly HostBuilderTestClusterBuilder _clusterBuilder;
    private HostBuilderTestCluster _cluster;
    private WebApplication _app;

    public HostBuilderTestClusterHost(HostBuilderTestClusterBuilder clusterBuilder)
    {
        _clusterBuilder = clusterBuilder ?? throw new ArgumentNullException(nameof(clusterBuilder));
    }

    /// <summary>
    /// Gets the cluster options.
    /// </summary>
    public HostBuilderTestClusterOptions Options => _clusterBuilder.Options;

    /// <summary>
    /// Builds the <see cref="WebApplication"/> using the configured builder.
    /// </summary>
    public WebApplication Build()
    {
        var cluster = GetCluster();
        _app ??= cluster.BuildApplication();
        return _app;
    }

    /// <summary>
    /// Deploys the cluster, starting the silo and client.
    /// </summary>
    public async Task<HostBuilderTestCluster> DeployAsync()
    {
        var cluster = GetCluster();
        if (_app is not null)
        {
            cluster.SetApplication(_app);
        }

        await cluster.DeployAsync();
        return cluster;
    }

    private HostBuilderTestCluster GetCluster()
    {
        _cluster ??= _clusterBuilder.Build();
        return _cluster;
    }
}
