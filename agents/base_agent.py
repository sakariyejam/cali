"""
base_agent.py — Swan Swarm Visualizer, Phase 2
Base class for all Swan Swarm agents.

Subclass and override on_task(payload) to handle incoming task messages.

Config (env vars with fallbacks):
  SWAN_HOST  (default: 127.0.0.1)
  SWAN_PORT  (default: 9000)

Reconnect policy: retry every 3 s, max 10 attempts, then exit with code 1.
"""

import json
import os
import socket
import sys
import threading
import time
from datetime import datetime, timezone


HOST: str = os.environ.get("SWAN_HOST", "127.0.0.1")
PORT: int = int(os.environ.get("SWAN_PORT", "9000"))

MAX_ATTEMPTS: int = 10
RETRY_DELAY_S: float = 3.0
HEARTBEAT_INTERVAL_S: float = 1.0


class BaseAgent:
    """
    TCP agent base class.

    Connects to the dashboard, sends a heartbeat on connect, then enters a
    receive loop.  Incoming JSON lines whose "type" == "task" are dispatched
    to on_task(); subclasses must override that method.

    send_message(type_, payload) writes a fully-formed JSON frame back to the
    dashboard over the live socket.
    """

    def __init__(
        self,
        agent_id: int,
        boss_id: int | None,
        host: str = HOST,
        port: int = PORT,
    ) -> None:
        self.agent_id = agent_id
        self.boss_id = boss_id
        self.host = host
        self.port = port
        self._prefix = f"[agent{agent_id}]"
        # Set by run_session; used by send_message
        self._sock: socket.socket | None = None
        self._send_lock = threading.Lock()

    # ------------------------------------------------------------------
    # Public API
    # ------------------------------------------------------------------

    def on_task(self, payload: dict) -> None:
        """Override in subclass to handle an incoming task message."""
        raise NotImplementedError(
            f"{self.__class__.__name__} must implement on_task()"
        )

    def send_message(self, type_: str, payload: dict) -> None:
        """
        Build and send a full JSON frame to the dashboard.

        Thread-safe — may be called from on_task or a background thread.
        """
        msg = {
            "id": self.agent_id,
            "boss_id": self.boss_id,
            "type": type_,
            "payload": payload,
            "ts": datetime.now(timezone.utc).isoformat(),
        }
        frame = (json.dumps(msg, separators=(",", ":")) + "\n").encode("utf-8")
        with self._send_lock:
            if self._sock is None:
                print(
                    f"{self._prefix} send_message called but socket is not open",
                    file=sys.stderr,
                    flush=True,
                )
                return
            try:
                self._sock.sendall(frame)
                print(f"{self._prefix} sent: {frame.decode().strip()}", flush=True)
            except OSError as exc:
                print(
                    f"{self._prefix} send error: {exc}",
                    file=sys.stderr,
                    flush=True,
                )

    def run(self) -> None:
        """Entry point — connect with retry loop, then run session."""
        attempt = 0
        while attempt < MAX_ATTEMPTS:
            attempt += 1
            print(
                f"{self._prefix} Connecting to {self.host}:{self.port}"
                f" (attempt {attempt}/{MAX_ATTEMPTS})...",
                flush=True,
            )
            try:
                with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as sock:
                    sock.connect((self.host, self.port))
                    attempt = 0  # reset on successful connection
                    self._run_session(sock)
            except KeyboardInterrupt:
                print(f"{self._prefix} Interrupted by user. Exiting.", flush=True)
                sys.exit(0)
            except OSError as exc:
                print(
                    f"{self._prefix} Socket error: {exc}",
                    file=sys.stderr,
                    flush=True,
                )
            except Exception as exc:  # noqa: BLE001
                print(
                    f"{self._prefix} Unexpected error: {exc}",
                    file=sys.stderr,
                    flush=True,
                )

            if attempt < MAX_ATTEMPTS:
                print(
                    f"{self._prefix} Retrying in {RETRY_DELAY_S:.0f}s...",
                    flush=True,
                )
                time.sleep(RETRY_DELAY_S)

        print(
            f"{self._prefix} Failed to connect after {MAX_ATTEMPTS} attempts. Exiting.",
            file=sys.stderr,
            flush=True,
        )
        sys.exit(1)

    # ------------------------------------------------------------------
    # Internal
    # ------------------------------------------------------------------

    def _run_session(self, sock: socket.socket) -> None:
        """
        Active session: store the socket, send initial heartbeat, start
        the heartbeat thread, then block on the receive loop.
        """
        self._sock = sock
        print(f"{self._prefix} Connected to {self.host}:{self.port}", flush=True)

        # Send heartbeat immediately on connect
        self.send_message("heartbeat", {})

        # Background thread keeps sending heartbeats every second
        stop_event = threading.Event()
        hb_thread = threading.Thread(
            target=self._heartbeat_loop,
            args=(stop_event,),
            daemon=True,
        )
        hb_thread.start()

        try:
            self._receive_loop(sock)
        finally:
            stop_event.set()
            self._sock = None

    def _heartbeat_loop(self, stop: threading.Event) -> None:
        """Send a heartbeat every HEARTBEAT_INTERVAL_S seconds."""
        while not stop.wait(HEARTBEAT_INTERVAL_S):
            self.send_message("heartbeat", {})

    def _receive_loop(self, sock: socket.socket) -> None:
        """
        Read newline-delimited JSON from the dashboard.
        Dispatches task messages to on_task(); ignores other types silently.
        """
        buffer = b""
        while True:
            try:
                chunk = sock.recv(4096)
            except OSError as exc:
                print(
                    f"{self._prefix} Receive error: {exc}",
                    file=sys.stderr,
                    flush=True,
                )
                break

            if not chunk:
                print(f"{self._prefix} Server closed connection.", flush=True)
                break

            buffer += chunk
            while b"\n" in buffer:
                line, buffer = buffer.split(b"\n", 1)
                raw = line.decode("utf-8", errors="replace").strip()
                if not raw:
                    continue
                self._dispatch(raw)

    def _dispatch(self, raw: str) -> None:
        """Parse one JSON line and dispatch by type."""
        try:
            msg = json.loads(raw)
        except json.JSONDecodeError as exc:
            print(
                f"{self._prefix} Bad JSON from dashboard: {exc} — raw: {raw!r}",
                file=sys.stderr,
                flush=True,
            )
            return

        msg_type = msg.get("type")
        if msg_type == "task":
            payload = msg.get("payload", {})
            print(f"{self._prefix} received task: {payload}", flush=True)
            try:
                self.on_task(payload)
            except Exception as exc:  # noqa: BLE001
                print(
                    f"{self._prefix} on_task raised: {exc}",
                    file=sys.stderr,
                    flush=True,
                )
                self.send_message("error", {"error": str(exc)})
        else:
            # heartbeat echo-backs and unknown types are silently ignored
            print(f"{self._prefix} ignored message type: {msg_type!r}", flush=True)
