"""Integration and unit tests for the GCP A2A + .NET MCP SCADA stack."""

from __future__ import annotations

import asyncio
import importlib.util
import json
from pathlib import Path

import httpx
import pytest
from google.adk.agents import LlmAgent
from google.adk.agents.remote_a2a_agent import RemoteA2aAgent
from google.adk.tools.mcp_tool import McpToolset, StreamableHTTPConnectionParams
from starlette.applications import Starlette

ROOT = Path(__file__).resolve().parent.parent


def _load_module(name: str, file_path: Path):
    spec = importlib.util.spec_from_file_location(name, file_path)
    assert spec is not None and spec.loader is not None
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def test_scada_mcp_server_health():
    """Verify the containerized .NET SCADA MCP server responds on /health."""
    resp = httpx.get("http://localhost:5080/health", timeout=10.0)
    assert resp.status_code == 200
    payload = resp.json()
    assert payload["status"] == "healthy"
    assert payload["service"] == "ScadaMcpServer"
    assert payload["mcpEndpoint"] == "/mcp"
    assert payload["assetCount"] == 4
    assert payload["activeAlarmCount"] >= 1


def test_scada_mcp_tools_discovery_and_invocation():
    """Verify ADK McpToolset discovers and executes live tools on the .NET MCP server."""

    async def _run():
        toolset = McpToolset(
            connection_params=StreamableHTTPConnectionParams(
                url="http://localhost:5080/mcp",
                timeout=15.0,
            )
        )
        try:
            tools = await toolset.get_tools()
            tool_map = {t.name: t for t in tools}
            expected = {
                "list_assets",
                "get_telemetry",
                "get_active_alarms",
                "get_plc_diagnostics",
                "acknowledge_alarm",
            }
            assert expected.issubset(tool_map.keys())

            # Execute live telemetry lookup for PUMP-01
            telemetry_result = await tool_map["get_telemetry"].run_async(
                args={"assetId": "PUMP-01"},
                tool_context=None,
            )
            assert telemetry_result is not None
            raw_text = (
                telemetry_result["content"][0]["text"]
                if isinstance(telemetry_result, dict) and "content" in telemetry_result
                else str(telemetry_result)
            )
            data = json.loads(raw_text)
            assert data["assetId"] == "PUMP-01"
            assert data["telemetry"]["vibrationMmS"] == pytest.approx(9.4)

            # Execute live active alarms query filtered by CRITICAL
            alarms_result = await tool_map["get_active_alarms"].run_async(
                args={"severity": "CRITICAL"},
                tool_context=None,
            )
            alarms_text = (
                alarms_result["content"][0]["text"]
                if isinstance(alarms_result, dict) and "content" in alarms_result
                else str(alarms_result)
            )
            alarms_data = json.loads(alarms_text)
            assert alarms_data["count"] >= 1
            assert any(a["alarmId"] == "ALM-1089" for a in alarms_data["alarms"])
        finally:
            await toolset.close()

    asyncio.run(_run())


def test_diagnostics_agent_definition():
    """Verify diagnostics-agent/agent.py exports valid ADK LlmAgent and A2A Starlette app."""
    mod = _load_module("diagnostics_agent_mod", ROOT / "diagnostics-agent" / "agent.py")
    assert isinstance(mod.root_agent, LlmAgent)
    assert mod.root_agent.name == "scada_diagnostics_agent"
    assert any(isinstance(t, McpToolset) for t in mod.root_agent.tools)
    assert isinstance(mod.a2a_app, Starlette)


def test_coordinator_agent_definition():
    """Verify coordinator-agent/agent.py delegates to RemoteA2aAgent over A2A."""
    mod = _load_module("coordinator_agent_mod", ROOT / "coordinator-agent" / "agent.py")
    assert isinstance(mod.root_agent, LlmAgent)
    assert mod.root_agent.name == "scada_coordinator_agent"
    assert len(mod.root_agent.sub_agents) == 1
    remote = mod.root_agent.sub_agents[0]
    assert isinstance(remote, RemoteA2aAgent)
    assert remote.name == "scada_diagnostics_agent"
    assert isinstance(mod.a2a_app, Starlette)
