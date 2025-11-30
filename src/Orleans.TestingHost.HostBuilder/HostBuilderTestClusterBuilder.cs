using System;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Hosting;
using Orleans.Hosting;

namespace Orleans.TestingHost;

/// <summary>
/// Configuration builder for starting a <see cref="HostBuilderTestCluster"/>.
/// </summary>
public sealed class HostBuilderTestClusterBuilder
{
    private readonly WebApplicationBuilder _builder;

    /// <summary>
    /// Initializes a new instance of <see cref="HostBuilderTestClusterBuilder"/> using a fresh <see cref="WebApplicationBuilder"/>.
    /// </summary>
    public HostBuilderTestClusterBuilder()
        : this(WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Development
        }))
    {
    }

    /// <summary>
    /// Initializes a new instance of <see cref="HostBuilderTestClusterBuilder"/>.
    /// </summary>
    public HostBuilderTestClusterBuilder(WebApplicationBuilder builder)
    {
        _builder = builder ?? throw new ArgumentNullException(nameof(builder));
        Options = new HostBuilderTestClusterOptions();
    }

    /// <summary>
    /// Gets the options.
    /// </summary>
    public HostBuilderTestClusterOptions Options { get; }

    /// <summary>
    /// The port allocator.
    /// </summary>
    public ITestClusterPortAllocator PortAllocator { get; } = new TestClusterPortAllocator();

    /// <summary>
    /// Adds a delegate to configure the silo.
    /// </summary>
    public HostBuilderTestClusterBuilder ConfigureSilo(Action<ISiloBuilder> configureSiloDelegate)
    {
        Options.SiloConfigurationDelegates.Add(configureSiloDelegate);
        return this;
    }

    /// <summary>
    /// Adds a delegate to configure the silo <see cref="WebApplicationBuilder"/>.
    /// </summary>
    public HostBuilderTestClusterBuilder ConfigureSiloHost(Action<WebApplicationBuilder> configureHostDelegate)
    {
        Options.SiloHostConfigurationDelegates.Add(configureHostDelegate);
        return this;
    }

    /// <summary>
    /// Adds a delegate to configure the Orleans client.
    /// </summary>
    public HostBuilderTestClusterBuilder ConfigureClient(Action<IClientBuilder> configureClientDelegate)
    {
        Options.ClientConfigurationDelegates.Add(configureClientDelegate);
        return this;
    }

    /// <summary>
    /// Adds a delegate to configure the client <see cref="WebApplicationBuilder"/>.
    /// </summary>
    public HostBuilderTestClusterBuilder ConfigureClientHost(Action<WebApplicationBuilder> configureHostDelegate)
    {
        Options.ClientHostConfigurationDelegates.Add(configureHostDelegate);
        return this;
    }

    /// <summary>
    /// Builds the cluster.
    /// </summary>
    public HostBuilderTestCluster Build()
    {
        ConfigureDefaultPorts();
        return new HostBuilderTestCluster(Options, PortAllocator, _builder);
    }

    private void ConfigureDefaultPorts()
    {
        if (Options.SiloPort == 0 || Options.GatewayPort == 0)
        {
            var (siloPort, gatewayPort) = PortAllocator.AllocateConsecutivePortPairs(1);
            if (Options.SiloPort == 0) Options.SiloPort = siloPort;
            if (Options.GatewayPort == 0) Options.GatewayPort = gatewayPort;
        }
    }
}
