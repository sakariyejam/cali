"""
launch_swarm.py — Swan Swarm Visualizer, Phase 3
Spawns all agents defined in swarm_config.AGENTS as separate processes.

Usage (from the agents/ directory):
    python launch_swarm.py

Each agent is launched as:
    python swarm_agent.py <agent_id> <boss_id>

A 0.1 s stagger between spawns avoids simultaneous TCP connection bursts.
Press Ctrl-C to terminate all child processes.
"""

import subprocess
import sys
import time
from pathlib import Path

from swarm_config import AGENTS, TOTAL_AGENTS

LAUNCH_DELAY_S: float = 0.1
AGENTS_DIR = Path(__file__).parent.resolve()


def main() -> None:
    processes: list[subprocess.Popen[bytes]] = []

    print(f"Launching {TOTAL_AGENTS} agents from {AGENTS_DIR}", flush=True)

    for agent_id, boss_id in AGENTS:
        boss_arg = str(boss_id) if boss_id is not None else "none"
        cmd = [sys.executable, str(AGENTS_DIR / "swarm_agent.py"), str(agent_id), boss_arg]

        try:
            proc = subprocess.Popen(
                cmd,
                cwd=str(AGENTS_DIR),
            )
        except OSError as exc:
            print(
                f"[ERROR] Failed to launch agent {agent_id}: {exc}",
                file=sys.stderr,
                flush=True,
            )
            # Terminate already-started processes before raising
            _terminate_all(processes)
            sys.exit(1)

        processes.append(proc)
        print(
            f"[LAUNCHED] agent_id={agent_id:2d}  boss_id={boss_arg:4s}  pid={proc.pid}",
            flush=True,
        )
        time.sleep(LAUNCH_DELAY_S)

    print(f"\nAll {TOTAL_AGENTS} agents launched. Press Ctrl-C to stop.\n", flush=True)

    try:
        # Wait for all children; if any exits unexpectedly, report it
        while processes:
            for proc in list(processes):
                ret = proc.poll()
                if ret is not None:
                    processes.remove(proc)
                    if ret != 0:
                        print(
                            f"[WARN] Agent pid={proc.pid} exited with code {ret}",
                            file=sys.stderr,
                            flush=True,
                        )
            time.sleep(1.0)
    except KeyboardInterrupt:
        print("\n[INFO] Ctrl-C received — stopping all agents.", flush=True)
        _terminate_all(processes)


def _terminate_all(procs: list[subprocess.Popen[bytes]]) -> None:
    for proc in procs:
        if proc.poll() is None:
            proc.terminate()
    # Give them a moment, then force-kill stragglers
    time.sleep(1.0)
    for proc in procs:
        if proc.poll() is None:
            proc.kill()
    print("[INFO] All agents stopped.", flush=True)


if __name__ == "__main__":
    main()
