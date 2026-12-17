using Microsoft.Extensions.DependencyInjection;

namespace MultiLangNews.Features.CategoryPagination;

public static class CategoryPaginationRegistration
{
    public static IServiceCollection AddCategoryPagination(this IServiceCollection services)
    {
        services.AddScoped<CategoryPaginationService>();
        return services;
    }
}
