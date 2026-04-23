#nullable enable

using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Windows;
using Microsoft.Extensions.Configuration;

namespace Dashboard;

public partial class MainWindow : Window
{
    private readonly int _port;
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;

    // Registry of live client writers, keyed by remote endpoint string.
    // Allows writing back to connected agents.
    private readonly ConcurrentDictionary<string, StreamWriter> _clients = new();

    // Tracks unique agent IDs seen via heartbeat messages.
    private readonly HashSet<int> _seenAgents = new();
    private readonly object _seenAgentsLock = new();
    private const int ExpectedAgents = 21;

    public MainWindow()
    {
        InitializeComponent();

        IConfiguration config = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
            .Build();

        _port = config.GetValue<int>("Listener:Port");

        Loaded += OnLoaded;
        Closed += OnClosed;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _cts = new CancellationTokenSource();
        AppendLine($"[INFO] Listening on port {_port}...");
        RefreshStatusBar();
        _ = RunListenerAsync(_cts.Token);
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _cts?.Cancel();
        _listener?.Stop();
    }

    // ------------------------------------------------------------------
    // Task sending
    // ------------------------------------------------------------------

    private void OnSendTaskClicked(object sender, RoutedEventArgs e)
    {
        string text = TaskInput.Text.Trim();
        if (string.IsNullOrEmpty(text))
        {
            AppendLine("[WARN] Task payload is empty — nothing sent.");
            return;
        }

        // Pick the first registered client writer
        KeyValuePair<string, StreamWriter>? first = null;
        foreach (KeyValuePair<string, StreamWriter> pair in _clients)
        {
            first = pair;
            break;
        }

        if (first is null)
        {
            AppendLine("[WARN] No agents connected — task not sent.");
            return;
        }

        string endpoint = first.Value.Key;
        StreamWriter writer = first.Value.Value;

        string taskJson = BuildTaskJson(text);
        AppendLine($"[TASK >>] {endpoint}  {taskJson}");

        _ = SendToClientAsync(endpoint, writer, taskJson);

        TaskInput.Clear();
    }

    private static string BuildTaskJson(string msg)
    {
        var doc = new
        {
            id = 0,
            boss_id = (int?)null,
            type = "task",
            payload = new { msg },
            ts = DateTime.UtcNow.ToString("o"),
        };
        return JsonSerializer.Serialize(doc);
    }

    private async Task SendToClientAsync(string endpoint, StreamWriter writer, string json)
    {
        try
        {
            await writer.WriteLineAsync(json);
            await writer.FlushAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await Dispatcher.InvokeAsync(() =>
                AppendLine($"[ERROR] Failed to send to {endpoint}: {ex.Message}"));
        }
    }

    // ------------------------------------------------------------------
    // Listener
    // ------------------------------------------------------------------

    private async Task RunListenerAsync(CancellationToken ct)
    {
        try
        {
            _listener = new TcpListener(IPAddress.Loopback, _port);
            _listener.Start();

            while (!ct.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync(ct);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                // Fire-and-forget per client; exceptions surface to UI feed
                _ = HandleClientAsync(client, ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await Dispatcher.InvokeAsync(() =>
            {
                AppendLine($"[ERROR] Listener crashed: {ex.Message}");
                StatusBar.Text = "Listener stopped — error";
            });
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        string remoteEndpoint = client.Client.RemoteEndPoint?.ToString() ?? "unknown";
        await Dispatcher.InvokeAsync(() =>
            AppendLine($"[CONNECT] Agent connected from {remoteEndpoint}"));

        try
        {
            using (client)
            using (NetworkStream stream = client.GetStream())
            {
                // Keep writer open for the lifetime of the client connection
                // so OnSendTaskClicked can write back.
                StreamWriter writer = new StreamWriter(stream, leaveOpen: true)
                {
                    AutoFlush = false,
                    NewLine = "\n",
                };
                StreamReader reader = new StreamReader(stream, leaveOpen: true);

                _clients[remoteEndpoint] = writer;

                try
                {
                    while (!ct.IsCancellationRequested)
                    {
                        string? line;
                        try
                        {
                            line = await reader.ReadLineAsync(ct);
                        }
                        catch (OperationCanceledException)
                        {
                            break;
                        }

                        if (line is null)
                            break; // client closed

                        if (line.Length == 0)
                            continue;

                        string captured = line;

                        // Parse once on background thread — extract id/boss_id/type for pulse
                        (string msgType, int agentId, int bossId) parsed = ParseMessage(captured);
                        TryRecordHeartbeat(parsed.msgType, parsed.agentId);

                        await Dispatcher.InvokeAsync(() =>
                        {
                            AppendLine(FormatIncoming(captured, parsed.msgType, parsed.agentId));
                            RefreshStatusBar();
                            FirePulse(parsed.msgType, parsed.agentId, parsed.bossId);
                        });
                    }
                }
                finally
                {
                    _clients.TryRemove(remoteEndpoint, out _);
                    writer.Dispose();
                    reader.Dispose();
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await Dispatcher.InvokeAsync(() =>
                AppendLine($"[ERROR] Client {remoteEndpoint} dropped: {ex.Message}"));
        }
        finally
        {
            _clients.TryRemove(remoteEndpoint, out _);
            await Dispatcher.InvokeAsync(() =>
                AppendLine($"[DISCONNECT] {remoteEndpoint} disconnected"));
        }
    }

    // ------------------------------------------------------------------
    // Canvas pulse dispatch — must run on UI thread
    // ------------------------------------------------------------------

    /// <summary>
    /// Triggers the appropriate canvas visual based on message type.
    /// heartbeat  → PulseNode (node + edge-to-boss flashes)
    /// task/result → PulseEdge between the two participants
    /// </summary>
    private void FirePulse(string msgType, int agentId, int bossId)
    {
        if (agentId <= 0)
            return;

        switch (msgType)
        {
            case "heartbeat":
                Topology.PulseNode(agentId);
                break;

            case "task":
            case "result":
                if (bossId > 0)
                    Topology.PulseEdge(agentId, bossId);
                break;

            case "error":
                // Still pulse the node so the operator can see which agent faulted
                Topology.PulseNode(agentId);
                break;
        }
    }

    // ------------------------------------------------------------------
    // Message parsing — called from background I/O thread
    // ------------------------------------------------------------------

    /// <summary>
    /// Parses a raw JSON line and returns (type, id, boss_id).
    /// Returns ("", 0, 0) if parsing fails — callers must guard on agentId > 0.
    /// Never throws.
    /// </summary>
    private static (string MsgType, int AgentId, int BossId) ParseMessage(string raw)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(raw);
            JsonElement root = doc.RootElement;

            string msgType = root.TryGetProperty("type", out JsonElement t)
                ? t.GetString() ?? string.Empty
                : string.Empty;

            int agentId = 0;
            if (root.TryGetProperty("id", out JsonElement idEl))
                idEl.TryGetInt32(out agentId);

            int bossId = 0;
            if (root.TryGetProperty("boss_id", out JsonElement bossEl)
                && bossEl.ValueKind == JsonValueKind.Number)
                bossEl.TryGetInt32(out bossId);

            return (msgType, agentId, bossId);
        }
        catch (JsonException)
        {
            return (string.Empty, 0, 0);
        }
    }

    // ------------------------------------------------------------------
    // Formatting
    // ------------------------------------------------------------------

    /// <summary>
    /// Produces a readable log label from a pre-parsed message.
    /// Falls back to the raw string if type is unknown.
    /// </summary>
    private static string FormatIncoming(string raw, string msgType, int agentId)
    {
        string id = agentId > 0 ? agentId.ToString() : "?";

        return msgType switch
        {
            "heartbeat" => $"[HB   id={id}]",
            "result"    => $"[RESULT id={id}] {raw}",
            "error"     => $"[ERR  id={id}] {raw}",
            ""          => $"[RAW] {raw}",
            _           => $"[{msgType.ToUpperInvariant()} id={id}] {raw}",
        };
    }

    // ------------------------------------------------------------------
    // Agent tracking — thread-safe, called from background I/O threads
    // ------------------------------------------------------------------

    /// <summary>
    /// Records the agent id when a heartbeat message is received.
    /// Must not touch UI elements — called from the reader thread.
    /// </summary>
    private void TryRecordHeartbeat(string msgType, int agentId)
    {
        if (msgType != "heartbeat" || agentId <= 0)
            return;

        lock (_seenAgentsLock)
        {
            _seenAgents.Add(agentId);
        }
    }

    // ------------------------------------------------------------------
    // UI helpers — must be called from UI thread
    // ------------------------------------------------------------------

    /// <summary>Appends a timestamped line to the status feed and auto-scrolls.</summary>
    private void AppendLine(string text)
    {
        string entry = $"{DateTime.Now:HH:mm:ss.fff}  {text}";
        StatusFeed.Items.Add(entry);
        StatusFeed.ScrollIntoView(entry);
    }

    /// <summary>
    /// Rebuilds the status bar text from current state.
    /// Must be called from the UI thread.
    /// </summary>
    private void RefreshStatusBar()
    {
        int count;
        lock (_seenAgentsLock)
        {
            count = _seenAgents.Count;
        }
        StatusBar.Text = $"Listening on 127.0.0.1:{_port} | Agents: {count}/{ExpectedAgents}";
    }
}
