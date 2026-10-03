# Tests the two integrations a deployment talks to first - the Telegram bot and SMTP - from
# this machine, with the real endpoints, before the application is asked to. Writes
# folio\secrets.local.env (git-ignored) so run-local.bat can start the API with the same values.
#
# What it cannot do: create the bot or the app password. Those are yours:
#   Telegram: @BotFather -> /newbot -> copy the token; then open your bot and press Start.
#   Gmail:    Google Account -> Security -> 2-Step Verification -> App passwords -> new one.
$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$envFile = Join-Path $root "folio\secrets.local.env"

$existing = @{}
if (Test-Path $envFile) {
    Get-Content $envFile | ForEach-Object {
        if ($_ -match '^\s*([^#=]+)=(.*)$') { $existing[$matches[1].Trim()] = $matches[2].Trim() }
    }
}

function Ask($key, $prompt, $secret = $false) {
    $current = $existing[$key]
    $hint = if ($current) { " [Enter = keep current]" } else { "" }
    if ($secret) { $value = Read-Host -Prompt "$prompt$hint" -AsSecureString
        $value = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($value)) }
    else { $value = Read-Host -Prompt "$prompt$hint" }
    if ([string]::IsNullOrWhiteSpace($value)) { return $current }
    return $value.Trim()
}

$report = New-Object System.Collections.Generic.List[string]
function Note($line) { Write-Host $line; $report.Add($line) | Out-Null }

Write-Host ""
Write-Host "== Telegram ==" -ForegroundColor Cyan
$token = Ask "Telegram__BotToken" "Bot token from @BotFather" $true
$chatId = $existing["Telegram__ChatId"]

if ($token) {
    try {
        $me = Invoke-RestMethod -Uri "https://api.telegram.org/bot$token/getMe" -TimeoutSec 15
        Note "telegram getMe: ok - @$($me.result.username)"
    } catch {
        Note "telegram getMe: FAILED - $($_.Exception.Message) (wrong token?)"
        $token = $null
    }
}

if ($token) {
    if (-not $chatId) {
        Write-Host "Open your bot in Telegram and press Start (or send any message), then press Enter here."
        Read-Host | Out-Null
        $updates = Invoke-RestMethod -Uri "https://api.telegram.org/bot$token/getUpdates" -TimeoutSec 15
        $chat = $updates.result | ForEach-Object { $_.message.chat } | Where-Object { $_ } | Select-Object -Last 1
        if ($chat) { $chatId = "$($chat.id)"; Note "telegram chat id: $chatId ($($chat.first_name))" }
        else { Note "telegram chat id: NOT FOUND - send the bot a message first, then run again" }
    } else { Note "telegram chat id: $chatId (kept)" }
}

if ($token -and $chatId) {
    # The same shape the application sends: HTML text with an inline keyboard under it.
    $body = @{
        chat_id = $chatId
        parse_mode = "HTML"
        text = "<b>Folio test</b>`nIf you can read this, the bot and the chat id are right. The buttons are the moderation keyboard the real notice carries; pressing them here does nothing until the webhook is pointed at a public address."
        reply_markup = @{ inline_keyboard = @(,@(
            @{ text = "Approve"; callback_data = "test:approve" },
            @{ text = "Reject";  callback_data = "test:reject" },
            @{ text = "Reply";   callback_data = "test:reply" })) }
    } | ConvertTo-Json -Depth 6
    try {
        Invoke-RestMethod -Uri "https://api.telegram.org/bot$token/sendMessage" -Method Post -ContentType "application/json; charset=utf-8" -Body ([System.Text.Encoding]::UTF8.GetBytes($body)) -TimeoutSec 15 | Out-Null
        Note "telegram sendMessage: ok - check your phone"
    } catch { Note "telegram sendMessage: FAILED - $($_.Exception.Message)" }
}

Write-Host ""
Write-Host "== SMTP ==" -ForegroundColor Cyan
$host_ = Ask "Email__Host" "SMTP host (Gmail: smtp.gmail.com)"
$port = Ask "Email__Port" "SMTP port (587)"
if (-not $port) { $port = "587" }
$user = Ask "Email__User" "SMTP user (your address)"
$pass = Ask "Email__Password" "SMTP password / app password" $true
$from = Ask "Email__From" "From address (usually the same)"
if (-not $from) { $from = $user }

if ($host_ -and $user -and $pass) {
    try {
        $client = New-Object System.Net.Mail.SmtpClient($host_, [int]$port)
        $client.EnableSsl = $true
        $client.Credentials = New-Object System.Net.NetworkCredential($user, $pass)
        $mail = New-Object System.Net.Mail.MailMessage($from, $user, "Folio SMTP test", "If this arrived, the SMTP section is right. The real mail carries the CV link.")
        $client.Send($mail)
        Note "smtp send: ok - check the inbox of $user"
    } catch { Note "smtp send: FAILED - $($_.Exception.Message)" }
} else { Note "smtp: skipped (host, user or password missing)" }

$lines = @(
    "Telegram__BotToken=$token",
    "Telegram__ChatId=$chatId",
    "Telegram__WebhookSecret=$($existing['Telegram__WebhookSecret'])",
    "Email__Host=$host_",
    "Email__Port=$port",
    "Email__User=$user",
    "Email__Password=$pass",
    "Email__From=$from",
    "Email__FromName=Folio"
)
Set-Content -Path $envFile -Value $lines -Encoding UTF8
Write-Host ""
Write-Host "Written: $envFile (git-ignored; never commit it)" -ForegroundColor Green
Write-Host ""
Write-Host "== Paste this back (no secrets in it) ==" -ForegroundColor Cyan
$report | ForEach-Object { Write-Host $_ }
