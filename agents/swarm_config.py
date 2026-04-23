"""
swarm_config.py — Swan Swarm Visualizer, Phase 3
Single source of truth for network config and the 21-agent hierarchy.

AGENTS: list of (agent_id, boss_id) tuples.
  - boss_id=None  →  L1 (root)
  - boss_id=1     →  L2 (3 agents)
  - boss_id=2/3/4 →  L3 (6 + 6 + 5 = 17 agents)

All other files derive IDs and counts from this list — never hardcode them.
"""

HOST: str = "127.0.0.1"
PORT: int = 9000

# (agent_id, boss_id)
AGENTS: list[tuple[int, int | None]] = [
    # L1
    (1,  None),
    # L2
    (2,  1),
    (3,  1),
    (4,  1),
    # L3 — boss_id=2 (6 workers)
    (5,  2),
    (6,  2),
    (7,  2),
    (8,  2),
    (9,  2),
    (10, 2),
    # L3 — boss_id=3 (6 workers)
    (11, 3),
    (12, 3),
    (13, 3),
    (14, 3),
    (15, 3),
    (16, 3),
    # L3 — boss_id=4 (5 workers)
    (17, 4),
    (18, 4),
    (19, 4),
    (20, 4),
    (21, 4),
]

TOTAL_AGENTS: int = len(AGENTS)  # 21


def get_children(boss_id: int) -> list[int]:
    """Return all agent_ids whose boss_id matches the given boss."""
    return [aid for aid, bid in AGENTS if bid == boss_id]
