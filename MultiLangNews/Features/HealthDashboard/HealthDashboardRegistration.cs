using Microsoft.Extensions.DependencyInjection;

namespace MultiLangNews.Features.HealthDashboard;

public static class HealthDashboardRegistration
{
    public static IServiceCollection AddHealthDashboard(this IServiceCollection services)
    {
        services.AddScoped<HealthDashboardService>();
        return services;
    }
}
