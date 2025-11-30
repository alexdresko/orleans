using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Builder;
using Orleans.Hosting;

namespace Orleans.TestingHost;

/// <summary>
/// Options for configuring a single-silo test cluster that uses <see cref="WebApplicationBuilder"/> for hosting.
/// </summary>
public sealed class HostBuilderTestClusterOptions
{
    /// <summary>
    /// Gets or sets the cluster identifier.
    /// </summary>
    public string ClusterId { get; set; } = InProcessTestClusterBuilder.CreateClusterId();

    /// <summary>
    /// Gets or sets the service identifier.
    /// </summary>
    public string ServiceId { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// Gets or sets the silo name.
    /// </summary>
    public string SiloName { get; set; } = "Silo_0";

    /// <summary>
    /// Gets or sets the silo port.
    /// </summary>
    public int SiloPort { get; set; }

    /// <summary>
    /// Gets or sets the gateway port.
    /// </summary>
    public int GatewayPort { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether to use the in-process membership table and grain directory.
    /// </summary>
    public bool UseTestClusterMembership { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether to use real environment statistics.
    /// </summary>
    public bool UseRealEnvironmentStatistics { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether to start the client automatically when the cluster is deployed.
    /// </summary>
    public bool InitializeClientOnDeploy { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether to write trace logs to files.
    /// </summary>
    public bool ConfigureFileLogging { get; set; } = true;

    /// <summary>
    /// Delegates used to configure the silo <see cref="WebApplicationBuilder"/>.
    /// </summary>
    public List<Action<WebApplicationBuilder>> SiloHostConfigurationDelegates { get; } = [];

    /// <summary>
    /// Delegates used to configure the client <see cref="WebApplicationBuilder"/>.
    /// </summary>
    public List<Action<WebApplicationBuilder>> ClientHostConfigurationDelegates { get; } = [];

    /// <summary>
    /// Delegates used to configure the Orleans silo.
    /// </summary>
    public List<Action<ISiloBuilder>> SiloConfigurationDelegates { get; } = [];

    /// <summary>
    /// Delegates used to configure the Orleans client.
    /// </summary>
    public List<Action<IClientBuilder>> ClientConfigurationDelegates { get; } = [];
}
