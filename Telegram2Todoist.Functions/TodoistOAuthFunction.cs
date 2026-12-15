using Google.Cloud.Functions.Framework;
using Google.Cloud.Functions.Hosting;
using Microsoft.AspNetCore.Http;

namespace Telegram2Todoist.Functions;

[FunctionsStartup(typeof(TodoistOAuthStartup))]
public class TodoistOAuthFunction(
    ITodoistOAuthHandler handler,
    TodoistOAuthSettings settings
) : IHttpFunction
{
    public async Task HandleAsync(HttpContext context)
    {
        var request = context.Request;
        if (!HttpMethods.IsGet(request.Method))
        {
            context.Response.Headers.Allow = HttpMethods.Get;
            context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            return;
        }

        var code = request.Query["code"];
        var state = request.Query["state"];
        if (code.Count != 1
            || string.IsNullOrWhiteSpace(code[0])
            || state.Count != 1
            || !Guid.TryParseExact(state[0], "N", out _))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        if (!await handler.AuthorizeAsync(code[0]!, state[0]!))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        context.Response.Redirect($"https://t.me/{settings.BotUsername}");
    }
}

public sealed record TodoistOAuthSettings(string BotUsername);
