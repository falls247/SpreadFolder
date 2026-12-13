namespace SpreadFolder.Core.Layout;

// ---- reshaping by rectangles (ペイン調整モード): a pane grows over its neighbours, the tree is built anew --------

public sealed partial class PaneLayout<T>
{
    /// <summary>How close two coordinates of the unit square must be to count as the same line.</summary>
    private const double ReshapeEpsilon = 1e-6;

    /// <summary>A pane's rectangle in the unit square, by its edges.</summary>
    private readonly record struct Box(T Pane, double X0, double Y0, double X1, double Y1);

    /// <summary>
    /// <paramref name="pane"/>'s edge on the <paramref name="direction"/> side moves out to
    /// <paramref name="to"/> (a coordinate of the unit square of <see cref="Arrange"/>: x for left / right,
    /// y for up / down). Over the strip it takes (its own width or height, from the edge to
    /// <paramref name="to"/>), a pane wholly inside closes and a pane partly inside gives up that part.
    /// The tree is built anew from the rectangles (the parts it can keep, with the lines of this layout
    /// first). Null when it cannot be done: <paramref name="to"/> is not outside the edge, a pane would be
    /// left as no rectangle (an L), a pane that gives up a part would be smaller than
    /// <see cref="PaneRules.MinWidth"/> × <see cref="PaneRules.MinHeight"/> in an area of
    /// <paramref name="areaWidth"/> × <paramref name="areaHeight"/> (0: not checked), or the rectangles
    /// make no tree (a pinwheel).
    /// </summary>
    public PaneLayout<T>? Grow(T pane, PaneDirection direction, double to, double areaWidth = 0, double areaHeight = 0)
    {
        RequireContains(pane, nameof(pane));
        if (double.IsNaN(to))
        {
            return null;
        }

        to = Math.Clamp(to, 0, 1);
        var boxes = Boxes();
        var from = boxes.First(b => ReferenceEquals(b.Pane, pane));
        bool horizontal = direction is PaneDirection.Left or PaneDirection.Right;
        double edge = direction switch
        {
            PaneDirection.Left => from.X0,
            PaneDirection.Right => from.X1,
            PaneDirection.Up => from.Y0,
            _ => from.Y1,
        };
        bool outward = direction is PaneDirection.Right or PaneDirection.Down ? to > edge + ReshapeEpsilon : to < edge - ReshapeEpsilon;
        if (!outward)
        {
            return null;
        }

        var strip = horizontal
            ? new Box(pane, Math.Min(edge, to), from.Y0, Math.Max(edge, to), from.Y1)
            : new Box(pane, from.X0, Math.Min(edge, to), from.X1, Math.Max(edge, to));
        var result = new List<Box>(boxes.Count);
        foreach (var b in boxes)
        {
            if (ReferenceEquals(b.Pane, pane))
            {
                result.Add(new Box(pane, Math.Min(b.X0, strip.X0), Math.Min(b.Y0, strip.Y0), Math.Max(b.X1, strip.X1), Math.Max(b.Y1, strip.Y1)));
                continue;
            }

            double ix0 = Math.Max(b.X0, strip.X0), ix1 = Math.Min(b.X1, strip.X1);
            double iy0 = Math.Max(b.Y0, strip.Y0), iy1 = Math.Min(b.Y1, strip.Y1);
            if (ix1 - ix0 <= ReshapeEpsilon || iy1 - iy0 <= ReshapeEpsilon)
            {
                result.Add(b); // outside the strip
                continue;
            }

            bool fullX = ix0 <= b.X0 + ReshapeEpsilon && ix1 >= b.X1 - ReshapeEpsilon;
            bool fullY = iy0 <= b.Y0 + ReshapeEpsilon && iy1 >= b.Y1 - ReshapeEpsilon;
            if (fullX && fullY)
            {
                continue; // wholly inside: it closes
            }

            Box? trimmed = null;
            if (fullY && ix0 <= b.X0 + ReshapeEpsilon)
            {
                trimmed = b with { X0 = ix1 };
            }
            else if (fullY && ix1 >= b.X1 - ReshapeEpsilon)
            {
                trimmed = b with { X1 = ix0 };
            }
            else if (fullX && iy0 <= b.Y0 + ReshapeEpsilon)
            {
                trimmed = b with { Y0 = iy1 };
            }
            else if (fullX && iy1 >= b.Y1 - ReshapeEpsilon)
            {
                trimmed = b with { Y1 = iy0 };
            }

            if (trimmed is not { } t)
            {
                return null; // the strip would cut it into an L or in two
            }

            if ((areaWidth > 0 && (t.X1 - t.X0) * areaWidth < PaneRules.MinWidth - ReshapeEpsilon)
                || (areaHeight > 0 && (t.Y1 - t.Y0) * areaHeight < PaneRules.MinHeight - ReshapeEpsilon))
            {
                return null;
            }

            result.Add(t);
        }

        var lines = Lines();
        var root = FromBoxes(result, 0, 0, 1, 1, lines);
        return root is null ? null : new PaneLayout<T>(root);
    }

    /// <summary>
    /// <paramref name="pane"/> grows over the pane next to it in <paramref name="direction"/>
    /// (<see cref="Neighbor"/>) up to that pane's far edge, which closes (<see cref="Grow"/>; panes partly in
    /// the way give up their part). Null at the edge of the layout or when <see cref="Grow"/> refuses.
    /// </summary>
    public PaneLayout<T>? Extend(T pane, PaneDirection direction, double areaWidth = 0, double areaHeight = 0)
    {
        if (Neighbor(pane, direction) is not { } next)
        {
            return null;
        }

        var b = Boxes().First(x => ReferenceEquals(x.Pane, next));
        double to = direction switch
        {
            PaneDirection.Left => b.X0,
            PaneDirection.Right => b.X1,
            PaneDirection.Up => b.Y0,
            _ => b.Y1,
        };
        return Grow(pane, direction, to, areaWidth, areaHeight);
    }

    /// <summary>
    /// The lines <paramref name="pane"/>'s edge on the <paramref name="direction"/> side could be pulled to
    /// (for snapping a drag): the edges of the other panes, and the edge of the layout, that lie beyond it
    /// that way, nearest first.
    /// </summary>
    public IReadOnlyList<double> GrowStops(T pane, PaneDirection direction)
    {
        RequireContains(pane, nameof(pane));
        var boxes = Boxes();
        var from = boxes.First(b => ReferenceEquals(b.Pane, pane));
        bool horizontal = direction is PaneDirection.Left or PaneDirection.Right;
        bool forward = direction is PaneDirection.Right or PaneDirection.Down;
        double edge = direction switch
        {
            PaneDirection.Left => from.X0,
            PaneDirection.Right => from.X1,
            PaneDirection.Up => from.Y0,
            _ => from.Y1,
        };
        var stops = new List<double>();
        foreach (var b in boxes)
        {
            foreach (double v in horizontal ? new[] { b.X0, b.X1 } : [b.Y0, b.Y1])
            {
                bool beyond = forward ? v > edge + ReshapeEpsilon : v < edge - ReshapeEpsilon;
                if (beyond && !stops.Any(s => Math.Abs(s - v) < ReshapeEpsilon))
                {
                    stops.Add(v);
                }
            }
        }

        stops.Sort((a, b) => forward ? a.CompareTo(b) : b.CompareTo(a));
        return stops;
    }

    /// <summary>
    /// The split whose line is <paramref name="pane"/>'s edge on the <paramref name="direction"/> side (the
    /// nearest such split above its leaf: Ctrl + an arrow moves it). Null when that edge is the layout's.
    /// </summary>
    public PaneSplit<T>? EdgeSplit(T pane, PaneDirection direction)
    {
        RequireContains(pane, nameof(pane));
        var axis = direction is PaneDirection.Left or PaneDirection.Right ? SplitAxis.Columns : SplitAxis.Rows;
        bool inFirst = direction is PaneDirection.Right or PaneDirection.Down; // the line is after the pane
        PaneSplit<T>? found = null;
        bool Walk(PaneNode<T> node)
        {
            switch (node)
            {
                case PaneLeaf<T> leaf:
                    return ReferenceEquals(leaf.Pane, pane);
                case PaneSplit<T> split:
                    if (Walk(split.First))
                    {
                        if (found is null && split.Axis == axis && inFirst)
                        {
                            found = split;
                        }

                        return true;
                    }

                    if (Walk(split.Second))
                    {
                        if (found is null && split.Axis == axis && !inFirst)
                        {
                            found = split;
                        }

                        return true;
                    }

                    return false;
                default:
                    return false;
            }
        }

        Walk(Root);
        return found;
    }

    /// <summary>
    /// The same tree with every split at the ratio that gives the panes of a row (or a column) of splits
    /// along one axis the same share: three columns get a third each.
    /// </summary>
    public PaneLayout<T> Equalize()
    {
        static int Weight(PaneNode<T> node, SplitAxis axis) =>
            node is PaneSplit<T> split && split.Axis == axis ? Weight(split.First, axis) + Weight(split.Second, axis) : 1;

        static PaneNode<T> Of(PaneNode<T> node)
        {
            if (node is not PaneSplit<T> split)
            {
                return node;
            }

            int first = Weight(split.First, split.Axis);
            int second = Weight(split.Second, split.Axis);
            return new PaneSplit<T>(split.Axis, (double)first / (first + second), Of(split.First), Of(split.Second));
        }

        return new PaneLayout<T>(Of(Root));
    }

    private List<Box> Boxes() => Arrange().Select(r => new Box(r.Pane, r.X, r.Y, r.X + r.Width, r.Y + r.Height)).ToList();

    /// <summary>The split lines of this layout (axis, position, the span they run over, depth in the tree): kept first when the tree is built anew.</summary>
    private List<(SplitAxis Axis, double At, double From, double To, int Depth)> Lines()
    {
        var lines = new List<(SplitAxis, double, double, double, int)>();
        void Walk(PaneNode<T> node, double x0, double y0, double x1, double y1, int depth)
        {
            if (node is not PaneSplit<T> split)
            {
                return;
            }

            if (split.Axis == SplitAxis.Columns)
            {
                double at = x0 + ((x1 - x0) * split.Ratio);
                lines.Add((SplitAxis.Columns, at, y0, y1, depth));
                Walk(split.First, x0, y0, at, y1, depth + 1);
                Walk(split.Second, at, y0, x1, y1, depth + 1);
            }
            else
            {
                double at = y0 + ((y1 - y0) * split.Ratio);
                lines.Add((SplitAxis.Rows, at, x0, x1, depth));
                Walk(split.First, x0, y0, x1, at, depth + 1);
                Walk(split.Second, x0, at, x1, y1, depth + 1);
            }
        }

        Walk(Root, 0, 0, 1, 1, 0);
        return lines;
    }

    /// <summary>
    /// A tree whose leaves fill the box (<paramref name="x0"/>, <paramref name="y0"/>)–(<paramref name="x1"/>,
    /// <paramref name="y1"/>) as <paramref name="boxes"/> do: cut the box where no rectangle crosses, then each
    /// side the same way. Of the cuts possible, one along a line of the old layout (<paramref name="lines"/>,
    /// the highest in its tree first) is taken first. Null when there is no cut (a pinwheel).
    /// </summary>
    private static PaneNode<T>? FromBoxes(List<Box> boxes, double x0, double y0, double x1, double y1, List<(SplitAxis Axis, double At, double From, double To, int Depth)> lines)
    {
        if (boxes.Count == 1)
        {
            return new PaneLeaf<T>(boxes[0].Pane);
        }

        (SplitAxis Axis, double At)? best = null;
        int bestRank = int.MaxValue;
        foreach (var axis in new[] { SplitAxis.Columns, SplitAxis.Rows })
        {
            foreach (var b in boxes)
            {
                double at = axis == SplitAxis.Columns ? b.X1 : b.Y1;
                double end = axis == SplitAxis.Columns ? x1 : y1;
                if (at >= end - ReshapeEpsilon)
                {
                    continue;
                }

                bool clean = boxes.All(o => axis == SplitAxis.Columns
                    ? o.X1 <= at + ReshapeEpsilon || o.X0 >= at - ReshapeEpsilon
                    : o.Y1 <= at + ReshapeEpsilon || o.Y0 >= at - ReshapeEpsilon);
                if (!clean)
                {
                    continue;
                }

                // An old line along this cut that ran over the whole box keeps its place in the tree first.
                double from = axis == SplitAxis.Columns ? y0 : x0;
                double to = axis == SplitAxis.Columns ? y1 : x1;
                int rank = lines
                    .Where(l => l.Axis == axis && Math.Abs(l.At - at) < ReshapeEpsilon && l.From <= from + ReshapeEpsilon && l.To >= to - ReshapeEpsilon)
                    .Select(l => l.Depth)
                    .DefaultIfEmpty(int.MaxValue - 1)
                    .Min();
                if (best is null || rank < bestRank)
                {
                    best = (axis, at);
                    bestRank = rank;
                }
            }
        }

        if (best is not { } cut)
        {
            return null;
        }

        bool columns = cut.Axis == SplitAxis.Columns;
        var firstBoxes = boxes.Where(b => columns ? b.X1 <= cut.At + ReshapeEpsilon : b.Y1 <= cut.At + ReshapeEpsilon).ToList();
        var secondBoxes = boxes.Where(b => columns ? b.X1 > cut.At + ReshapeEpsilon : b.Y1 > cut.At + ReshapeEpsilon).ToList();
        var first = columns ? FromBoxes(firstBoxes, x0, y0, cut.At, y1, lines) : FromBoxes(firstBoxes, x0, y0, x1, cut.At, lines);
        var second = columns ? FromBoxes(secondBoxes, cut.At, y0, x1, y1, lines) : FromBoxes(secondBoxes, x0, cut.At, x1, y1, lines);
        if (first is null || second is null)
        {
            return null;
        }

        double ratio = columns ? (cut.At - x0) / (x1 - x0) : (cut.At - y0) / (y1 - y0);
        return new PaneSplit<T>(cut.Axis, ratio, first, second);
    }
}
