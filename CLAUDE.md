# CLAUDE.md

Telegram2Todoist turns written or forwarded Telegram messages into Todoist tasks.
Deployment and cutover instructions are in `README.md`.

## Commands

```bash
dotnet test Telegram2Todoist.sln
dotnet test --filter "FullyQualifiedName~TelegramMessageEntitiesFormatterTests"
```

The tests use NUnit and FluentAssertions. `GoogleHttpFunctionsTests` invokes both
HTTP entrypoints with `DefaultHttpContext` and substituted handlers.

## Architecture

- `TelegramWebhookFunction` validates the Telegram secret header, reads a raw `Update`,
  and calls `TelegramUpdateHandler`. The handler either sends a Todoist OAuth link or
  creates a task. `TelegramMessageEntitiesFormatter` converts Telegram message entities
  into Markdown for the task description.
- `TodoistOAuthFunction` validates the callback query and calls `TodoistOAuthHandler`
  to exchange the authorization code, store the token and notify the user.
- `FunctionStartup` registers shared clients and Firestore via Application Default
  Credentials. The test and production environments use separate Firestore databases.
  The `users` collection stores Todoist access tokens; `auth_states` stores short-lived
  OAuth state IDs. The Todoist client secret is needed only by the callback.
- GitHub Actions tests releases and deploys the two Cloud Run functions via
  `scripts/deploy-gcp.sh`. Deploying the functions does not change external routing.
