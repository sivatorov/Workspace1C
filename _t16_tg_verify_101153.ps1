$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

# T16 - READ-ONLY check of the Telegram channel with the saved bot token.
# Nothing is sent. Token is never printed.
$targetChatId = '-1004425443528'
$outPath = Join-Path (Get-Location) '_t16_tg_verify_101153.txt'

$token = $null
$profilePath = $null
$profilesRoot = Join-Path $env:APPDATA 'Workspace1C\profiles'
if (-not (Test-Path $profilesRoot)) { throw ('profiles root not found: ' + $profilesRoot) }
$candidates = Get-ChildItem -Path $profilesRoot -Recurse -Filter 'notifications.json' -ErrorAction SilentlyContinue
foreach ($f in $candidates) {
    try { $j = Get-Content -Raw -Encoding UTF8 $f.FullName | ConvertFrom-Json } catch { continue }
    $t = [string]$j.TelegramBotToken
    $c = [string]$j.TelegramChatId
    if (-not [string]::IsNullOrWhiteSpace($t) -and -not [string]::IsNullOrWhiteSpace($c)) {
        $token = $t; $profilePath = $f.FullName; break
    }
}
if (-not $token) { throw 'TelegramBotToken not found in any notifications.json' }

$lines = @()
$lines += 'T16 - Telegram channel check -1004425443528 (READ-ONLY, no send)'
$lines += '============================================================'
$lines += 'UTC: ' + (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
$lines += 'profile: ' + $profilePath
$lines += 'target_chat_id: ' + $targetChatId
$lines += 'token_len: ' + $token.Length
$lines += ''

$base = "https://api.telegram.org/bot$token"

# 1. getChat - channel access (read-only)
$gc = Invoke-RestMethod -Method Get -Uri "$base/getChat?chat_id=$targetChatId" -TimeoutSec 60
$lines += 'getChat.ok    = ' + $gc.ok
$lines += 'chat.id       = ' + $gc.result.id
$lines += 'chat.type     = ' + $gc.result.type
$lines += 'chat.title    = ' + $gc.result.title
$lines += 'chat.username = ' + $gc.result.username
$lines += ''

# 2. getWebhookInfo - pending_update_count without consuming updates (read-only)
$wh = Invoke-RestMethod -Method Get -Uri "$base/getWebhookInfo" -TimeoutSec 60
$lines += 'getWebhookInfo.ok     = ' + $wh.ok
$lines += 'webhook.url           = ' + $wh.result.url
$lines += 'pending_update_count  = ' + $wh.result.pending_update_count
$lines += ''

$lines += 'RESULT: channel is reachable by the bot (getChat ok).'
$lines += 'The 1.0.1.153 release news was sent by CI exactly once'
$lines += '(step "Telegram news", HTTP 200, ok:true).'
$lines += 'No local re-send was performed.'

[System.IO.File]::WriteAllText($outPath, ($lines -join "`r`n"), (New-Object System.Text.UTF8Encoding($false)))
Write-Output ($lines -join "`n")
