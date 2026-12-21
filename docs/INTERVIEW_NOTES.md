# Architecture & Interview Notes: GCP A2A + .NET 10 MCP SCADA Stack

## 1. Architecture Trade-Offs

### A2A Multi-Agent Separation vs. Single Monolithic Agent
- **Choice**: Split responsibilities between `scada_coordinator_agent` (triage, shift reporting, work-order formatting) and `scada_diagnostics_agent` (direct MCP tool integration with OT/SCADA telemetry) communicating over the A2A protocol (`/.well-known/agent-card.json` + JSON-RPC).
- **Trade-off**: Adds an extra network hop and context-transfer overhead (without ADK `context_cache_config`, each agent handoff re-sends prompt prefixes). In exchange, each agent can be independently deployed, scaled (e.g., separate Cloud Run services with `max_instance_count = 2`), versioned, and assigned least-privilege network/IAM boundaries—only the Diagnostics Agent needs egress to the SCADA MCP endpoint.

### Stateless Streamable HTTP MCP in .NET 10
- **Choice**: Implemented `ScadaMcpServer` using `ModelContextProtocol.AspNetCore` with `options.Stateless = true` over Streamable HTTP (`/mcp`).
- **Trade-off**: Stateless HTTP transport avoids sticky sessions and scales cleanly behind Cloud Run or Kubernetes load balancers, unlike `stdio` or stateful SSE transports. Because the demo uses an in-memory `ConcurrentDictionary`, production deployments must back `ScadaStateStore` with an industrial historian, OPC-UA gateway, or persistent database so alarm acknowledgements survive container restarts.

### Read-Only + Human-in-the-Loop OT Guardrails
- **Choice**: Exposed read-only telemetry/diagnostics tools plus a non-actuating `acknowledge_alarm` tool; explicitly forbade automated PLC setpoint changes in agent instructions and omitted write/actuation tools from the MCP surface.
- **Trade-off**: Agents cannot autonomously mitigate trips (e.g., unloading `COMPRESSOR-03`), but this enforces IEC 62443 / Purdue Model safety boundaries so LLM hallucinations or prompt injections can never cause physical damage.

## 2. Security (IAM, Secret Manager, and OT/IT Segmentation)

- **Secret Management**: Locally, `GOOGLE_API_KEY` is loaded from `.env` (gitignored and verified absent from tracked files and `docs/evidence/`). In GCP Cloud Run, store API keys in **Google Cloud Secret Manager** and mount them via Secret Manager environment bindings—or prefer **Vertex AI** with Application Default Credentials (Workload Identity / dedicated service accounts) so no static API key exists at all.
- **Service-to-Service Auth (IAM)**: In production Cloud Run deployments, disable unauthenticated access (`--no-allow-unauthenticated`) on both `scada-diagnostics-agent` and `scada-mcp-server`. Grant `roles/run.invoker` strictly as:
  - Coordinator Service Account -> Diagnostics Cloud Run Service
  - Diagnostics Service Account -> .NET SCADA MCP Cloud Run Service
- **Network Isolation**: Place the .NET SCADA MCP Server behind Private Service Connect / Serverless VPC Access facing a read-only OT DMZ historian (Purdue Level 3.5), never directly on Level 1/2 PLC subnets.
- **Least-Privilege Container**: The .NET 10 `Dockerfile` uses a multi-stage build and runs as non-root `USER $APP_UID` on the minimal ASP.NET Core runtime image.

## 3. Failure Handling & Resilience

- **MCP Server Unreachable / Timeout**: `McpToolset` enforces a `15.0s` timeout (`StreamableHTTPConnectionParams`). If `/mcp` fails or returns an error payload, agent instructions prohibit fabricating sensor readings and require reporting the telemetry outage to the operator.
- **Unknown Asset or Alarm IDs**: `ScadaTools` validates inputs against `ScadaStateStore` and returns structured JSON errors including `availableAssets`, allowing the LLM to self-correct without crashing the server.
- **PLC / Fieldbus Degradation**: Assets such as `RTU-NORTH-01` explicitly surface elevated `plcScanTimeMs` (`142 ms`) and fault codes (`W-COMM-LAT`), enabling agents to distinguish stale/degraded telemetry from healthy process readings.
- **Observability & Cost Guardrails**: Cloud Run deployments should enable OpenTelemetry tracing (`a2a.plugins.otel.OpenTelemetryPlugin`), configure ADK `context_cache_config` to reduce repeated LLM input token costs across A2A transfers, and cap `max_instance_count = 2` to prevent runaway spend during alarm storms.
