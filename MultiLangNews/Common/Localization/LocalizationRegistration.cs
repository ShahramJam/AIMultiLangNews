using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Localization.Routing;
using Microsoft.Extensions.DependencyInjection;
using System.Globalization;

namespace MultiLangNews.Common.Localization;

public static class LocalizationRegistration
{
    public static IServiceCollection AddNewsLocalization(this IServiceCollection services)
    {
        var supportedCultures = new[]
        {
            new CultureInfo("en"),
            new CultureInfo("fa"),
            new CultureInfo("fa-Latn")
        };

        services.Configure<RequestLocalizationOptions>(options =>
        {
            options.DefaultRequestCulture = new RequestCulture("en");
            options.SupportedCultures = supportedCultures;
            options.SupportedUICultures = supportedCultures;

            options.RequestCultureProviders.Insert(0, new RouteDataRequestCultureProvider
            {
                RouteDataStringKey = "lang",
                UIRouteDataStringKey = "lang"
            });
        });

        return services;
    }
}
