using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram2Todoist.Functions.Storage;
using Telegram2Todoist.Functions.Todoist;

namespace Telegram2Todoist.Functions;

public interface ITodoistOAuthHandler
{
    Task<bool> AuthorizeAsync(string code, string state);
}

public class TodoistOAuthHandler(
    TodoistAuthClient todoistAuth,
    AuthStateStorage authStateStorage,
    UsersStorage usersStorage,
    ITelegramBotClient telegramClient,
    ILogger<TodoistOAuthHandler> logger
) : ITodoistOAuthHandler
{
    public async Task<bool> AuthorizeAsync(string code, string state)
    {
        var userId = await authStateStorage.GetUserIdForState(state);
        if (userId == null)
            return false;

        var accessToken = await todoistAuth.ObtainAccessToken(code);
        await usersStorage.SetAccessTokenFor(userId.Value, accessToken);

        try
        {
            await telegramClient.SendMessage(
                userId,
                "Бот успешно авторизован.\n"
                    + "Просто отправляйте сюда сообщения, а я буду превращать их в задачи."
            );
        }
        catch
        {
            logger.LogWarning("Unable to send telegram message for user {UserId}", userId);
        }

        return true;
    }
}
