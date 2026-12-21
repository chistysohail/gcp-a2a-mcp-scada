<img width="1344" height="756" alt="gcp project 33" src="https://github.com/user-attachments/assets/3dfada5d-ae83-41c4-938b-23a10f67b582" />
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

## How It Works (The Airport Analogy)

Think of this 3-tier SCADA diagnostics stack like an airport handling an in-flight maintenance alert—each layer has a clear job and communicates over a standard protocol:

1. **Coordinator Agent (`Port 8000`) → Air Traffic Control (ATC)**
   - The plant operator talks directly to the Coordinator Agent, just as a pilot calls the control tower.
   - Like ATC, the Coordinator does not climb into the engine bay with a wrench. Instead, it triages the incoming request ("Check active SCADA alarms and diagnose `PUMP-01`") and hands off specialized technical investigation to the right downstream team over the **A2A protocol**.
2. **Diagnostics A2A Agent (`Port 8001`) → Ground Maintenance Dispatch & the Airport Radio Directory (`/.well-known/agent-card.json`)**
   - Before ATC can route a work request, it checks the **Airport Radio Directory**—the A2A Agent Card published at `/.well-known/agent-card.json`. That directory lists who is on duty (`scada_diagnostics_agent`), which radio frequency/endpoint to reach them on, and exactly what diagnostic skills they support.
   - Once dispatched, Ground Maintenance (the Diagnostics Agent) coordinates the technical inspection by choosing which sensor checks and fault diagnostics to run and turning raw readings into an actionable maintenance brief and LOTO-safe work order.
3. **.NET 10 MCP Server (`Port 5080`) → Aircraft Engine Sensors & Telemetry Bus (`/mcp`)**
   - Ground Maintenance plugs its diagnostic tablet into the standardized **Telemetry Bus**—the **Model Context Protocol (MCP)** Streamable HTTP endpoint at `/mcp`.
   - Just as an aircraft telemetry bus streams structured sensor readings from engines and avionics, the containerized .NET 10 MCP server queries the plant's SCADA/PLC layer and reports live vibration (`9.4 mm/s`) and temperature (`84.6 °C`) telemetry, active ISA-18.2 alarms, and PLC fault codes (`E-BRG-04`) for `PUMP-01`, while keeping actuation controls safely read-only.

## Testing & Infrastructure Cost Breakdown

All development, automated `pytest` verification, and live end-to-end A2A + MCP testing were executed with **$0.00 in newly provisioned cloud spend**:

| Component | Runtime / Hosting | Provisioned Cloud Spend | Notes |
| --- | --- | --- | --- |
| **.NET 10 SCADA MCP Server** | Local Docker container (`docker compose`, port `5080`) | **$0.00** | Multi-stage local container build; no Artifact Registry or Cloud Run service deployed. |
| **Coordinator & Diagnostics ADK A2A Agents** | Local Python processes (`uvicorn` / ADK on ports `8000` & `8001`) | **$0.00** | Executed inside the local Python virtual environment (`~/venv`). |
| **LLM Inference (`gemini-3.5-flash-lite`)** | Google AI Studio Gemini API (free tier) | **$0.00** | Uses a free-tier Google AI Studio API key (`GOOGLE_API_KEY`) loaded from gitignored `.env`. |
| **Additional GCP Services** | None provisioned (no Cloud Run, Cloud SQL, GKE, or NAT Gateway) | **$0.00** | Zero extra GCP infrastructure created for testing; runs only on the existing trial dev VM runtime configured with a 15-minute idle auto-shutdown policy. |
| **Total Provisioned Cloud Spend** | — | **$0.00** | Clean teardown via `docker compose down --rmi local --remove-orphans`. |

## Architectural Comparison: Agentic (A2A + MCP) vs. Traditional Non-AI REST

While a traditional REST microservice stack can expose the same underlying SCADA registers, the way services are discovered, orchestrated, and reasoned over differs fundamentally:

| Dimension | Agentic Stack (A2A + MCP — This Repo) | Traditional Non-AI REST Stack |
| --- | --- | --- |
| **Service & Capability Discovery** | **Dynamic A2A Agent Card (`/.well-known/agent-card.json`)**: `coordinator-agent` discovers the remote specialist's identity, transport (`JSONRPC`), and advertised diagnostic skills at runtime via `RemoteA2aAgent`. | **Hardcoded REST URLs**: Callers hardcode base URLs, route templates (`/api/telemetry/{assetId}`), HTTP verbs, and DTO schemas in configuration or generated SDKs. |
| **Diagnostic Logic & Orchestration** | **LLM Reasoning (`gemini-3.5-flash-lite`)**: The agent interprets free-form operator intent, decides which tools to call and in what order, cross-correlates alarms (`ALM-1042`) with telemetry (`9.4 mm/s`, `84.6 °C`) and PLC faults (`E-BRG-04`), and synthesizes a LOTO-safe maintenance brief. | **Static `if/else` & Fault Lookup Tables**: Deterministic rules map fixed thresholds or known fault codes (`E-BRG-04` -> canned string) to static JSON responses; unexpected or multi-asset queries require new code paths. |
| **Tool & Data Invocation** | **MCP Streamable HTTP (`POST /mcp`)**: `diagnostics-agent` dynamically introspects available `[McpServerTool]` schemas (`tools/list`) via `McpToolset` and invokes tools (`get_active_alarms`, `get_telemetry`, `get_plc_diagnostics`) with structured arguments. | **Tightly Coupled REST Endpoints**: Each new query or capability requires defining a new route, controller/handler, client method, and coordinated deployment across both producer and consumer. |
| **Extensibility & Maintenance** | Adding a new `[McpServerTool]` on the .NET 10 server or a new A2A specialist automatically makes it discoverable without rewriting orchestrator routing logic. | Adding a new diagnostic check or downstream subsystem requires updating hardcoded URLs, request pipelines, and conditional branches in the orchestrator. |
| **Trade-offs (When to Use Which)** | Best for open-ended triage, cross-system incident correlation, and natural-language operator copilots; carries LLM latency/token cost and requires guardrails (read-only actuation, human-in-the-loop acknowledgements). | Best for ultra-low-latency, deterministic PLC polling, hard real-time interlocks, and fixed dashboard CRUD APIs where non-deterministic reasoning is undesirable. |

### Traditional Non-AI REST Equivalent (Contrast Snippets)

In a conventional non-AI architecture, the .NET backend exposes fixed REST routes with a static fault lookup table, and the Python orchestrator hardcodes every downstream URL and conditional branch:

#### 1. C# Minimal API (Static REST Endpoints + Fault Lookup Table)

```csharp
var app = WebApplication.CreateBuilder(args).Build();

var faultLookup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
{
    ["E-BRG-04"]   = "Inspect drive-end bearing lubrication and shaft alignment (ISO 10816 Zone C).",
    ["E-DISCH-HI"] = "Check compressor discharge relief valve and intercooler fouling.",
    ["W-COMM-LAT"] = "Verify RTU DNP3 polling interval and fiber link attenuation."
};

app.MapGet("/api/telemetry/{assetId}", (string assetId, ScadaStateStore store) =>
    store.TryGetAsset(assetId, out var asset) ? Results.Ok(asset) : Results.NotFound());

app.MapGet("/api/diagnostics/{faultCode}", (string faultCode) =>
    faultLookup.TryGetValue(faultCode, out var action)
        ? Results.Ok(new { faultCode, recommendedAction = action })
        : Results.Ok(new { faultCode, recommendedAction = "Unknown fault code — escalate manually." }));

app.Run();
```

#### 2. Python FastAPI (Hardcoded REST URLs + Static `if/else` Triage)

```python
import httpx
from fastapi import FastAPI, HTTPException

app = FastAPI()
SCADA_BASE_URL = "http://localhost:5080"  # Hardcoded service URL & route contract

@app.get("/triage/{asset_id}")
async def triage_asset(asset_id: str):
    async with httpx.AsyncClient(timeout=5.0) as client:
        tel_resp = await client.get(f"{SCADA_BASE_URL}/api/telemetry/{asset_id}")
        if tel_resp.status_code != 200:
            raise HTTPException(status_code=404, detail=f"Asset {asset_id} not found")
        telemetry = tel_resp.json()

        diag_resp = await client.get(f"{SCADA_BASE_URL}/api/diagnostics/{telemetry['faultCode']}")
        fault_guidance = diag_resp.json()["recommendedAction"]

    # Static if/else severity classification — cannot reason across novel symptoms or operator context
    if telemetry["vibrationMmS"] > 7.1 and telemetry["temperatureC"] > 80.0:
        priority = "HIGH"
    elif telemetry["vibrationMmS"] > 4.5:
        priority = "WARNING"
    else:
        priority = "NORMAL"

    return {
        "assetId": asset_id,
        "priority": priority,
        "faultCode": telemetry["faultCode"],
        "recommendedAction": fault_guidance,
    }
```

### Why the Agentic Pattern Matters Here

Instead of maintaining brittle URL maps and `if/else` decision trees across every plant subsystem, this repository separates **capability advertisement** (A2A Agent Cards + MCP tool schemas) from **diagnostic reasoning** (ADK `LlmAgent`): the operator asks *"Check active SCADA alarms and diagnose PUMP-01"*, the Coordinator dynamically delegates via `/.well-known/agent-card.json`, and the Diagnostics Agent chooses and sequences the right `/mcp` tool calls at runtime while keeping deterministic safety boundaries enforced inside the .NET 10 MCP server.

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
