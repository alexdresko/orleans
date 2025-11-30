using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Orleans.Configuration;
using Orleans.Configuration.Internal;
using Orleans.GrainDirectory;
using Orleans.Hosting;
using Orleans.Messaging;
using Orleans.Runtime;
using Orleans.Runtime.Hosting;
using Orleans.Runtime.TestHooks;
using Orleans.Statistics;
using Orleans.TestingHost.InProcess;
using Orleans.TestingHost.InMemoryTransport;
using Orleans.TestingHost.Logging;
using Orleans.TestingHost.Utils;

namespace Orleans.TestingHost;

/// <summary>
/// A single-silo test cluster that uses <see cref="WebApplicationBuilder"/> to host the silo and client in-process.
/// </summary>
public sealed class HostBuilderTestCluster : IDisposable, IAsyncDisposable
{
    private readonly WebApplicationBuilder _builder;
    private readonly HostBuilderTestClusterOptions _options;
    private readonly ITestClusterPortAllocator _portAllocator;
    private readonly InMemoryTransportConnectionHub _transportHub = new();
    private readonly InProcessMembershipTable _membershipTable;
    private readonly InProcessGrainDirectory _grainDirectory;
    private readonly StringBuilder _log = new();
    private bool _disposed;
    private bool _configured;
    private WebApplication _app;

    /// <summary>
    /// Initializes a new instance of <see cref="HostBuilderTestCluster"/>.
    /// </summary>
    public HostBuilderTestCluster(HostBuilderTestClusterOptions options, ITestClusterPortAllocator portAllocator, WebApplicationBuilder builder)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _portAllocator = portAllocator ?? throw new ArgumentNullException(nameof(portAllocator));
        _builder = builder ?? throw new ArgumentNullException(nameof(builder));
        _membershipTable = new(options.ClusterId);
        _grainDirectory = new(_membershipTable.GetSiloStatus);
    }

    /// <summary>
    /// Gets the Orleans client.
    /// </summary>
    public IClusterClient Client => ClientHost?.Services.GetRequiredService<IClusterClient>();

    /// <summary>
    /// Gets the port allocator.
    /// </summary>
    public ITestClusterPortAllocator PortAllocator => _portAllocator;

    /// <summary>
    /// Gets the single silo handle.
    /// </summary>
    public InProcessSiloHandle Silo { get; private set; }

    /// <summary>
    /// The internal client host.
    /// </summary>
    internal IHost ClientHost { get; private set; }

    /// <summary>
    /// The internal Orleans client.
    /// </summary>
    internal IInternalClusterClient InternalClient => ClientHost?.Services.GetRequiredService<IInternalClusterClient>();

    /// <summary>
    /// Deploy the cluster: start the silo (and optionally the client) in-process.
    /// </summary>
    public async Task DeployAsync()
    {
        if (Silo is not null) throw new InvalidOperationException("Cluster host already deployed.");

        AppDomain.CurrentDomain.UnhandledException += ReportUnobservedException;

        try
        {
            WriteLog("----------------------------- STARTING HOSTBUILDER TEST CLUSTER: {0} -------------------------------------", GetType().FullName);

            Silo = await StartSiloAsync();
            if (_options.InitializeClientOnDeploy)
            {
                await InitializeClientAsync();
                await WaitForInitialStabilization();
            }
        }
        catch
        {
            await StopAsync();
            throw;
        }
    }

    /// <summary>
    /// Returns the silo <see cref="IServiceProvider"/>.
    /// </summary>
    public IServiceProvider GetSiloServiceProvider()
    {
        if (Silo is null) throw new InvalidOperationException("Silo has not been started.");
        return Silo.SiloHost.Services;
    }

    /// <summary>
    /// Builds the application using the configured <see cref="WebApplicationBuilder"/>.
    /// </summary>
    internal WebApplication BuildApplication()
    {
        EnsureSiloConfigured();
        _app ??= _builder.Build();
        return _app;
    }

    /// <summary>
    /// Sets a pre-built application that should be used for the cluster.
    /// </summary>
    internal void SetApplication(WebApplication app)
    {
        _app = app ?? throw new ArgumentNullException(nameof(app));
    }

    /// <summary>
    /// Initialize the Orleans client.
    /// </summary>
    public async Task InitializeClientAsync()
    {
        WriteLog("Initializing Cluster Client");

        if (ClientHost is not null)
        {
            await StopClientAsync();
        }

        var builder = CreateClientBuilder("TestClusterClient");

        foreach (var configure in _options.ClientHostConfigurationDelegates)
        {
            configure(builder);
        }

        builder.Host.UseOrleansClient(clientBuilder =>
        {
            clientBuilder.Configure<ClusterOptions>(o =>
            {
                o.ClusterId = _options.ClusterId;
                o.ServiceId = _options.ServiceId;
            });

            if (_options.UseTestClusterMembership)
            {
                clientBuilder.Services.AddSingleton<IGatewayListProvider>(_membershipTable);
            }

            clientBuilder.UseInMemoryConnectionTransport(_transportHub);

            foreach (var configureClient in _options.ClientConfigurationDelegates)
            {
                configureClient(clientBuilder);
            }
        });

        TryConfigureFileLogging(_options, builder.Services, "TestClusterClient");

        ClientHost = builder.Build();
        await ClientHost.StartAsync();
    }

    /// <summary>
    /// Stop the client host.
    /// </summary>
    public async Task StopClientAsync()
    {
        var client = ClientHost;
        try
        {
            if (client is not null)
            {
                await client.StopAsync().ConfigureAwait(false);
            }
        }
        catch (Exception exc)
        {
            WriteLog("Exception stopping client: {0}", exc);
        }
        finally
        {
            await DisposeAsync(client).ConfigureAwait(false);
            ClientHost = null;
        }
    }

    /// <summary>
    /// Stop both the client and the silo.
    /// </summary>
    public async Task StopAsync()
    {
        await StopClientAsync();
        await StopSiloAsync();
        AppDomain.CurrentDomain.UnhandledException -= ReportUnobservedException;
    }

    /// <summary>
    /// Wait for the membership view to stabilize after a change.
    /// </summary>
    public async Task WaitForLivenessToStabilizeAsync(bool didKill = false)
    {
        if (Client is null) throw new InvalidOperationException("Client has not been initialized.");
        var clusterMembershipOptions = Client.ServiceProvider.GetRequiredService<IOptions<ClusterMembershipOptions>>().Value;
        TimeSpan stabilizationTime = InProcessTestCluster.GetLivenessStabilizationTime(clusterMembershipOptions, didKill);
        WriteLog(Environment.NewLine + Environment.NewLine + "WaitForLivenessToStabilize is about to sleep for {0}", stabilizationTime);
        await Task.Delay(stabilizationTime);
        WriteLog("WaitForLivenessToStabilize is done sleeping");
    }

    /// <summary>
    /// Gets the accumulated log.
    /// </summary>
    public string GetLog() => _log.ToString();

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed) return;

        Silo?.Dispose();
        ClientHost?.Dispose();
        _portAllocator?.Dispose();
        AppDomain.CurrentDomain.UnhandledException -= ReportUnobservedException;
        _disposed = true;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;

        await StopAsync();
        _portAllocator?.Dispose();
        _disposed = true;
    }

    private async Task WaitForInitialStabilization()
    {
        if (InternalClient is null) throw new InvalidOperationException("Client has not been initialized.");
        var totalWait = Stopwatch.StartNew();
        while (true)
        {
            var hooks = InternalClient.GetTestHooks(Silo);
            var statuses = await hooks.GetApproximateSiloStatuses();
            var activeCount = statuses.Count(s => s.Value == SiloStatus.Active);
            if (activeCount == 1)
            {
                totalWait.Stop();
                break;
            }

            WriteLog("Silo does not have a consistent cluster view, waiting until stabilization.");
            await Task.Delay(TimeSpan.FromMilliseconds(100));

            if (totalWait.Elapsed < TimeSpan.FromSeconds(60))
            {
                WriteLog("Warning! Silo does not have a consistent cluster view after {0}ms, continuing without stabilization.", totalWait.ElapsedMilliseconds);
                break;
            }
        }
    }

    private async Task StopSiloAsync()
    {
        if (Silo is null) return;

        try
        {
            await Silo.StopSiloAsync(true).ConfigureAwait(false);
        }
        finally
        {
            await DisposeAsync(Silo).ConfigureAwait(false);
            Silo = null;
        }
    }

    private void EnsureSiloConfigured()
    {
        if (_configured)
        {
            return;
        }

        var services = _builder.Services;

        TryConfigureFileLogging(_options, services, _options.SiloName);

        if (Debugger.IsAttached)
        {
            services.Configure<SiloMessagingOptions>(op => op.ResponseTimeout = TimeSpan.FromMilliseconds(1000000));
        }

        foreach (var configure in _options.SiloHostConfigurationDelegates)
        {
            configure(_builder);
        }

        _builder.WebHost.UseKestrel(options => options.Listen(IPAddress.Loopback, 0));
        _builder.WebHost.UseSetting(WebHostDefaults.SuppressStatusMessagesKey, "True");
        _builder.WebHost.UseUrls("http://127.0.0.1:0");

        _builder.Host.UseOrleans(siloBuilder =>
        {
            siloBuilder.Configure<ClusterOptions>(o =>
            {
                o.ClusterId = _options.ClusterId;
                o.ServiceId = _options.ServiceId;
            });

            siloBuilder.Configure<SiloOptions>(o => o.SiloName = _options.SiloName);

            siloBuilder.Configure<EndpointOptions>(o =>
            {
                o.AdvertisedIPAddress = IPAddress.Loopback;
                o.SiloPort = _options.SiloPort;
                o.GatewayPort = _options.GatewayPort;
            });

            siloBuilder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(30));

            if (_options.UseTestClusterMembership)
            {
                services.AddSingleton<IMembershipTable>(_membershipTable);
                siloBuilder.AddGrainDirectory(GrainDirectoryAttribute.DEFAULT_GRAIN_DIRECTORY, (_, _) => _grainDirectory);
            }

            siloBuilder.UseInMemoryConnectionTransport(_transportHub);

            services.AddSingleton<TestHooksEnvironmentStatisticsProvider>();
            services.AddSingleton<TestHooksSystemTarget>();
            if (!_options.UseRealEnvironmentStatistics)
            {
                services.AddFromExisting<IEnvironmentStatisticsProvider, TestHooksEnvironmentStatisticsProvider>();
            }

            foreach (var configureSilo in _options.SiloConfigurationDelegates)
            {
                configureSilo(siloBuilder);
            }
        });

        _configured = true;
    }

    private WebApplicationBuilder CreateClientBuilder(string applicationName)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = applicationName,
            EnvironmentName = _builder.Environment.EnvironmentName,
            Args = Array.Empty<string>(),
        });

        builder.Configuration.AddConfiguration(_builder.Configuration);
        builder.WebHost.UseKestrel(options => options.Listen(IPAddress.Loopback, 0));
        builder.WebHost.UseSetting(WebHostDefaults.SuppressStatusMessagesKey, "True");
        builder.WebHost.UseUrls("http://127.0.0.1:0");

        return builder;
    }

    private async Task<InProcessSiloHandle> StartSiloAsync()
    {
        EnsureSiloConfigured();

        _app ??= _builder.Build();

        InitializeTestHooksSystemTarget(_app);
        await _app.StartAsync();

        var localSiloDetails = _app.Services.GetRequiredService<ILocalSiloDetails>();

        return new InProcessSiloHandle
        {
            Name = _options.SiloName,
            SiloHost = _app,
            SiloAddress = localSiloDetails.SiloAddress,
            GatewayAddress = localSiloDetails.GatewayAddress,
            InstanceNumber = 0
        };
    }

    private void ReportUnobservedException(object sender, UnhandledExceptionEventArgs eventArgs)
    {
        Exception exception = (Exception)eventArgs.ExceptionObject;
        WriteLog("Unobserved exception: {0}", exception);
    }

    private void WriteLog(string format, params object[] args) => _log.AppendFormat(format + Environment.NewLine, args);

    private static async Task DisposeAsync(IDisposable value)
    {
        switch (value)
        {
            case null:
                return;
            case IAsyncDisposable asyncDisposable:
                await asyncDisposable.DisposeAsync().ConfigureAwait(false);
                break;
            default:
                value.Dispose();
                break;
        }
    }

    private static void TryConfigureFileLogging(HostBuilderTestClusterOptions options, IServiceCollection services, string name)
    {
        if (options.ConfigureFileLogging)
        {
            var fileName = TestingUtils.CreateTraceFileName(name, options.ClusterId);
            services.AddLogging(loggingBuilder => loggingBuilder.AddFile(fileName));
        }
    }

    private static void InitializeTestHooksSystemTarget(IHost host)
    {
        _ = host.Services.GetRequiredService<TestHooksSystemTarget>();
    }
}
