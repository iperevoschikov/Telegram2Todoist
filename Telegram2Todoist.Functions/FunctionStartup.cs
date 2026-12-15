using Google.Cloud.Firestore;
using Google.Cloud.Functions.Hosting;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Telegram.Bot;
using Telegram2Todoist.Functions.Storage;
using Telegram2Todoist.Functions.Todoist;

namespace Telegram2Todoist.Functions;

public abstract class FunctionStartup : FunctionsStartup
{
    public override void ConfigureServices(
        WebHostBuilderContext context,
        IServiceCollection services
    )
    {
        var config = context.Configuration;
        services.AddSingleton(_ => new FirestoreDbBuilder
        {
            ProjectId = Required(config, "FIRESTORE_PROJECT_ID"),
            DatabaseId = Required(config, "FIRESTORE_DATABASE_ID"),
        }.Build());
        services.AddSingleton<UsersStorage>();
        services.AddSingleton<AuthStateStorage>();
        services.AddSingleton<ITelegramBotClient>(_ =>
            new TelegramBotClient(
                new TelegramBotClientOptions(
                    Required(config, "TG_ACCESS_TOKEN"),
                    config["TG_BASE_URL"]
                )
            )
        );
        services.AddSingleton<TodoistAuthClient>();
        services.AddHttpClient(TodoistAuthClient.HttpClientName);
    }

    protected static string Required(IConfiguration configuration, string name)
    {
        var value = configuration[name];
        return string.IsNullOrWhiteSpace(value)
            ? throw new InvalidOperationException($"{name} is missing")
            : value;
    }
}

public sealed class TelegramWebhookStartup : FunctionStartup
{
    public override void ConfigureServices(
        WebHostBuilderContext context,
        IServiceCollection services
    )
    {
        base.ConfigureServices(context, services);
        var config = context.Configuration;
        services.AddSingleton(TelegramWebhookSettings.FromBotToken(Required(config, "TG_ACCESS_TOKEN")));
        services.AddSingleton(new TodoistAuthClientSettings(Required(config, "TODOIST_AUTH_CLIENT_ID")));
        services.AddHttpClient(TodoistApiClient.HttpClientName);
        services.AddSingleton<TodoistApiClientFactory>();
        services.AddSingleton<ITelegramUpdateHandler, TelegramUpdateHandler>();
    }
}

public sealed class TodoistOAuthStartup : FunctionStartup
{
    public override void ConfigureServices(
        WebHostBuilderContext context,
        IServiceCollection services
    )
    {
        base.ConfigureServices(context, services);
        var config = context.Configuration;
        services.AddSingleton(new TodoistOAuthSettings(Required(config, "TG_BOT_USERNAME")));
        services.AddSingleton(new TodoistAuthClientSettings(
            Required(config, "TODOIST_AUTH_CLIENT_ID"),
            Required(config, "TODOIST_AUTH_CLIENT_SECRET")
        ));
        services.AddSingleton<ITodoistOAuthHandler, TodoistOAuthHandler>();
    }
}
