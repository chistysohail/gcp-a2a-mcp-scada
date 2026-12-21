# GCP A2A + .NET 10 MCP Industrial SCADA Diagnostics Stack

A multi-agent industrial SCADA & PLC diagnostics reference architecture combining **Google Agent Development Kit (ADK)**, the **Agent-to-Agent (A2A)** protocol, and a containerized **.NET 10 Model Context Protocol (MCP)** server over **Streamable HTTP**.

- **Coordinator Agent (`coordinator-agent/agent.py`)**: Plant Operations Coordinator built with Google ADK (`LlmAgent`) and exposed via A2A (`to_a2a` on port `8000`). Triages operator inquiries and delegates technical telemetry/PLC investigations to the remote Diagnostics Agent via `RemoteA2aAgent`.
- **Diagnostics Agent (`diagnostics-agent/agent.py`)**: Industrial SCADA/PLC Specialist built with Google ADK (`LlmAgent`) and exposed via A2A (`to_a2a` on port `8001`). Connects to the .NET MCP server via `McpToolset` (`StreamableHTTPConnectionParams`) to retrieve live telemetry, ISA-18.2 alarms, and PLC fault diagnostics.
- **.NET 10 SCADA MCP Server (`dotnet-mcp-server/`)**: Stateless ASP.NET Core 10 service using `ModelContextProtocol.AspNetCore` (`2.5.0`), containerized with a multi-stage Docker build on port `5080`. Exposes `/health` and Streamable HTTP `/mcp` with 5 read/safe-acknowledge SCADA tools backed by simulated industrial assets (`PUMP-01`, `COMPRESSOR-03`, `VALVE-04`, `RTU-NORTH-01`).

## Architecture

```mermaid
flowchart LR
    Operator["Plant Operator / ADK Client"] -->|"A2A / Runner Prompt"| Coordinator["Coordinator Agent (Google ADK, Port 8000)"]
    Coordinator -->|"Gemini LLM Reasoning"| Gemini["Gemini API (gemini-3.5-flash-lite)"]
    Coordinator -->|"A2A JSON-RPC + Agent Card"| Diagnostics["Diagnostics Agent (Google ADK, Port 8001)"]
    Diagnostics -->|"Gemini LLM Tool Calling"| Gemini
    Diagnostics -->|"MCP Streamable HTTP (POST /mcp)"| McpServer[".NET 10 SCADA MCP Server (Docker, Port 5080)"]
    McpServer --> Store["ScadaStateStore (Modbus-TCP / OPC-UA / DNP3 Assets & Alarms)"]
```

### Exposed MCP Tools (`.NET 10 ScadaMcpServer`)

| Tool | Purpose |
| --- | --- |
| `list_assets` | Lists monitored SCADA/PLC assets (`PUMP-01`, `COMPRESSOR-03`, `VALVE-04`, `RTU-NORTH-01`), operational status, zone, and fieldbus protocol. |
| `get_telemetry` | Reads live register telemetry (temperature, pressure, vibration, flow rate, PLC scan time) and active alarms for an asset. |
| `get_active_alarms` | Returns active ISA-18.2 alarms with optional severity filtering (`CRITICAL`, `HIGH`, `WARNING`). |
| `get_plc_diagnostics` | Retrieves PLC/RTU fault codes (`E-BRG-04`, `E-DISCH-HI`, `W-COMM-LAT`), scan cycle timing, and engineering notes. |
| `acknowledge_alarm` | Safely acknowledges an alarm with an operator ID and note without modifying PLC actuator setpoints. |

## Repository Layout

```text
gcp-a2a-mcp-scada/
├── .env.example                 # Environment variable template (.env is gitignored)
├── docker-compose.yml           # Runs the .NET 10 SCADA MCP server on port 5080
├── coordinator-agent/
│   └── agent.py                 # ADK Coordinator Agent delegating via RemoteA2aAgent
├── diagnostics-agent/
│   └── agent.py                 # ADK Diagnostics Agent connecting via McpToolset
├── dotnet-mcp-server/
│   ├── Dockerfile               # Multi-stage .NET 10 SDK -> ASP.NET Core runtime image
│   ├── Program.cs               # MCP Streamable HTTP server + SCADA state store & tools
│   └── ScadaMcpServer.csproj
├── tests/
│   └── test_scada_stack.py      # Health, live MCP tool invocation, and ADK/A2A tests
└── docs/
    ├── INTERVIEW_NOTES.md       # Architecture trade-offs, security, and failure handling
    └── evidence/
        ├── health_check.log     # Verified /health HTTP 200 response
        ├── pytest.log           # Verified 4/4 passing pytest output
        └── e2e_run.log          # Verified live A2A + MCP end-to-end diagnostic trace
```

## Setup & Running Locally

### Prerequisites

- Docker & Docker Compose
- Python 3.12+ with virtual environment (`google-adk`, `a2a-sdk`, `httpx`, `python-dotenv`, `uvicorn`, `pytest`)
- A Google Gemini API key (`GOOGLE_API_KEY`)

### 1. Configure Environment

```bash
cp .env.example .env
# Edit .env and set GOOGLE_API_KEY to your Gemini API key.
# Note: .env is gitignored and must never be committed.
```

### 2. Start the Containerized .NET 10 SCADA MCP Server

```bash
docker compose up -d --build
curl -i http://localhost:5080/health
```

### 3. Start the Diagnostics & Coordinator A2A Agents

In Terminal 1 (Diagnostics Agent on port `8001`):

```bash
source ~/venv/bin/activate
python diagnostics-agent/agent.py
```

Verify the A2A Agent Card is published:

```bash
curl -s http://localhost:8001/.well-known/agent-card.json | jq .
```

In Terminal 2 (Coordinator Agent on port `8000`):

```bash
source ~/venv/bin/activate
python coordinator-agent/agent.py
```

### 4. Run Automated Tests

```bash
source ~/venv/bin/activate
pytest -v
```

## Verified Test & End-to-End Outputs

All live verification artifacts are stored under `docs/evidence/`.

### 1. `.NET 10 SCADA MCP Server` Health Check (`docs/evidence/health_check.log`)

```http
HTTP/1.1 200 OK
Content-Type: application/json; charset=utf-8
Server: Kestrel

{"status":"healthy","service":"ScadaMcpServer","protocol":"MCP Streamable HTTP","mcpEndpoint":"/mcp","assetCount":4,"activeAlarmCount":3,"timestampUtc":"2026-12-20T23:34:04.5800425+00:00"}
```

### 2. Integration & Unit Test Suite (`docs/evidence/pytest.log`)

```text
tests/test_scada_stack.py::test_scada_mcp_server_health PASSED           [ 25%]
tests/test_scada_stack.py::test_scada_mcp_tools_discovery_and_invocation PASSED [ 50%]
tests/test_scada_stack.py::test_diagnostics_agent_definition PASSED      [ 75%]
tests/test_scada_stack.py::test_coordinator_agent_definition PASSED      [100%]

========================= 4 passed, 1 warning in 4.12s =========================
```

### 3. End-to-End A2A + MCP Diagnostic Run (`docs/evidence/e2e_run.log`)

- **Model**: `gemini-3.5-flash-lite`
- **Prompt**: `Check active SCADA alarms and diagnose PUMP-01`
- **A2A Discovery**: Verified `http://localhost:8001/.well-known/agent-card.json` publishing `scada_diagnostics_agent` (`JSONRPC`, protocol `1.0`, streaming enabled) with all 5 MCP tools registered as skills.
- **Verified Agent Execution Trace**:
  1. `scada_coordinator_agent` invoked `transfer_to_agent({"agent_name": "scada_diagnostics_agent"})` over A2A.
  2. `scada_diagnostics_agent` executed three live MCP Streamable HTTP calls against `http://localhost:5080/mcp`:
     - `get_active_alarms({})` -> returned 3 unacknowledged alarms (`ALM-1089` CRITICAL on `COMPRESSOR-03`, `ALM-1042` HIGH on `PUMP-01`, `ALM-1015` WARNING on `RTU-NORTH-01`).
     - `get_telemetry({"assetId": "PUMP-01"})` -> `vibrationMmS: 9.4` (threshold `7.1 mm/s`), `temperatureC: 84.6 °C`, `pressureBar: 6.2 bar`, `flowRateM3H: 215 m³/h`, `plcScanTimeMs: 14 ms`.
     - `get_plc_diagnostics({"assetId": "PUMP-01"})` -> fault code `E-BRG-04` with ISO 10816 Zone C and bearing lubrication/alignment inspection notes.
  3. Returned a structured diagnostic brief and Maintenance Work Order (`WO-2026-PUMP01-042`) with inspection checklist, human-in-the-loop alarm acknowledgement guardrails, and LOTO safety precautions (480V MCC-A breaker lockout, manual isolation valves, PPE).

## Cleanup & Cost Safety

To stop and remove the local Docker container and image:

```bash
docker compose down --rmi local --remove-orphans
```

This repository runs locally via Docker Compose and Python without provisioning billable GCP infrastructure. If extended to deploy the agents and MCP server to Google Cloud Run (with `max_instance_count = 2`) using Terraform, tear down all cloud resources after verification with:

```bash
terraform destroy -auto-approve
```

For architecture trade-offs, IAM/Secret Manager hardening, and OT/IT failure-handling patterns, see [docs/INTERVIEW_NOTES.md](docs/INTERVIEW_NOTES.md).
