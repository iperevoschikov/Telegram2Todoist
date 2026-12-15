using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Telegram.Bot.Types;
using Telegram2Todoist.Functions;

namespace Telegram2Todoist.Tests;

public class GoogleHttpFunctionsTests
{
    [Test]
    public void BotTokenGeneratesTelegramCompatibleWebhookSecret()
    {
        var settings = TelegramWebhookSettings.FromBotToken("123456:example");

        settings.Secret.Should().Be("9d50398bbbf545613fe1eab9918afa71d71c5b779f3f9d74a1d42b1d2564ada5");
    }

    [TestCase("expected", null)]
    [TestCase("expected", "wrong")]
    [TestCase("expected", "expected,expected")]
    [TestCase("", "expected")]
    public async Task WebhookRejectsInvalidSecretBeforeReadingBody(string secret, string? header)
    {
        var handler = new TelegramHandler();
        var function = new TelegramWebhookFunction(handler, new(secret));
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Post;
        using var unreadableBody = new MemoryStream();
        unreadableBody.Dispose();
        context.Request.Body = unreadableBody;
        if (header != null)
            context.Request.Headers[TelegramWebhookFunction.SecretHeader] = header.Split(',');

        await function.HandleAsync(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        handler.Update.Should().BeNull();
    }

    [TestCase("""{"update_id":42,"message":{"message_id":7,"text":"Проверка"}}""", 200)]
    [TestCase("{", 400)]
    [TestCase("null", 400)]
    public async Task WebhookHandlesRawTelegramJson(string body, int expectedStatus)
    {
        var handler = new TelegramHandler();
        var function = new TelegramWebhookFunction(handler, new("expected"));
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Post;
        context.Request.Headers[TelegramWebhookFunction.SecretHeader] = "expected";
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(body));
        context.Request.Body = stream;

        await function.HandleAsync(context);

        context.Response.StatusCode.Should().Be(expectedStatus);
        if (expectedStatus == 200)
        {
            handler.Update!.Id.Should().Be(42);
            handler.Update.Message!.Text.Should().Be("Проверка");
        }
        else
            handler.Update.Should().BeNull();
    }

    private const string State = "33bbed581c89498e88b9ddc9ae4a3189";

    [TestCase("", false, 400)]
    [TestCase("?code=a&code=b&state=" + State, true, 400)]
    [TestCase("?code=a&state=invalid", true, 400)]
    [TestCase("?code=a&state=" + State, false, 404)]
    [TestCase("?code=a%2Bb&state=" + State, true, 302)]
    public async Task OAuthMapsQueryAndRedirect(string query, bool authorized, int expectedStatus)
    {
        var handler = new OAuthHandler(authorized);
        var function = new TodoistOAuthFunction(handler, new("test_bot"));
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Get;
        context.Request.QueryString = new QueryString(query);

        await function.HandleAsync(context);

        context.Response.StatusCode.Should().Be(expectedStatus);
        if (expectedStatus == 302)
        {
            handler.Query.Should().Be(("a+b", State));
            context.Response.Headers.Location.ToString().Should().Be("https://t.me/test_bot");
        }
        else if (expectedStatus == 400)
            handler.Query.Should().BeNull();
    }

    private sealed class TelegramHandler : ITelegramUpdateHandler
    {
        public Update? Update { get; private set; }

        public Task HandleAsync(Update update)
        {
            Update = update;
            return Task.CompletedTask;
        }
    }

    private sealed class OAuthHandler(bool authorized) : ITodoistOAuthHandler
    {
        public (string Code, string State)? Query { get; private set; }

        public Task<bool> AuthorizeAsync(string code, string state)
        {
            Query = (code, state);
            return Task.FromResult(authorized);
        }
    }
}
