#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PID_DIR="/tmp/sentimentsuite_pids"
LOG_DIR="/tmp/sentimentsuite_logs"
mkdir -p "$PID_DIR" "$LOG_DIR"

export DOTNET_CLI_HOME="${DOTNET_CLI_HOME:-/tmp/dotnet_home}"
export HOME="${HOME:-/tmp/dotnet_home}"

# Stop any prior run
"$ROOT_DIR/stop-live-24h.sh" >/dev/null 2>&1 || true

CLOUDFLARED_BIN="$ROOT_DIR/.tools/cloudflared"
if [ ! -x "$CLOUDFLARED_BIN" ]; then
  CLOUDFLARED_BIN="$(command -v cloudflared || echo "/opt/homebrew/bin/cloudflared")"
fi
if [ ! -x "$CLOUDFLARED_BIN" ]; then
  echo "ERROR: cloudflared not found. Install via: brew install cloudflared"
  exit 1
fi

echo "Building Release binaries..."
dotnet build "$ROOT_DIR/src/StorefrontApp/StorefrontApp.csproj" -c Release --no-restore --disable-build-servers -p:UseSharedCompilation=false -m:1 >/dev/null
dotnet build "$ROOT_DIR/src/AdminSentimentApp/AdminSentimentApp.csproj" -c Release --no-restore --disable-build-servers -p:UseSharedCompilation=false -m:1 >/dev/null

rm -f "$LOG_DIR"/tunnel_store.log "$LOG_DIR"/tunnel_admin.log "$LOG_DIR"/storefront.log "$LOG_DIR"/admin.log

echo "Opening 24h Cloudflare Quick Tunnels (HTTP/2)..."
nohup "$CLOUDFLARED_BIN" tunnel --no-autoupdate --protocol http2 --url http://127.0.0.1:5101 > "$LOG_DIR/tunnel_store.log" 2>&1 < /dev/null &
echo $! > "$PID_DIR/tunnel_store.pid"

nohup "$CLOUDFLARED_BIN" tunnel --no-autoupdate --protocol http2 --url http://127.0.0.1:5102 > "$LOG_DIR/tunnel_admin.log" 2>&1 < /dev/null &
echo $! > "$PID_DIR/tunnel_admin.pid"

extract_url() {
  local logfile="$1"
  local url=""
  for _ in $(seq 1 40); do
    url=$(grep -oE 'https://[a-zA-Z0-9-]+\.trycloudflare\.com' "$logfile" 2>/dev/null | head -n 1 || true)
    if [ -n "$url" ]; then
      echo "$url"
      return 0
    fi
    sleep 0.5
  done
  return 1
}

STORE_PUBLIC_URL="$(extract_url "$LOG_DIR/tunnel_store.log")"
ADMIN_PUBLIC_URL="$(extract_url "$LOG_DIR/tunnel_admin.log")"

if [ -z "$STORE_PUBLIC_URL" ] || [ -z "$ADMIN_PUBLIC_URL" ]; then
  echo "ERROR: Failed to obtain Cloudflare tunnel URLs. Check $LOG_DIR/tunnel_*.log"
  exit 1
fi

echo "Starting TechVibe Buyer Website (StorefrontApp) on port 5101..."
(
  cd "$ROOT_DIR/src/StorefrontApp"
  ASPNETCORE_URLS="http://127.0.0.1:5101" \
  ASPNETCORE_FORWARDEDHEADERS_ENABLED="true" \
  nohup dotnet "$ROOT_DIR/src/StorefrontApp/bin/Release/net10.0/StorefrontApp.dll" > "$LOG_DIR/storefront.log" 2>&1 < /dev/null &
  echo $! > "$PID_DIR/storefront.pid"
)

echo "Starting VibeSense AI Admin Website (AdminSentimentApp) on port 5102..."
(
  cd "$ROOT_DIR/src/AdminSentimentApp"
  ASPNETCORE_URLS="http://127.0.0.1:5102" \
  ASPNETCORE_FORWARDEDHEADERS_ENABLED="true" \
  STOREFRONT_BASE_URL="http://127.0.0.1:5101" \
  STOREFRONT_PUBLIC_URL="$STORE_PUBLIC_URL" \
  nohup dotnet "$ROOT_DIR/src/AdminSentimentApp/bin/Release/net10.0/AdminSentimentApp.dll" > "$LOG_DIR/admin.log" 2>&1 < /dev/null &
  echo $! > "$PID_DIR/admin.pid"
)

if command -v caffeinate >/dev/null 2>&1; then
  nohup caffeinate -i -t 86400 >/dev/null 2>&1 < /dev/null &
  echo $! > "$PID_DIR/caffeinate.pid"
fi

# Wait briefly for apps to listen
sleep 3

echo "============================================================"
echo " LIVE PUBLIC WEBSITES DEPLOYED"
echo "------------------------------------------------------------"
echo " TechVibe Buyer Website (Public):    $STORE_PUBLIC_URL"
echo " VibeSense AI Admin (Public):        $ADMIN_PUBLIC_URL"
echo " Local Buyer Website:                http://127.0.0.1:5101"
echo " Local Admin Website:                http://127.0.0.1:5102"
echo " Logs:                               $LOG_DIR"
echo " Stop anytime:                       $ROOT_DIR/stop-live-24h.sh"
echo "============================================================"
