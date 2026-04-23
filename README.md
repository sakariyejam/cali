# Project: Swan Swarm Visualizer (Lean AI Build)

## 1. Operating Protocol (STRICT)
This project follows the **Green Light Protocol**. 
- **The "gl" Trigger:** Claude Code (CC) must pause and wait for the user to type `gl` before:
    1. Moving to the next phase of the build.
    2. Executing any code it has just written.
    3. Refactoring any existing modules.
- **Single-Piece Flow:** Only work on one sub-task at a time. No "Big Bang" coding.
- **Andon Cord:** If an error occurs, CC must stop, report the error, and wait for instructions.

## 2. Engineer's Guardrails (The "Poka-Yoke")
- **No Hardcoding:** Use configuration or variables for Ports, IDs, and BossIDs.
- **Strict Error Handling:** Never use empty `catch` blocks. All failures must be sent to the Dashboard status feed.
- **No Gold-Plating:** Do not add UI animations, extra buttons, or "cleaner" logic unless specifically asked during a Kaizen pass.
- **Verification:** CC must verify the "Standardized Part" (JSON schema) before scaling.

## 3. Tooling & Environment
- **Runtime:** .NET 8.0 (WPF) for Dashboard, Python 3.10+ for Agents.
- **Communication:** JSON over Localhost WebSockets or TCP Sockets.
- **Architecture:** Distributed (Dashboard and Agents are separate processes).

## 4. The Assembly Line (Phases)

### Phase 1: The Walking Skeleton
- **Goal:** One C# Window + One Python Script.
- **Success Criteria:** A single JSON pulse `{ "id": 0, "status": "ok" }` appears in the UI.
- **Action:** Build the listener and the sender. **Wait for gl.**

### Phase 2: Standardized Work (The Template)
- **Goal:** Create `BaseAgent` class and JSON Schema.
- **Success Criteria:** One agent can handle a "Task" request and return a "Result" pulse. **Wait for gl.**

### Phase 3: The "Pull" System (The 21-Agent Tree)
- **Goal:** Recursive instantiation of the hierarchy (1 -> 3 -> 17).
- **Success Criteria:** Dashboard detects 21 unique heartbeats. **Wait for gl.**

### Phase 4: The Swan UI (Visualization)
- **Goal:** Draw the tree. Connect Nodes (Agents) with Edges (Talk).
- **Success Criteria:** Visual pulses travel from L1 to L3 based on logic flow. **Wait for gl.**

---
**Status:** COMPLETE ✓ — all 4 phases verified 2026-04-23.

## 5. Technical Spec

Resolved decisions — do not change without updating this section.

| Decision | Value |
|----------|-------|
| Transport | TCP Sockets (Python `socket` stdlib, C# `TcpListener`) |
| WPF Target Framework | `net8.0-windows` |
| Python deps (Phase 1) | `socket`, `json`, `threading` — stdlib only, no pip installs |
| Port | Configurable via `appsettings.json` — never hardcoded |
| Crash Recovery | Agent retries TCP connect every 3s, max 10 attempts, then exits with code 1 |

### JSON Message Schema
All agent↔dashboard messages use this structure:
```json
{
  "id": <int>,
  "boss_id": <int|null>,
  "type": "heartbeat" | "task" | "result" | "error",
  "payload": <object>,
  "ts": "<ISO8601>"
}
```