"""SCADA Diagnostics Agent (Google ADK + MCP client exposed over A2A)."""

from __future__ import annotations

import os

import uvicorn
from dotenv import load_dotenv
from google.adk.a2a.utils.agent_to_a2a import to_a2a
from google.adk.agents import LlmAgent
from google.adk.tools.mcp_tool import McpToolset, StreamableHTTPConnectionParams

load_dotenv()

SCADA_MCP_URL = os.getenv("SCADA_MCP_URL", "http://localhost:5080/mcp")
GEMINI_MODEL = os.getenv("GEMINI_MODEL", "gemini-3.5-flash-lite")
DIAGNOSTICS_HOST = os.getenv("DIAGNOSTICS_HOST", "0.0.0.0")
DIAGNOSTICS_PUBLIC_HOST = os.getenv("DIAGNOSTICS_PUBLIC_HOST", "localhost")
DIAGNOSTICS_PORT = int(os.getenv("DIAGNOSTICS_PORT", "8001"))

scada_mcp_toolset = McpToolset(
    connection_params=StreamableHTTPConnectionParams(
        url=SCADA_MCP_URL,
        timeout=15.0,
    )
)

root_agent = LlmAgent(
    name="scada_diagnostics_agent",
    model=GEMINI_MODEL,
    description=(
        "Specialist industrial SCADA/PLC diagnostics agent that queries the .NET SCADA MCP "
        "server for live telemetry, active alarms, PLC fault diagnostics, and safe alarm acknowledgement."
    ),
    instruction=(
        "You are an industrial SCADA & PLC Diagnostics Specialist Agent.\n"
        "Always gather real telemetry and alarm evidence using your MCP tools before concluding:\n"
        "- Use `list_assets` to discover monitored industrial assets and their health status.\n"
        "- Use `get_active_alarms` to inspect active ISA-18.2 alarms (filter by CRITICAL/HIGH/WARNING as needed).\n"
        "- Use `get_telemetry` to check live sensor values (temperature, pressure, vibration, flow, PLC scan time).\n"
        "- Use `get_plc_diagnostics` to inspect fault codes and engineering diagnostic notes.\n"
        "- Only use `acknowledge_alarm` when explicitly asked by an operator with an operator ID and note.\n"
        "Return concise, structured diagnostic findings citing exact asset IDs, alarm IDs, observed vs. threshold values, "
        "prioritized safe maintenance recommendations, and a structured Maintenance Work Order (including Work Order ID, "
        "Asset ID, Zone, Priority, Alarm/Fault Code, Scope of Work, Inspection Checklist, and LOTO/Safety Precautions). "
        "Never suggest unapproved automated PLC actuation."
    ),
    tools=[scada_mcp_toolset],
)

a2a_app = to_a2a(
    root_agent,
    host=DIAGNOSTICS_PUBLIC_HOST,
    port=DIAGNOSTICS_PORT,
)


def main() -> None:
    uvicorn.run(a2a_app, host=DIAGNOSTICS_HOST, port=DIAGNOSTICS_PORT)


if __name__ == "__main__":
    main()
