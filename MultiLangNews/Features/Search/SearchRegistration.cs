using Microsoft.Extensions.DependencyInjection;

namespace MultiLangNews.Features.Search;

public static class SearchRegistration
{
    public static IServiceCollection AddSearch(this IServiceCollection services)
    {
        services.AddScoped<SearchService>();
        return services;
    }
}
