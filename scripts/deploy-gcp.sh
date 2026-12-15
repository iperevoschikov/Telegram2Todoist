#!/usr/bin/env bash
set -euo pipefail

if [[ ${1:-} == --help || $# -lt 1 || $# -gt 2 || ( $# == 2 && $2 != --create ) ]]; then
    echo "Usage: bash scripts/deploy-gcp.sh <git-ref> [--create]"
    [[ $# == 1 && ${1:-} == --help ]] && exit 0
    exit 2
fi

project=telegram2todoist
region=europe-north1
repo_dir=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
commit=$(git -C "$repo_dir" rev-parse --verify --end-of-options "$1^{commit}")
webhook=telegram2todoist-webhook
oauth=telegram2todoist-oauth
function_args=(--project="$project" --region="$region" --gen2)
create=${2:-}

if [[ $create == --create ]]; then
    existing=$(gcloud functions list --project="$project" --regions="$region" --v2 \
        --format='value(name.basename())')
    for secret in t2t-telegram-token t2t-telegram-webhook-secret t2t-todoist-client-id t2t-todoist-client-secret; do
        if ! state=$(gcloud secrets versions describe 1 --secret="$secret" \
            --project="$project" --format='value(state)') || [[ $state != ENABLED ]]; then
            echo "Enable version 1 for $secret before deploying." >&2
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
common_env="FIRESTORE_PROJECT_ID=$project,FIRESTORE_DATABASE_ID=telegram2todoist"
common_secrets="TG_ACCESS_TOKEN=t2t-telegram-token:1,TODOIST_AUTH_CLIENT_ID=t2t-todoist-client-id:1"

deploy() {
    local name=$1
    shift
    if [[ $create == --create ]] && ! grep -Fxq "$name" <<< "$existing"; then
        set -- --allow-unauthenticated "$@"
    fi
    gcloud functions deploy "$name" "${deploy_args[@]}" "$@"
}

echo "Deploying $commit to $project/$region"
deploy "$oauth" \
    --entry-point=Telegram2Todoist.Functions.TodoistOAuthFunction \
    --service-account="t2t-oauth@$project.iam.gserviceaccount.com" \
    --update-env-vars="$common_env,TG_BOT_USERNAME=todoist_forward_bot" \
    --update-secrets="$common_secrets,TODOIST_AUTH_CLIENT_SECRET=t2t-todoist-client-secret:1"
deploy "$webhook" \
    --entry-point=Telegram2Todoist.Functions.TelegramWebhookFunction \
    --service-account="t2t-webhook@$project.iam.gserviceaccount.com" \
    --update-env-vars="$common_env" \
    --update-secrets="$common_secrets,TG_WEBHOOK_SECRET=t2t-telegram-webhook-secret:1"
