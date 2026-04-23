#nullable enable

using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Dashboard;

/// <summary>
/// Draws the 21-agent Swan Swarm topology on a WPF Canvas.
/// Hierarchy is derived from the same (id, boss_id) data as swarm_config.py.
/// No coordinates are hardcoded — all positions are calculated from canvas size.
/// </summary>
public partial class SwarmCanvas : UserControl
{
    // -----------------------------------------------------------------------
    // Hierarchy data — mirrors swarm_config.py AGENTS list exactly.
    // agent_id -> boss_id (null = L1 root)
    // -----------------------------------------------------------------------
    private static readonly IReadOnlyList<(int Id, int? BossId)> AgentDefs =
    [
        (1,  null),
        (2,  1), (3, 1), (4, 1),
        (5,  2), (6,  2), (7,  2), (8,  2), (9,  2), (10, 2),
        (11, 3), (12, 3), (13, 3), (14, 3), (15, 3), (16, 3),
        (17, 4), (18, 4), (19, 4), (20, 4), (21, 4),
    ];

    // -----------------------------------------------------------------------
    // Brand colours
    // -----------------------------------------------------------------------
    private static readonly Brush BgBrush        = new SolidColorBrush(Color.FromRgb(0x0D, 0x1B, 0x2A));
    private static readonly Brush NodeFill        = new SolidColorBrush(Color.FromRgb(0x1E, 0x3A, 0x5F));
    private static readonly Brush NodeStroke      = new SolidColorBrush(Color.FromRgb(0xF2, 0xA9, 0x00));
    private static readonly Brush NodeActiveFill  = new SolidColorBrush(Color.FromRgb(0xF2, 0xA9, 0x00));
    private static readonly Brush EdgeDefault     = new SolidColorBrush(Color.FromRgb(0x2A, 0x4A, 0x6F));
    private static readonly Brush EdgeActive      = new SolidColorBrush(Color.FromRgb(0xF2, 0xA9, 0x00));
    private static readonly Brush LabelBrush      = new SolidColorBrush(Color.FromRgb(0xC8, 0xD8, 0xE8));

    private const double NodeRadius   = 18.0;
    private const double PulseDurationMs = 300.0;

    // -----------------------------------------------------------------------
    // Runtime state — populated in BuildLayout()
    // -----------------------------------------------------------------------
    private readonly Dictionary<int, Point>     _nodeCenter = new();
    private readonly Dictionary<int, Ellipse>   _nodeShape  = new();
    private readonly Dictionary<(int, int), Line> _edgeShape = new();  // (childId, bossId)

    public SwarmCanvas()
    {
        InitializeComponent();
        // Freeze immutable brushes for render performance
        BgBrush.Freeze();
        NodeFill.Freeze();
        NodeStroke.Freeze();
        NodeActiveFill.Freeze();
        EdgeDefault.Freeze();
        EdgeActive.Freeze();
        LabelBrush.Freeze();
    }

    // -----------------------------------------------------------------------
    // Layout
    // -----------------------------------------------------------------------

    private void OnCanvasSizeChanged(object sender, SizeChangedEventArgs e)
    {
        BuildLayout();
    }

    /// <summary>
    /// Clears and redraws every node and edge based on current canvas size.
    /// Positions are computed from row membership and sibling index — no hardcoded coordinates.
    /// </summary>
    private void BuildLayout()
    {
        TopologyCanvas.Children.Clear();
        _nodeCenter.Clear();
        _nodeShape.Clear();
        _edgeShape.Clear();

        double w = TopologyCanvas.ActualWidth;
        double h = TopologyCanvas.ActualHeight;

        if (w < 1 || h < 1)
            return;

        // Split canvas into 3 horizontal bands for L1 / L2 / L3
        double rowL1 = h * 0.15;
        double rowL2 = h * 0.50;
        double rowL3 = h * 0.85;

        // Collect nodes by level
        var l1 = new List<int>();
        var l2 = new List<int>();
        var l3 = new List<int>();

        foreach ((int id, int? bossId) in AgentDefs)
        {
            if (bossId is null)
                l1.Add(id);
            else if (bossId == 1)
                l2.Add(id);
            else
                l3.Add(id);
        }

        // Assign centres: distribute evenly across canvas width
        AssignRow(l1, w, rowL1);
        AssignRow(l2, w, rowL2);
        AssignRow(l3, w, rowL3);

        // Draw edges first so nodes appear on top
        foreach ((int id, int? bossId) in AgentDefs)
        {
            if (bossId is null)
                continue;

            if (!_nodeCenter.TryGetValue(id, out Point child))
                continue;
            if (!_nodeCenter.TryGetValue(bossId.Value, out Point boss))
                continue;

            Line line = new Line
            {
                X1 = boss.X,  Y1 = boss.Y,
                X2 = child.X, Y2 = child.Y,
                Stroke          = EdgeDefault,
                StrokeThickness = 1.5,
                IsHitTestVisible = false,
            };
            _edgeShape[(id, bossId.Value)] = line;
            TopologyCanvas.Children.Add(line);
        }

        // Draw nodes on top of edges
        foreach ((int id, _) in AgentDefs)
        {
            if (!_nodeCenter.TryGetValue(id, out Point center))
                continue;

            double left = center.X - NodeRadius;
            double top  = center.Y - NodeRadius;

            Ellipse ellipse = new Ellipse
            {
                Width           = NodeRadius * 2,
                Height          = NodeRadius * 2,
                Fill            = NodeFill,
                Stroke          = NodeStroke,
                StrokeThickness = 1.5,
                IsHitTestVisible = false,
            };
            System.Windows.Automation.AutomationProperties.SetName(ellipse, $"Agent {id}");
            Canvas.SetLeft(ellipse, left);
            Canvas.SetTop(ellipse,  top);
            _nodeShape[id] = ellipse;
            TopologyCanvas.Children.Add(ellipse);

            // Label
            TextBlock label = new TextBlock
            {
                Text       = id.ToString(),
                Foreground = LabelBrush,
                FontFamily = new FontFamily("Consolas"),
                FontSize   = 9,
                IsHitTestVisible = false,
            };
            // Measure to centre; TextBlock needs to be added to canvas first
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double lw = label.DesiredSize.Width;
            double lh = label.DesiredSize.Height;
            Canvas.SetLeft(label, center.X - lw / 2.0);
            Canvas.SetTop(label,  center.Y - lh / 2.0);
            TopologyCanvas.Children.Add(label);
        }
    }

    /// <summary>
    /// Distributes a list of agent IDs evenly across canvas width at the given Y row.
    /// Stores results in _nodeCenter.
    /// </summary>
    private void AssignRow(List<int> ids, double canvasWidth, double y)
    {
        int count = ids.Count;
        for (int i = 0; i < count; i++)
        {
            // +1 slot on each side as margin: divide into (count+1) slots
            double x = canvasWidth * (i + 1.0) / (count + 1.0);
            _nodeCenter[ids[i]] = new Point(x, y);
        }
    }

    // -----------------------------------------------------------------------
    // Public pulse API — called from MainWindow on message arrival
    // -----------------------------------------------------------------------

    /// <summary>
    /// Flashes the node for <paramref name="agentId"/> and its edge to its boss
    /// amber for 300 ms, then reverts to default colours.
    /// Safe to call from any thread.
    /// </summary>
    public void PulseNode(int agentId)
    {
        Dispatcher.InvokeAsync(() => DoNodePulse(agentId));
    }

    /// <summary>
    /// Flashes the edge between <paramref name="fromId"/> and <paramref name="toId"/> amber
    /// for 300 ms, then reverts.
    /// Safe to call from any thread.
    /// </summary>
    public void PulseEdge(int fromId, int toId)
    {
        Dispatcher.InvokeAsync(() => DoEdgePulse(fromId, toId));
    }

    // -----------------------------------------------------------------------
    // Internal pulse helpers — must run on UI thread
    // -----------------------------------------------------------------------

    private void DoNodePulse(int agentId)
    {
        if (!_nodeShape.TryGetValue(agentId, out Ellipse? ellipse))
            return;

        ellipse.Fill = NodeActiveFill;

        // Also light the edge toward its boss
        foreach ((int id, int? bossId) in AgentDefs)
        {
            if (id != agentId || bossId is null)
                continue;
            DoEdgePulse(agentId, bossId.Value);
            break;
        }

        ScheduleRevert(PulseDurationMs, () =>
        {
            if (_nodeShape.TryGetValue(agentId, out Ellipse? e))
                e.Fill = NodeFill;
        });
    }

    private void DoEdgePulse(int fromId, int toId)
    {
        // Try both directions — the dictionary key is always (childId, bossId)
        Line? line = null;
        if (!_edgeShape.TryGetValue((fromId, toId), out line))
            _edgeShape.TryGetValue((toId, fromId), out line);

        if (line is null)
            return;

        line.Stroke = EdgeActive;
        line.StrokeThickness = 2.5;

        ScheduleRevert(PulseDurationMs, () =>
        {
            // Re-lookup in case layout was rebuilt
            Line? l = null;
            if (!_edgeShape.TryGetValue((fromId, toId), out l))
                _edgeShape.TryGetValue((toId, fromId), out l);
            if (l is null)
                return;
            l.Stroke = EdgeDefault;
            l.StrokeThickness = 1.5;
        });
    }

    /// <summary>
    /// Fires <paramref name="action"/> on the UI thread after <paramref name="delayMs"/> milliseconds
    /// using a single-tick DispatcherTimer.
    /// </summary>
    private void ScheduleRevert(double delayMs, Action action)
    {
        DispatcherTimer timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(delayMs),
        };
        timer.Tick += (s, e) =>
        {
            timer.Stop();
            action();
        };
        timer.Start();
    }
}
