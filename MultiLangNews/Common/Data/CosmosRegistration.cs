using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MultiLangNews.Common.Data;

public static class CosmosRegistration
{
    public static IServiceCollection AddCosmosData(
        this IServiceCollection services,
        IConfiguration config,
        IHostEnvironment environment)
    {
        var cosmosConnString = config.GetConnectionString("CosmosDb");
        ArgumentException.ThrowIfNullOrWhiteSpace(cosmosConnString);

        services.AddSingleton(_ =>
        {
            var isLocalEmulator = cosmosConnString.Contains("localhost:8081", StringComparison.OrdinalIgnoreCase);

            var options = new CosmosClientOptions
            {
                ConnectionMode = isLocalEmulator ? ConnectionMode.Gateway : ConnectionMode.Direct,
                UseSystemTextJsonSerializerWithOptions = new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
                }
            };

            if (isLocalEmulator && environment.IsDevelopment())
            {
                options.HttpClientFactory = () => new HttpClient(new HttpClientHandler
                {
                    ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
                });
            }

            return new CosmosClient(cosmosConnString, options);
        });

        // Register the Articles Container directly so slices can inject it without IServiceProvider or IConfiguration
        services.AddSingleton(sp =>
        {
            var client = sp.GetRequiredService<CosmosClient>();
            var dbName = config["CosmosDb:DatabaseName"] ?? "NewsDb";
            var containerName = config["CosmosDb:ContainerName"] ?? "Articles";
            return client.GetContainer(dbName, containerName);
        });

        services.AddSingleton<INewsRepository, CosmosNewsRepository>();

        return services;
    }
}
