#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
export DOTNET_CLI_HOME="${DOTNET_CLI_HOME:-$HOME/.dotnet}"

echo "Building SentimentSuite solution..."
dotnet build "$ROOT_DIR/SentimentSuite.slnx" -c Release

echo "Starting TechVibe Buyer Website on http://localhost:5101 ..."
dotnet run --no-build -c Release --project "$ROOT_DIR/src/StorefrontApp" --urls "http://127.0.0.1:5101" &
STORE_PID=$!

echo "Starting VibeSense AI Admin Website on http://localhost:5102 ..."
dotnet run --no-build -c Release --project "$ROOT_DIR/src/AdminSentimentApp" --urls "http://127.0.0.1:5102" &
ADMIN_PID=$!

cleanup() {
  echo "Stopping servers..."
  kill "$STORE_PID" "$ADMIN_PID" 2>/dev/null || true
}
trap cleanup EXIT INT TERM

echo "Both websites are running separately:"
echo "  1) Buyer Website (TechVibe):            http://localhost:5101"
echo "  2) Seller/Admin Website (VibeSense AI): http://localhost:5102"
wait
