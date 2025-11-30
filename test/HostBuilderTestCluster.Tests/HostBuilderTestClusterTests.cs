using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Orleans;
using Orleans.Hosting;
using Orleans.TestingHost;
using Xunit;

namespace HostBuilderTestCluster.Tests;

public class HostBuilderTestClusterTests
{
    [Fact]
    public async Task HostBuilderCluster_RunsGrain()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton(new MySingletonService { Age = 42 });
        var orleansBuilder = builder.AddHostBuilderTestCluster();
        orleansBuilder.Options.ConfigureFileLogging = false;

        var app = orleansBuilder.Build();

        await using var cluster = await orleansBuilder.DeployAsync();

        var grain = cluster.Client.GetGrain<IEchoGrain>(0);
        var response = await grain.Echo(13);

        Assert.Equal(13, response);

        var service = app.Services.GetRequiredService<MySingletonService>();
        Assert.Equal(13, service.Age);
    }

    public interface IEchoGrain : IGrainWithIntegerKey
    {
        Task<int> Echo(int age);
    }

    public sealed class EchoGrain : Grain, IEchoGrain
    {
        private MySingletonService _singleton;

        public EchoGrain(MySingletonService singleton)
        {
            _singleton = singleton;
            Console.WriteLine($"Singleton Age: {singleton.Age}");
        }

        public Task<int> Echo(int age)
        {
            _singleton.Age = age;
            return Task.FromResult(age);
        }
    }
}

public class MySingletonService
{
    public int Age { get; set; }
}
