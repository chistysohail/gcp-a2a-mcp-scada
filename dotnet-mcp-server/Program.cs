using System.Collections.Concurrent;
using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;

var builder = WebApplication.CreateBuilder(args);

var urls = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");
if (string.IsNullOrWhiteSpace(urls))
{
    builder.WebHost.UseUrls("http://0.0.0.0:5080");
}

builder.Services.AddSingleton<ScadaStateStore>();

builder.Services
    .AddMcpServer(options =>
    {
        options.ServerInfo = new()
        {
            Name = "ScadaMcpServer",
            Version = "1.0.0"
        };
    })
    .WithHttpTransport(options =>
    {
        options.Stateless = true;
    })
    .WithToolsFromAssembly();

var app = builder.Build();

app.MapGet("/health", (ScadaStateStore store) => Results.Ok(new
{
    status = "healthy",
    service = "ScadaMcpServer",
    protocol = "MCP Streamable HTTP",
    mcpEndpoint = "/mcp",
    assetCount = store.AssetCount,
    activeAlarmCount = store.ActiveAlarmCount,
    timestampUtc = DateTimeOffset.UtcNow
}));

app.MapMcp("/mcp");

app.Run();

public sealed record ScadaAsset(
    string AssetId,
    string Name,
    string AssetType,
    string Zone,
    string Protocol,
    string Status,
    double TemperatureC,
    double PressureBar,
    double VibrationMmS,
    double FlowRateM3H,
    int PlcScanTimeMs,
    string FaultCode,
    string[] DiagnosticsNotes
);

public sealed record ScadaAlarm(
    string AlarmId,
    string AssetId,
    string Severity,
    string Code,
    string Message,
    double ObservedValue,
    double ThresholdValue,
    string Unit,
    DateTimeOffset TriggeredAtUtc,
    bool Acknowledged,
    string? AcknowledgedBy = null,
    string? AcknowledgementNote = null,
    DateTimeOffset? AcknowledgedAtUtc = null
);

public sealed class ScadaStateStore
{
    private readonly ConcurrentDictionary<string, ScadaAsset> _assets;
    private readonly ConcurrentDictionary<string, ScadaAlarm> _alarms;

    public ScadaStateStore()
    {
        var now = DateTimeOffset.UtcNow;

        _assets = new ConcurrentDictionary<string, ScadaAsset>(StringComparer.OrdinalIgnoreCase)
        {
            ["PUMP-01"] = new ScadaAsset(
                AssetId: "PUMP-01",
                Name: "Primary Cooling Water Pump #1",
                AssetType: "CentrifugalPump",
                Zone: "Cooling-Bay-A",
                Protocol: "Modbus-TCP",
                Status: "WARNING",
                TemperatureC: 84.6,
                PressureBar: 6.2,
                VibrationMmS: 9.4,
                FlowRateM3H: 215.0,
                PlcScanTimeMs: 14,
                FaultCode: "E-BRG-04",
                DiagnosticsNotes:
                [
                    "Drive-end bearing temperature elevated above 80 C warning threshold",
                    "RMS vibration exceeds ISO 10816 Zone C limit (7.1 mm/s)",
                    "Inspect shaft alignment and bearing lubrication before failure"
                ]),
            ["COMPRESSOR-03"] = new ScadaAsset(
                AssetId: "COMPRESSOR-03",
                Name: "High-Pressure Gas Compressor #3",
                AssetType: "ReciprocatingCompressor",
                Zone: "Compression-Skid-B",
                Protocol: "OPC-UA",
                Status: "CRITICAL",
                TemperatureC: 112.3,
                PressureBar: 18.7,
                VibrationMmS: 11.8,
                FlowRateM3H: 410.5,
                PlcScanTimeMs: 18,
                FaultCode: "E-DISCH-HI",
                DiagnosticsNotes:
                [
                    "Discharge pressure exceeded 18.0 bar high-high trip warning",
                    "Discharge valve sticking suspected based on pressure ripple",
                    "Recommend controlled unload and relief valve verification"
                ]),
            ["VALVE-04"] = new ScadaAsset(
                AssetId: "VALVE-04",
                Name: "Main Header Isolation Valve #4",
                AssetType: "MotorizedValve",
                Zone: "Header-Manifold-A",
                Protocol: "Modbus-TCP",
                Status: "HEALTHY",
                TemperatureC: 36.2,
                PressureBar: 6.1,
                VibrationMmS: 0.9,
                FlowRateM3H: 215.0,
                PlcScanTimeMs: 11,
                FaultCode: "NONE",
                DiagnosticsNotes:
                [
                    "Position feedback matches setpoint (100% open)",
                    "Actuator torque within nominal operating envelope"
                ]),
            ["RTU-NORTH-01"] = new ScadaAsset(
                AssetId: "RTU-NORTH-01",
                Name: "North Perimeter Remote Terminal Unit",
                AssetType: "FieldRTU",
                Zone: "Substation-North",
                Protocol: "DNP3",
                Status: "DEGRADED",
                TemperatureC: 48.1,
                PressureBar: 0.0,
                VibrationMmS: 0.3,
                FlowRateM3H: 0.0,
                PlcScanTimeMs: 142,
                FaultCode: "W-COMM-LAT",
                DiagnosticsNotes:
                [
                    "DNP3 poll round-trip latency elevated (142 ms vs 35 ms baseline)",
                    "4.2% packet retries observed on primary fiber link",
                    "Failover radio telemetry link healthy and on standby"
                ])
        };

        _alarms = new ConcurrentDictionary<string, ScadaAlarm>(StringComparer.OrdinalIgnoreCase)
        {
            ["ALM-1042"] = new ScadaAlarm(
                AlarmId: "ALM-1042",
                AssetId: "PUMP-01",
                Severity: "HIGH",
                Code: "VIB_HI",
                Message: "High drive-end bearing vibration detected on PUMP-01",
                ObservedValue: 9.4,
                ThresholdValue: 7.1,
                Unit: "mm/s",
                TriggeredAtUtc: now.AddMinutes(-18),
                Acknowledged: false),
            ["ALM-1089"] = new ScadaAlarm(
                AlarmId: "ALM-1089",
                AssetId: "COMPRESSOR-03",
                Severity: "CRITICAL",
                Code: "PRESS_HIHI",
                Message: "Discharge pressure above HI-HI alarm setpoint on COMPRESSOR-03",
                ObservedValue: 18.7,
                ThresholdValue: 18.0,
                Unit: "bar",
                TriggeredAtUtc: now.AddMinutes(-6),
                Acknowledged: false),
            ["ALM-1015"] = new ScadaAlarm(
                AlarmId: "ALM-1015",
                AssetId: "RTU-NORTH-01",
                Severity: "WARNING",
                Code: "POLL_LATENCY",
                Message: "DNP3 scan cycle latency above 100 ms threshold on RTU-NORTH-01",
                ObservedValue: 142.0,
                ThresholdValue: 100.0,
                Unit: "ms",
                TriggeredAtUtc: now.AddMinutes(-42),
                Acknowledged: false)
        };
    }

    public int AssetCount => _assets.Count;
    public int ActiveAlarmCount => _alarms.Values.Count(a => !a.Acknowledged);

    public IReadOnlyCollection<ScadaAsset> ListAssets() =>
        _assets.Values.OrderBy(a => a.AssetId, StringComparer.OrdinalIgnoreCase).ToArray();

    public ScadaAsset? GetAsset(string assetId) =>
        _assets.TryGetValue(assetId.Trim(), out var asset) ? asset : null;

    public IReadOnlyCollection<ScadaAlarm> GetAlarms(string? severityFilter = null, bool includeAcknowledged = false)
    {
        IEnumerable<ScadaAlarm> query = _alarms.Values;
        if (!includeAcknowledged)
        {
            query = query.Where(a => !a.Acknowledged);
        }

        if (!string.IsNullOrWhiteSpace(severityFilter))
        {
            var normalized = severityFilter.Trim();
            query = query.Where(a => string.Equals(a.Severity, normalized, StringComparison.OrdinalIgnoreCase));
        }

        return query.OrderByDescending(a => a.TriggeredAtUtc).ToArray();
    }

    public ScadaAlarm? AcknowledgeAlarm(string alarmId, string operatorId, string note)
    {
        if (!_alarms.TryGetValue(alarmId.Trim(), out var existing))
        {
            return null;
        }

        var updated = existing with
        {
            Acknowledged = true,
            AcknowledgedBy = string.IsNullOrWhiteSpace(operatorId) ? "scada-operator" : operatorId.Trim(),
            AcknowledgementNote = note.Trim(),
            AcknowledgedAtUtc = DateTimeOffset.UtcNow
        };

        _alarms[existing.AlarmId] = updated;
        return updated;
    }
}

[McpServerToolType]
public sealed class ScadaTools(ScadaStateStore store)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    [McpServerTool(Name = "list_assets"), Description("Lists all monitored SCADA/PLC industrial assets with their current operational status, zone, and fieldbus protocol.")]
    public string ListAssets()
    {
        var summary = store.ListAssets().Select(a => new
        {
            a.AssetId,
            a.Name,
            a.AssetType,
            a.Zone,
            a.Protocol,
            a.Status,
            a.FaultCode
        });

        return JsonSerializer.Serialize(new
        {
            timestampUtc = DateTimeOffset.UtcNow,
            count = store.AssetCount,
            assets = summary
        }, JsonOptions);
    }

    [McpServerTool(Name = "get_telemetry"), Description("Reads real-time SCADA register telemetry (temperature, pressure, vibration, flow rate, PLC scan time) for a specific asset ID such as PUMP-01 or COMPRESSOR-03.")]
    public string GetTelemetry(
        [Description("SCADA asset identifier (e.g., PUMP-01, COMPRESSOR-03, VALVE-04, RTU-NORTH-01).")] string assetId)
    {
        var asset = store.GetAsset(assetId);
        if (asset is null)
        {
            return JsonSerializer.Serialize(new
            {
                error = $"Asset '{assetId}' not found.",
                availableAssets = store.ListAssets().Select(a => a.AssetId)
            }, JsonOptions);
        }

        return JsonSerializer.Serialize(new
        {
            timestampUtc = DateTimeOffset.UtcNow,
            asset.AssetId,
            asset.Name,
            asset.Status,
            asset.Protocol,
            telemetry = new
            {
                temperatureC = asset.TemperatureC,
                pressureBar = asset.PressureBar,
                vibrationMmS = asset.VibrationMmS,
                flowRateM3H = asset.FlowRateM3H,
                plcScanTimeMs = asset.PlcScanTimeMs
            },
            activeAlarms = store.GetAlarms().Where(a => string.Equals(a.AssetId, asset.AssetId, StringComparison.OrdinalIgnoreCase))
        }, JsonOptions);
    }

    [McpServerTool(Name = "get_active_alarms"), Description("Returns active SCADA alarms, optionally filtered by severity (CRITICAL, HIGH, WARNING).")]
    public string GetActiveAlarms(
        [Description("Optional severity filter: CRITICAL, HIGH, or WARNING. Omit for all severities.")] string? severity = null,
        [Description("Set to true to also include acknowledged alarms.")] bool includeAcknowledged = false)
    {
        var alarms = store.GetAlarms(severity, includeAcknowledged);
        return JsonSerializer.Serialize(new
        {
            timestampUtc = DateTimeOffset.UtcNow,
            count = alarms.Count,
            severityFilter = severity ?? "ALL",
            alarms
        }, JsonOptions);
    }

    [McpServerTool(Name = "get_plc_diagnostics"), Description("Retrieves PLC/RTU fault codes, scan cycle diagnostics, and engineering diagnostic notes for a specific SCADA asset.")]
    public string GetPlcDiagnostics(
        [Description("SCADA asset identifier (e.g., PUMP-01, COMPRESSOR-03, VALVE-04, RTU-NORTH-01).")] string assetId)
    {
        var asset = store.GetAsset(assetId);
        if (asset is null)
        {
            return JsonSerializer.Serialize(new
            {
                error = $"Asset '{assetId}' not found.",
                availableAssets = store.ListAssets().Select(a => a.AssetId)
            }, JsonOptions);
        }

        return JsonSerializer.Serialize(new
        {
            timestampUtc = DateTimeOffset.UtcNow,
            asset.AssetId,
            asset.Name,
            asset.Zone,
            asset.Protocol,
            asset.Status,
            asset.FaultCode,
            asset.PlcScanTimeMs,
            diagnosticsNotes = asset.DiagnosticsNotes
        }, JsonOptions);
    }

    [McpServerTool(Name = "acknowledge_alarm"), Description("Safely acknowledges an active SCADA alarm with an operator ID and diagnostic note without altering PLC actuator setpoints.")]
    public string AcknowledgeAlarm(
        [Description("Alarm identifier to acknowledge (e.g., ALM-1042, ALM-1089, ALM-1015).")] string alarmId,
        [Description("Operator or supervisor identifier acknowledging the alarm.")] string operatorId,
        [Description("Short diagnostic or maintenance note explaining the acknowledgement.")] string note)
    {
        var updated = store.AcknowledgeAlarm(alarmId, operatorId, note);
        if (updated is null)
        {
            return JsonSerializer.Serialize(new
            {
                error = $"Alarm '{alarmId}' not found."
            }, JsonOptions);
        }

        return JsonSerializer.Serialize(new
        {
            acknowledged = true,
            alarm = updated
        }, JsonOptions);
    }
}
