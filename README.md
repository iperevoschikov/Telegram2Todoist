# Telegram2Todoist
Create todoist tasks by writing or forwarding messages to https://t.me/todoist_forward_bot

## Google Cloud deployment

The two HTTP functions use .NET 10 in project `telegram2todoist`, region `europe-north1`.

| Environment | Telegram webhook | Todoist OAuth callback | Firestore database |
|---|---|---|---|
| Test | `telegram2todoist-test-webhook` | `telegram2todoist-test-oauth` | `telegram2todoist-test` |
| Production | `telegram2todoist-prod-webhook` | `telegram2todoist-prod-oauth` | `telegram2todoist` |

Both functions use Application Default Credentials via their runtime service accounts.
The production database is the existing database: `users` and `auth_states` do not need to be copied.

### First deployment and test

1. In Secret Manager, enable version `1` for `t2t-<test|prod>-telegram-token`,
   `t2t-<test|prod>-telegram-webhook-secret`, `t2t-<test|prod>-todoist-client-id`,
   and `t2t-<test|prod>-todoist-client-secret`. Use an independent bot and Todoist OAuth app
   for test. Upload secrets directly to Secret Manager; keep values out of shell arguments and logs.
   The existing integration stores access tokens only. New Todoist apps normally issue
   one-hour tokens, so complete the initial test within that window. Reuse the production
   OAuth app and verify its current token mode before switching; do not enable refresh tokens
   on the production app as part of this migration.
2. Set `TEST_BOT_USERNAME` to the test bot username without `@` and run
   `bash scripts/deploy-gcp.sh test <git-ref> --create`. Use
   `gcloud functions describe <name> --gen2 --region=europe-north1 --project=telegram2todoist --format='value(serviceConfig.uri)'`
   to retrieve the two deployed HTTPS URLs. Confirm the services are ready.
3. Check that the webhook returns `403` for a POST without the Telegram secret header and
   that the OAuth callback returns `400` without parameters. Set the test Todoist app's
   registered OAuth redirect URL to the test callback and register the test Telegram webhook
   with its webhook secret as `secret_token`.
4. In the approved private test chat, send a message, finish the Todoist authorization,
   then send or forward a formatted message. Verify the OAuth success reply, the webhook's
   `✔` reply, and the actual Todoist task's title, description and due date. Check for delivery
   errors in Telegram `getWebhookInfo`.

### Production cutover and rollback

1. Before editing either production route, save the effective Telegram `getWebhookInfo`
   settings and Todoist's registered redirect URL in restricted storage. Capture the old
   `secret_token` and custom certificate separately if used; Telegram does not return their
   values. Keep both Yandex functions available for rollback.
2. After the test passes, run `bash scripts/deploy-gcp.sh prod <git-ref> --create`.
   Repeat the HTTP checks. Before registering the new Telegram URL, send an authenticated
   test update for an already-authorized account in the approved private chat and verify
   the real Todoist task. Keep the existing Telegram webhook and Todoist redirect URL
   in service until cutover approval.
3. With cutover approval, change the production Todoist app's registered redirect URL
   to the new callback. Verify a fresh authorization from the private test account
   while Telegram is still routed to Yandex (both routes use the same Firestore database).
   Keep a single registered redirect URL: authorization links omit `redirect_uri`.
   Then register the new Telegram webhook with `secret_token` and
   `drop_pending_updates=false`, preserving the existing `allowed_updates` and `max_connections`.
   Check `getWebhookInfo` and verify a real message through the production bot.
   Verify both functions' ready revisions and traffic.
4. If cutover fails, restore the previous Todoist redirect URL and Telegram webhook settings
   without dropping pending updates. Send another message to confirm the previous path works.

`bash scripts/deploy-gcp.sh <test|prod> <git-ref>` updates existing functions from the
specified Git commit and preserves their invocation IAM. Releases tagged `vX.Y.Z` on `main`
run tests and update production via GitHub Workload Identity Federation. Neither an update
nor a tag changes the Telegram webhook or the Todoist redirect URL.
