#!/usr/bin/env bash
set -euo pipefail

PID_DIR="/tmp/sentimentsuite_pids"
if [ -d "$PID_DIR" ]; then
  for f in "$PID_DIR"/*.pid; do
    [ -e "$f" ] || continue
    pid="$(cat "$f" || true)"
    if [ -n "$pid" ] && kill -0 "$pid" 2>/dev/null; then
      kill "$pid" 2>/dev/null || true
    fi
    rm -f "$f"
  done
fi
echo "Stopped live servers and tunnels."
