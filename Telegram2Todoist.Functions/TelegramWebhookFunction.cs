using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Google.Cloud.Functions.Framework;
using Google.Cloud.Functions.Hosting;
using Microsoft.AspNetCore.Http;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace Telegram2Todoist.Functions;

[FunctionsStartup(typeof(TelegramWebhookStartup))]
public class TelegramWebhookFunction(
    ITelegramUpdateHandler handler,
    TelegramWebhookSettings settings
) : IHttpFunction
{
    public const string SecretHeader = "X-Telegram-Bot-Api-Secret-Token";

    public async Task HandleAsync(HttpContext context)
    {
        var request = context.Request;
        if (string.IsNullOrWhiteSpace(settings.Secret)
            || !request.Headers.TryGetValue(SecretHeader, out var suppliedSecret)
            || suppliedSecret.Count != 1
            || !CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(settings.Secret),
                Encoding.UTF8.GetBytes(suppliedSecret.ToString())
            ))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        if (!HttpMethods.IsPost(request.Method))
        {
            context.Response.Headers.Allow = HttpMethods.Post;
            context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            return;
        }

        Update? update;
        try
        {
            update = await JsonSerializer.DeserializeAsync<Update>(
                request.Body,
                JsonBotAPI.Options,
                context.RequestAborted
            );
        }
        catch (JsonException)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        if (update is null)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        await handler.HandleAsync(update);
        context.Response.StatusCode = StatusCodes.Status200OK;
    }
}

public sealed record TelegramWebhookSettings(string? Secret)
{
    public static TelegramWebhookSettings FromBotToken(string token) =>
        new(Convert.ToHexStringLower(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(token),
            "telegram2todoist/webhook/v1"u8
        )));
}
