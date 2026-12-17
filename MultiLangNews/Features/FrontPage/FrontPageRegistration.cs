using Microsoft.Extensions.DependencyInjection;

namespace MultiLangNews.Features.FrontPage;

public static class FrontPageRegistration
{
    public static IServiceCollection AddFrontPage(this IServiceCollection services)
    {
        services.AddScoped<FrontPageService>();
        return services;
    }
}
