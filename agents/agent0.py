"""
agent0.py — Swan Swarm Visualizer, Phase 1
Sends a JSON heartbeat once per second to the dashboard TCP listener.

Config: reads HOST and PORT from environment variables or falls back to defaults.
  SWAN_HOST  (default: 127.0.0.1)
  SWAN_PORT  (default: 9000)

Reconnect policy: retry every 3 s, max 10 attempts, then exit with code 1.
"""

import json
import os
import socket
import sys
import time
from datetime import datetime, timezone

AGENT_ID: int = 0
BOSS_ID: int | None = None

HOST: str = os.environ.get("SWAN_HOST", "127.0.0.1")
PORT: int = int(os.environ.get("SWAN_PORT", "9000"))

MAX_ATTEMPTS: int = 10
RETRY_DELAY_S: float = 3.0
HEARTBEAT_INTERVAL_S: float = 1.0


def build_heartbeat() -> bytes:
    msg = {
        "id": AGENT_ID,
        "boss_id": BOSS_ID,
        "type": "heartbeat",
        "payload": {},
        "ts": datetime.now(timezone.utc).isoformat(),
    }
    return (json.dumps(msg, separators=(",", ":")) + "\n").encode("utf-8")


def run_session(sock: socket.socket) -> None:
    """Send heartbeats until the socket dies or KeyboardInterrupt."""
    print(f"[agent0] Connected to {HOST}:{PORT}", flush=True)
    while True:
        frame = build_heartbeat()
        sock.sendall(frame)
        print(f"[agent0] sent: {frame.decode().strip()}", flush=True)
        time.sleep(HEARTBEAT_INTERVAL_S)


def main() -> None:
    attempt = 0
    while attempt < MAX_ATTEMPTS:
        attempt += 1
        print(
            f"[agent0] Connecting to {HOST}:{PORT} (attempt {attempt}/{MAX_ATTEMPTS})...",
            flush=True,
        )
        try:
            with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as sock:
                sock.connect((HOST, PORT))
                attempt = 0  # reset on successful connection
                run_session(sock)
        except KeyboardInterrupt:
            print("[agent0] Interrupted by user. Exiting.", flush=True)
            sys.exit(0)
        except OSError as exc:
            print(f"[agent0] Socket error: {exc}", file=sys.stderr, flush=True)
        except Exception as exc:  # noqa: BLE001
            print(f"[agent0] Unexpected error: {exc}", file=sys.stderr, flush=True)

        if attempt < MAX_ATTEMPTS:
            print(
                f"[agent0] Retrying in {RETRY_DELAY_S:.0f}s...",
                flush=True,
            )
            time.sleep(RETRY_DELAY_S)

    print(
        f"[agent0] Failed to connect after {MAX_ATTEMPTS} attempts. Exiting.",
        file=sys.stderr,
        flush=True,
    )
    sys.exit(1)


if __name__ == "__main__":
    main()
