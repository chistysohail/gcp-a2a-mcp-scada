"""SCADA Operations Coordinator Agent (Google ADK delegating over A2A)."""

from __future__ import annotations

import os

import uvicorn
from dotenv import load_dotenv
from google.adk.a2a.utils.agent_to_a2a import to_a2a
from google.adk.agents import LlmAgent
from google.adk.agents.remote_a2a_agent import (
    AGENT_CARD_WELL_KNOWN_PATH,
    RemoteA2aAgent,
)

load_dotenv()

DIAGNOSTICS_AGENT_URL = os.getenv("DIAGNOSTICS_AGENT_URL", "http://localhost:8001").rstrip("/")
GEMINI_MODEL = os.getenv("GEMINI_MODEL", "gemini-3.5-flash-lite")
COORDINATOR_HOST = os.getenv("COORDINATOR_HOST", "0.0.0.0")
COORDINATOR_PUBLIC_HOST = os.getenv("COORDINATOR_PUBLIC_HOST", "localhost")
COORDINATOR_PORT = int(os.getenv("COORDINATOR_PORT", "8000"))

diagnostics_remote_agent = RemoteA2aAgent(
    name="scada_diagnostics_agent",
    description=(
        "Remote A2A specialist agent connected to the .NET SCADA MCP server for live asset "
        "telemetry, active alarms, PLC fault codes, and alarm acknowledgement."
    ),
    agent_card=f"{DIAGNOSTICS_AGENT_URL}{AGENT_CARD_WELL_KNOWN_PATH}",
)

root_agent = LlmAgent(
    name="scada_coordinator_agent",
    model=GEMINI_MODEL,
    description=(
        "Plant Operations Coordinator Agent that triages SCADA incidents, delegates technical "
        "PLC/telemetry investigations to the remote Diagnostics Agent via A2A, and delivers "
        "clear shift-ready incident summaries and action plans."
    ),
    instruction=(
        "You are the Plant Operations Coordinator Agent overseeing industrial SCADA operations.\n"
        "When an operator asks about plant health, alarms, equipment faults, or telemetry:\n"
        "1. Delegate all SCADA/PLC data retrieval and fault analysis to `scada_diagnostics_agent` via A2A.\n"
        "2. Synthesize the diagnostics into an executive, shift-ready incident brief with:\n"
        "   - Incident Severity & Affected Assets\n"
        "   - Key Telemetry & Alarm Evidence\n"
        "   - Likely Root Cause\n"
        "   - Prioritized Safe Operator Actions (emphasizing human-in-the-loop verification for any field action)\n"
        "   - Maintenance Work Order (include Asset ID, Priority, Alarm/Fault Code, Scope of Work, Inspection Checklist, and LOTO/Safety Precautions).\n"
        "Never fabricate sensor readings or alarm states; rely strictly on evidence from `scada_diagnostics_agent`."
    ),
    sub_agents=[diagnostics_remote_agent],
)

a2a_app = to_a2a(
    root_agent,
    host=COORDINATOR_PUBLIC_HOST,
    port=COORDINATOR_PORT,
)


def main() -> None:
    uvicorn.run(a2a_app, host=COORDINATOR_HOST, port=COORDINATOR_PORT)


if __name__ == "__main__":
    main()
