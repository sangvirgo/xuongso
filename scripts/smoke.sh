#!/usr/bin/env bash
set -euo pipefail

api_url=${API_URL:-http://127.0.0.1:8080}
api_url=${api_url%/}
demo_password=${DEMO_PASSWORD:-XuongSo-Demo!2026}
qr=${SMOKE_QR:-DEMO-NEW-01}
step="Check local dependencies"
trap 'printf "FAIL %s\n" "$step" >&2' ERR

pass() {
    printf 'PASS %s\n' "$step"
}

command -v curl >/dev/null
command -v jq >/dev/null
pass

request() {
    local token=$1
    shift
    if [[ -n $token ]]; then
        curl --fail-with-body --silent --show-error --connect-timeout 10 --max-time 30 \
            -H "Authorization: Bearer $token" "$@"
    else
        curl --fail-with-body --silent --show-error --connect-timeout 10 --max-time 30 "$@"
    fi
}

login() {
    local username=$1
    request '' -H 'Content-Type: application/json' \
        --data "$(jq -n --arg username "$username" --arg password "$demo_password" '{username: $username, password: $password}')" \
        "$api_url/api/auth/login" | jq -er '.accessToken | select(length > 0)'
}

step="Check API liveness"
request '' "$api_url/health/live" | jq -e '.status == "ok"' >/dev/null
pass

step="Sign in as totruong1"
team_lead=$(login totruong1)
pass

step="Scan demo bundle and select the first operation and worker"
bundle=$(request "$team_lead" "$api_url/api/production/bundles/by-qr/$qr")
bundle_id=$(jq -er '.bundleId' <<<"$bundle")
order_id=$(jq -er '.workOrderId' <<<"$bundle")
line_id=$(jq -er '.lineId' <<<"$bundle")
route=$(request "$team_lead" "$api_url/api/production/orders/$order_id/route")
operation_id=$(jq -er 'min_by(.sequence).id' <<<"$route")
rate=$(jq -er 'min_by(.sequence).pieceRate' <<<"$route")
workers=$(request "$team_lead" "$api_url/api/production/lines/$line_id/workers")
worker_id=$(jq -er '.[0].id' <<<"$workers")
pass

step="Record one good unit"
work_date=${SMOKE_WORK_DATE:-$(TZ=Asia/Ho_Chi_Minh date +%F)}
output=$(jq -n --argjson bundleId "$bundle_id" --argjson operationId "$operation_id" \
    --argjson workerId "$worker_id" --arg workDate "$work_date" \
    '{bundleId: $bundleId, operationId: $operationId, workerId: $workerId,
      goodQuantity: 1, defectQuantity: 0, workDate: $workDate}')
entry_id=$(request "$team_lead" -H 'Content-Type: application/json' --data "$output" \
    "$api_url/api/production/output" | jq -er '.id')
pass

step="Sign in as quandoc"
supervisor=$(login quandoc)
pass

step="Approve the recorded output"
approval=$(jq -n --arg workDate "$work_date" --argjson lineId "$line_id" '{workDate: $workDate, lineId: $lineId}')
request "$supervisor" -H 'Content-Type: application/json' --data "$approval" "$api_url/api/payroll/approvals" |
    jq -e '.approved >= 1' >/dev/null
pass

step="Sign in as ketoan and find the recorded day's open period"
accountant=$(login ketoan)
period_id=$(request "$accountant" "$api_url/api/payroll/periods" |
    jq -er --arg date "$work_date" \
        '.[] | select(.lockedAt == null and .fromDate <= $date and .toDate >= $date) | .id')
pass

step="Verify the piece rate and total on the worker payslip"
payslip_url="$api_url/api/payroll/periods/$period_id/workers/$worker_id/payslip"
request "$accountant" "$payslip_url" |
    jq -e --argjson rate "$rate" --argjson entry "$entry_id" \
        '(.lines | any(.entryId == $entry and .goodQuantity == 1 and .amount == $rate))
          and ((.total - ([.lines[] | .goodQuantity * .pieceRate] | add)) | fabs < 0.0001)' >/dev/null
pass
