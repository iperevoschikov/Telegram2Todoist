# Telegram2Todoist
Create Todoist tasks by writing or forwarding messages to https://t.me/todoist_forward_bot.

## Google Cloud deployment

The .NET 10 HTTP functions `telegram2todoist-webhook` and `telegram2todoist-oauth` run in
project `telegram2todoist`, region `europe-north1`. Both use Application Default Credentials
and the existing Firestore database `telegram2todoist`; `users` and `auth_states` do not need
to be copied. Use these same functions for pre-cutover verification and live traffic.

### Deploy and verify

1. Enable version `1` for the three secrets in Secret Manager: `t2t-telegram-token`,
   `t2t-todoist-client-id`, and `t2t-todoist-client-secret`.
   Use the existing bot and Todoist OAuth app. Keep secret values out of shell arguments
   and logs. Verify the Todoist app's current token mode; the integration stores access
   tokens only, so do not enable refresh tokens as part of this migration.
2. Run `bash scripts/deploy-gcp.sh <git-ref> --create`. Use
   `gcloud functions describe <name> --gen2 --region=europe-north1 --project=telegram2todoist --format='value(serviceConfig.uri)'`
   to retrieve the two deployed HTTPS URLs. Confirm the services are ready.
3. Keep Telegram and Todoist routed to Yandex during initial verification. Check that
   a POST without the Telegram secret header returns `403` and that the OAuth callback
   returns `400` without parameters. Send an authenticated test update directly to the
   new webhook for an already-authorized account in the approved private chat. Verify the
   `✔` reply and the Todoist task's title, description and due date.

### Cutover and rollback

1. Save the effective Telegram `getWebhookInfo` settings and Todoist's registered redirect
   URL in restricted storage. Capture the old `secret_token` and custom certificate separately
   if used; Telegram does not return their values. Keep both Yandex functions available for rollback.
2. With cutover approval, change the existing Todoist app's registered redirect URL to the
   Google Cloud callback. Keep a single registered redirect URL: authorization links omit
   `redirect_uri`. Verify a fresh authorization from the private test account while Telegram
   is still routed to Yandex. Both routes use the same Firestore database.
3. Register the Google Cloud Telegram webhook with the derived `secret_token` and
   `drop_pending_updates=false`, preserving the existing `allowed_updates` and `max_connections`.
   Check `getWebhookInfo` and verify a real message through the bot. Verify both functions'
   ready revisions and traffic.
4. If cutover fails, restore the previous Todoist redirect URL and Telegram webhook settings
   without dropping pending updates. Send another message to confirm the previous path works.

`bash scripts/deploy-gcp.sh <git-ref>` updates existing functions from the specified Git commit
and preserves their invocation IAM. Releases tagged `vX.Y.Z` on `main` run tests and deploy
via GitHub Workload Identity Federation. Neither an update nor a tag changes external routing.

The webhook's `secret_token` is the lowercase hex HMAC-SHA256 of the UTF-8 string
`telegram2todoist/webhook/v1`, keyed by the exact UTF-8 bot token from Secret Manager.
Use that value for `setWebhook` and for the `X-Telegram-Bot-Api-Secret-Token` header
on direct test requests. Never send the raw bot token in that header. If the bot
token changes, update the function's secret version and re-register the webhook with
the corresponding derived value.
