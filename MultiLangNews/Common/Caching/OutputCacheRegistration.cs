using Microsoft.Extensions.DependencyInjection;
using System;

namespace MultiLangNews.Common.Caching;

public static class OutputCacheRegistration
{
    public static IServiceCollection AddNewsOutputCache(this IServiceCollection services)
    {
        services.AddOutputCache(options =>
        {
            options.AddBasePolicy(policy => policy.Expire(TimeSpan.FromMinutes(5)));

            options.AddPolicy("NewsEdition", policy => policy
                .Expire(TimeSpan.FromMinutes(10))
                .SetVaryByRouteValue(["lang", "category", "slug"])
                .SetVaryByQuery(["token"])
                .Tag("news-all"));
        });

        return services;
    }
}
