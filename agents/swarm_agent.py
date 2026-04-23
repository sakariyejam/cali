"""
swarm_agent.py — Swan Swarm Visualizer, Phase 3
Concrete BaseAgent subclass for the 21-agent tree.

Usage:
    python swarm_agent.py <agent_id> [<boss_id>]

  agent_id  required — integer ID for this agent
  boss_id   optional — integer parent ID, or omitted/None for the root

On task receipt:
  - Acknowledges the task immediately with a result message.
  - Phase 3: child-forwarding is stubbed (acknowledged but not actually sent
    over a separate connection). Real fan-out is Phase 4 territory.
"""

import sys

from base_agent import BaseAgent
from swarm_config import HOST, PORT, get_children


class SwarmAgent(BaseAgent):
    """
    A node in the 21-agent tree.

    on_task: sends a result back to the dashboard (stub fan-out for Phase 3).
    """

    def __init__(self, agent_id: int, boss_id: int | None) -> None:
        super().__init__(agent_id=agent_id, boss_id=boss_id, host=HOST, port=PORT)
        self._children: list[int] = get_children(agent_id)

    def on_task(self, payload: dict) -> None:
        # Phase 3 stub: acknowledge locally; note which children would be
        # delegated to in a real fan-out phase.
        if self._children:
            child_note = f"would delegate to children {self._children}"
        else:
            child_note = "leaf node — no children"

        result_payload = {
            "ack": True,
            "received": payload,
            "note": child_note,
        }
        self.send_message("result", result_payload)


# ---------------------------------------------------------------------------
# Entrypoint
# ---------------------------------------------------------------------------

def _parse_args() -> tuple[int, int | None]:
    """
    Parse agent_id and optional boss_id from sys.argv.
    Raises SystemExit with a message on bad input.
    """
    if len(sys.argv) < 2:
        print(
            "Usage: python swarm_agent.py <agent_id> [<boss_id>]",
            file=sys.stderr,
            flush=True,
        )
        sys.exit(1)

    try:
        agent_id = int(sys.argv[1])
    except ValueError:
        print(
            f"agent_id must be an integer, got: {sys.argv[1]!r}",
            file=sys.stderr,
            flush=True,
        )
        sys.exit(1)

    boss_id: int | None = None
    if len(sys.argv) >= 3 and sys.argv[2].lower() not in ("none", "null", ""):
        try:
            boss_id = int(sys.argv[2])
        except ValueError:
            print(
                f"boss_id must be an integer or omitted, got: {sys.argv[2]!r}",
                file=sys.stderr,
                flush=True,
            )
            sys.exit(1)

    return agent_id, boss_id


if __name__ == "__main__":
    agent_id, boss_id = _parse_args()
    SwarmAgent(agent_id, boss_id).run()
