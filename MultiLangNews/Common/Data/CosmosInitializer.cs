using Microsoft.AspNetCore.Builder;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Threading.Tasks;

namespace MultiLangNews.Common.Data;

public static class CosmosInitializer
{
    public static async Task InitializeCosmosAsync(this WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var client = scope.ServiceProvider.GetRequiredService<CosmosClient>();
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var repo = scope.ServiceProvider.GetRequiredService<INewsRepository>();

        var dbName = config["CosmosDb:DatabaseName"] ?? "NewsDb";
        var containerName = config["CosmosDb:ContainerName"] ?? "Articles";
        var isServerless = config.GetValue("CosmosDb:IsServerless", false);
        var maxThroughput = config.GetValue("CosmosDb:MaxThroughput", 1000);

        // Serverless accounts forbid passing ThroughputProperties;
        // Provisioned/Emulator accounts use Autoscale (scales down to 10% when idle)
        ThroughputProperties? throughput = isServerless
            ? null
            : ThroughputProperties.CreateAutoscaleThroughput(maxThroughput);

        var dbResponse = await client.CreateDatabaseIfNotExistsAsync(dbName, throughput);

        await dbResponse.Database.CreateContainerIfNotExistsAsync(new ContainerProperties(containerName, "/category"));

        await NewsSeeder.SeedAsync(repo);
    }
}
