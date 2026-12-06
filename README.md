# AIMultiLanguageNews

A multilingual AI-powered news aggregation platform built with **ASP.NET Core 11**, **Blazor**, and **Azure Cosmos DB**.

AIMultiLanguageNews collects RSS feeds, translates and generates article content with Google Gemini, supports English and Persian editions, and serves SEO-friendly news pages.

## Features

- Multilingual editions for English (`en`) and Persian (`fa` / `fa-Latn`)
- RSS feed ingestion and scheduled AI news generation
- Google Gemini integration with primary and fallback models
- Article translation and summarization
- Azure Cosmos DB storage with local emulator support
- Blazor-based news front page and article detail views
- Category browsing and pagination
- Full-text-style article search
- Related article recommendations
- RSS output endpoints
- SEO sitemap generation
- Health dashboard
- Reading enhancements
- Automatic output caching

## Technology stack

- C# / ASP.NET Core
- Blazor Web App components
- Razor components
- Azure Cosmos DB
- Google Gemini API
- RSS/Syndication feeds
- Markdig
- Newtonsoft.Json
- HTML, CSS, and JavaScript

## Project structure

```text
AIMultiLangNews/
├── AI_MultiLanguage_News_Architecture_Plan.pdf
├── MultiLangNews.slnx
└── MultiLangNews/
    ├── Common/                 # Shared models and Cosmos DB repository code
    ├── Components/             # Shared Blazor components
    ├── Features/               # Feature-based application modules
    ├── wwwroot/                # Static web assets
    ├── appsettings.json        # Application defaults and feed configuration
    ├── appsettings.Development.json
    ├── MultiLangNews.csproj
    └── Program.cs
```

Main feature areas include AI ingestion, article details, front-page news, category pagination, search, related articles, RSS output, sitemap generation, health monitoring, and reading enhancements.

## Prerequisites

- [.NET 11 SDK](https://dotnet.microsoft.com/) or a compatible preview SDK
- Azure Cosmos DB, or the [Azure Cosmos DB emulator](https://learn.microsoft.com/azure/cosmos-db/emulator)
- A Google Gemini API key

## Configuration

Configuration is stored in `MultiLangNews/appsettings.json` and can be overridden with environment variables or user secrets.

### Cosmos DB

```json
{
  "ConnectionStrings": {
    "CosmosDb": "<Cosmos DB connection string>"
  },
  "CosmosDb": {
    "DatabaseName": "NewsDb",
    "ContainerName": "Articles"
  }
}
```

For the local emulator, use a connection string containing `localhost:8081`. The application has emulator certificate handling enabled in development mode.

### Gemini AI

```json
{
  "Gemini": {
    "ApiKey": "<Gemini API key>
    ",
    "Model": "gemini-3.5-flash-lite",
    "FallbackModel": "gemini-2.5-flash",
    "IntervalMinutes": 30,
    "MaxNewArticlesPerCycle": 6
  }
}
```

Keep API keys out of source control. Configure them with user secrets or environment variables:

```bash
cd MultiLangNews
dotnet user-secrets set "Gemini:ApiKey" "<your-api-key>"
dotnet user-secrets set "Admin:SyncApiKey" "<your-admin-key>"
```

### RSS feeds

News sources are configured through the `NewsFeeds` array in `appsettings.json`. Each feed requires:

- `Category`
- `SourceName`
- `Url`

## Run locally

Restore dependencies and run the solution:

```bash
dotnet restore
 dotnet run --project MultiLangNews/MultiLangNews.csproj
```

The application redirects `/` to `/en` and supports language-prefixed routes such as:

- `/en`
- `/fa`
- `/fa-Latn`

## Architecture notes

- Blazor components use static server-side rendering by default, with interactive server components enabled where needed.
- Request localization reads the `lang` route value and supports English and Persian cultures.
- Output caching varies news responses by language, category, slug, and optional query token.
- Cosmos DB initialization and sample article seeding occur during application startup.
- Gemini ingestion runs as a hosted background worker at the configured interval.
- `AI_MultiLanguage_News_Architecture_Plan.pdf` contains additional system design documentation.

## Language distribution

| Language | Approximate share |
|---|---:|
| C# | 59.9% |
| HTML | 21.0% |
| CSS | 16.7% |
| JavaScript | 2.4% |

## License

No license has been specified for this repository.