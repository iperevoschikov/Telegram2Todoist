#!/usr/bin/env bash
set -euo pipefail

if [[ ${1:-} == --help || $# -lt 2 || $# -gt 3 || ( $# == 3 && $3 != --create ) ]]; then
    echo "Usage: bash scripts/deploy-gcp.sh <test|prod> <git-ref> [--create]"
    echo "For test deployment, set TEST_BOT_USERNAME to the test bot username without @."
    [[ $# == 1 && ${1:-} == --help ]] && exit 0
    exit 2
fi

project=telegram2todoist
region=europe-north1
environment=$1
case "$environment" in
    test)
        database=telegram2todoist-test
        bot_username=${TEST_BOT_USERNAME:?Set TEST_BOT_USERNAME for test deployment}
        ;;
    prod)
        database=telegram2todoist
        bot_username=todoist_forward_bot
        ;;
    *) echo "Use test or prod." >&2; exit 2 ;;
esac
if [[ ! $bot_username =~ ^[A-Za-z0-9_]{5,32}$ ]]; then
    echo "Invalid Telegram bot username." >&2
    exit 2
fi

repo_dir=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
commit=$(git -C "$repo_dir" rev-parse --verify --end-of-options "$2^{commit}")
prefix="t2t-$environment"
webhook="telegram2todoist-$environment-webhook"
oauth="telegram2todoist-$environment-oauth"
function_args=(--project="$project" --region="$region" --gen2)
create=${3:-}

if [[ $create == --create ]]; then
    existing=$(gcloud functions list --project="$project" --regions="$region" --v2 \
        --format='value(name.basename())')
    for secret in telegram-token telegram-webhook-secret todoist-client-id todoist-client-secret; do
        state=$(gcloud secrets versions describe 1 --secret="$prefix-$secret" \
            --project="$project" --format='value(state)')
        if [[ $state != ENABLED ]]; then
            echo "Enable version 1 for $prefix-$secret before deploying." >&2
            exit 1
        fi
    done
else
    gcloud functions describe "$oauth" "${function_args[@]}" --format=none
    gcloud functions describe "$webhook" "${function_args[@]}" --format=none
fi

source_dir=$(mktemp -d "${TMPDIR:-/tmp}/telegram2todoist-deploy.XXXXXX")
trap 'rm -rf -- "$source_dir"' EXIT
git -C "$repo_dir" archive "$commit" Telegram2Todoist.Functions | tar -xf - -C "$source_dir"

deploy_args=(
    "${function_args[@]}" --runtime=dotnet10 --source="$source_dir"
    --set-build-env-vars=GOOGLE_BUILDABLE=Telegram2Todoist.Functions/Telegram2Todoist.Functions.csproj
    --build-service-account="projects/$project/serviceAccounts/t2t-build@$project.iam.gserviceaccount.com"
    --trigger-http --memory=512Mi --timeout=60s --max-instances=2 --quiet
)
common_env="FIRESTORE_PROJECT_ID=$project,FIRESTORE_DATABASE_ID=$database"
common_secrets="TG_ACCESS_TOKEN=$prefix-telegram-token:1,TODOIST_AUTH_CLIENT_ID=$prefix-todoist-client-id:1"

deploy() {
    local name=$1
    shift
    if [[ $create == --create ]] && ! grep -Fxq "$name" <<< "$existing"; then
        set -- --allow-unauthenticated "$@"
    fi
    gcloud functions deploy "$name" "${deploy_args[@]}" "$@"
}

echo "Deploying $commit to $project/$region ($environment)"
deploy "$oauth" \
    --entry-point=Telegram2Todoist.Functions.TodoistOAuthFunction \
    --service-account="$prefix-oauth@$project.iam.gserviceaccount.com" \
    --update-env-vars="$common_env,TG_BOT_USERNAME=$bot_username" \
    --update-secrets="$common_secrets,TODOIST_AUTH_CLIENT_SECRET=$prefix-todoist-client-secret:1"
deploy "$webhook" \
    --entry-point=Telegram2Todoist.Functions.TelegramWebhookFunction \
    --service-account="$prefix-webhook@$project.iam.gserviceaccount.com" \
    --update-env-vars="$common_env" \
    --update-secrets="$common_secrets,TG_WEBHOOK_SECRET=$prefix-telegram-webhook-secret:1"
