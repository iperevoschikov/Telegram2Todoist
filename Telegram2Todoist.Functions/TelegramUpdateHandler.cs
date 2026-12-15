using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;
using Telegram2Todoist.Functions.Storage;
using Telegram2Todoist.Functions.Todoist;

namespace Telegram2Todoist.Functions;

public interface ITelegramUpdateHandler
{
    Task HandleAsync(Update update);
}

public class TelegramUpdateHandler(
    ITelegramBotClient telegramClient,
    UsersStorage usersStorage,
    ILogger<TelegramUpdateHandler> logger,
    TodoistApiClientFactory todoistApiClientFactory,
    TodoistAuthClient todoistAuthClient,
    AuthStateStorage authStateStorage
) : ITelegramUpdateHandler
{
    public async Task HandleAsync(Update update)
    {
        var message = update.Message;
        if (message?.From is not { } sender)
            return;

        try
        {
            var userId = sender.Id;
            var authToken = await usersStorage.GetAccessTokenFor(userId);

            if (string.IsNullOrEmpty(authToken))
            {
                var state = await authStateStorage.CreateAuthState(userId);

                await telegramClient.SendMessage(
                    message.Chat.Id,
                    "Для работы необходимо дать боту разрешение создавать задачи в вашем Todoist",
                    replyMarkup: new InlineKeyboardMarkup(
                        InlineKeyboardButton.WithUrl(
                            "Авторизовать бота",
                            todoistAuthClient.GetAuthUrl(state)
                        )
                    )
                );

                return;
            }

            var title =
                BuildContactName(update.Message?.ForwardFrom)
                ?? (
                    update.Message?.ForwardSenderName == null
                        ? null
                        : Regex.Unescape(update.Message?.ForwardSenderName!)
                )
                ?? BuildContactName(update.Message?.From)
                ?? "Задача из Telegram";
            var description = TelegramMessageEntitiesFormatter.ToMarkdown(update.Message);

            if (message.ReplyMarkup != null)
            {
                var urls = message.ReplyMarkup.InlineKeyboard.SelectMany(r =>
                    r.Where(b => !string.IsNullOrEmpty(b.Url))
                        .Select(b => $"[{b.Text ?? b.Url}]({b.Url})")
                );
                if (urls.Any())
                {
                    description += "\nИзвлеченные ссылки:\n" + string.Join("\n", urls);
                }
            }

            await todoistApiClientFactory
                .Create(authToken)
                .CreateTaskAsync(
                    title,
                    description,
                    DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5))
                );

            await telegramClient.SendMessage(
                message.Chat.Id,
                "✔",
                replyParameters: new ReplyParameters { MessageId = message.Id }
            );
        }
        catch (Exception e)
        {
            logger.LogError(
                "Could not process Telegram update {UpdateId}: {ErrorType}",
                update.Id,
                e.GetType().Name
            );

            await telegramClient.SendMessage(
                message.Chat.Id,
                "Не смог создать задачу",
                replyParameters: new ReplyParameters { MessageId = message.Id }
            );
        }
    }

    private static string? BuildContactName(User? user)
    {
        return user == null ? null : $"{user.FirstName} {user.LastName}";
    }
}
