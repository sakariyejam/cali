"""
echo_agent.py — Swan Swarm Visualizer, Phase 2
Concrete BaseAgent subclass: echoes every task payload back as a result.

Config (env vars with fallbacks):
  SWAN_HOST  (default: 127.0.0.1)
  SWAN_PORT  (default: 9000)
"""

from base_agent import BaseAgent


class EchoAgent(BaseAgent):
    """
    Receives a task message, sends the payload back wrapped in {"echo": ...}.
    """

    def __init__(self) -> None:
        super().__init__(agent_id=1, boss_id=None)

    def on_task(self, payload: dict) -> None:
        result_payload = {"echo": payload}
        self.send_message("result", result_payload)


if __name__ == "__main__":
    EchoAgent().run()
