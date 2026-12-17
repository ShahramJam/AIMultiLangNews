using Microsoft.Extensions.DependencyInjection;

namespace MultiLangNews.Features.RelatedArticles;

public static class RelatedArticlesRegistration
{
    public static IServiceCollection AddRelatedArticles(this IServiceCollection services)
    {
        services.AddScoped<RelatedArticlesService>();
        return services;
    }
}

