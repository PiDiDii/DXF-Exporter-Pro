namespace InventorDxfExporter.Core;

public readonly record struct HolePoint(double X, double Y, double Z)
{
    internal double Length => Math.Sqrt(Dot(this));
    internal bool IsFinite => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Z);
    internal double Dot(HolePoint other) => X * other.X + Y * other.Y + Z * other.Z;

    public static HolePoint operator +(HolePoint a, HolePoint b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static HolePoint operator -(HolePoint a, HolePoint b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static HolePoint operator *(HolePoint point, double scale) =>
        new(point.X * scale, point.Y * scale, point.Z * scale);
}

public sealed record InspectionHole(
    int Id, string PlateId, string PlateName, HolePoint Center, HolePoint Axis, double DiameterMm);

public sealed record HoleInspectionOptions(double ToleranceMm = 0.05, double SearchMm = 3, double AxialLimitMm = 30);

public enum HoleMatchStatus { Aligned, Offset, Unmatched, Ambiguous }

public sealed record HoleMatchRow(
    InspectionHole First, InspectionHole? Second, double? OffsetMm, double? AxialMm,
    HoleMatchStatus Status, int? PositionId);

public sealed record BoltPosition(int Id, IReadOnlyList<InspectionHole> Holes, HoleMatchStatus Status)
{
    public double MaxOffsetMm { get; init; }
}

public sealed record HoleInspectionResult(IReadOnlyList<HoleMatchRow> Rows, IReadOnlyList<BoltPosition> Positions);

public static class HoleMatcher
{
    private const double EpsilonMm = 1e-9;
    private static readonly double MinimumAxisDot = Math.Cos(Math.PI / 180);

    public static HoleInspectionResult Inspect(
        IReadOnlyList<InspectionHole> holes, HoleInspectionOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(holes);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        if (!double.IsFinite(options.ToleranceMm) || options.ToleranceMm < 0
            || !double.IsFinite(options.SearchMm) || options.SearchMm < options.ToleranceMm
            || !double.IsFinite(options.AxialLimitMm) || options.AxialLimitMm < 0)
            throw new ArgumentOutOfRangeException(nameof(options), "Các ngưỡng kiểm tra lỗ không hợp lệ.");

        var geometry = new Dictionary<int, HoleGeometry>(holes.Count);
        foreach (var hole in holes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var axisLength = hole.Axis.Length;
            if (!hole.Center.IsFinite || !double.IsFinite(axisLength) || axisLength <= 0
                || !double.IsFinite(hole.DiameterMm) || hole.DiameterMm <= 0
                || string.IsNullOrEmpty(hole.PlateId))
                throw new ArgumentException($"Hình học lỗ {hole.Id} không hợp lệ.", nameof(holes));
            if (!geometry.TryAdd(hole.Id, new HoleGeometry(hole, hole.Axis * (1 / axisLength))))
                throw new ArgumentException($"Mã lỗ {hole.Id} bị trùng.", nameof(holes));
        }

        var matches = FindMatches(geometry, options, cancellationToken);
        var adjacency = new Dictionary<int, List<Match>>();
        foreach (var match in matches)
        {
            AddAdjacency(adjacency, match.FirstId, match);
            AddAdjacency(adjacency, match.SecondId, match);
        }

        var rows = new List<HoleMatchRow>();
        var positions = new List<BoltPosition>();
        var visited = new HashSet<int>();
        foreach (var id in geometry.Keys.Order())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!visited.Add(id))
                continue;
            if (!adjacency.ContainsKey(id))
            {
                rows.Add(new HoleMatchRow(geometry[id].Hole, null, null, null, HoleMatchStatus.Unmatched, null));
                continue;
            }

            var component = new List<int> { id };
            var connectedMatches = new Dictionary<Pair, Match>();
            for (var index = 0; index < component.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                foreach (var match in adjacency[component[index]])
                {
                    connectedMatches.TryAdd(Pair.Of(match.FirstId, match.SecondId), match);
                    var neighbor = match.FirstId == component[index] ? match.SecondId : match.FirstId;
                    if (visited.Add(neighbor))
                        component.Add(neighbor);
                }
            }

            var layerHoles = component.Count <= 3 ? SortLayers(component, geometry) : [];
            if (layerHoles.Length > 0 && TryGetPosition(layerHoles, connectedMatches, options, out var interfaces, out var maxOffset))
            {
                var position = new BoltPosition(
                    positions.Count + 1, layerHoles.Select(layer => layer.Hole).ToArray(),
                    Classify(maxOffset, options.ToleranceMm)) { MaxOffsetMm = maxOffset };
                positions.Add(position);
                foreach (var match in interfaces)
                    rows.Add(ToRow(geometry, match, Classify(match.OffsetMm, options.ToleranceMm), position.Id));
                continue;
            }

            foreach (var match in connectedMatches.Values.OrderBy(match => match.FirstId).ThenBy(match => match.SecondId))
                rows.Add(ToRow(geometry, match, HoleMatchStatus.Ambiguous, null));
        }

        return new HoleInspectionResult(rows, positions);
    }

    private static List<Match> FindMatches(
        Dictionary<int, HoleGeometry> holes, HoleInspectionOptions options, CancellationToken cancellationToken)
    {
        // A qualifying pair lies inside this radius regardless of its hole-axis orientation.
        var cellWidth = Math.Max(1, double.Hypot(options.SearchMm + EpsilonMm, options.AxialLimitMm + EpsilonMm));
        var grid = new Dictionary<(long X, long Y, long Z), List<HoleGeometry>>();
        var choices = new Dictionary<(int Id, string OtherPlate), BestChoice>();
        foreach (var second in holes.Values)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (x, y, z) = CellOf(second.Hole.Center, cellWidth);
            for (var dx = -1; dx <= 1; dx++)
            for (var dy = -1; dy <= 1; dy++)
            for (var dz = -1; dz <= 1; dz++)
            {
                if (!grid.TryGetValue((x + dx, y + dy, z + dz), out var cell))
                    continue;
                foreach (var first in cell)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (first.Hole.PlateId == second.Hole.PlateId
                        || !TryMeasure(first, second, out var offset, out var axial)
                        || offset > options.SearchMm + EpsilonMm || axial > options.AxialLimitMm + EpsilonMm)
                        continue;
                    var pair = Pair.Of(first.Hole.Id, second.Hole.Id);
                    var match = new Match(pair.First, pair.Second, offset, axial, IsAmbiguous: false);
                    AddChoice(choices, (first.Hole.Id, second.Hole.PlateId), match);
                    AddChoice(choices, (second.Hole.Id, first.Hole.PlateId), match);
                }
            }

            if (!grid.TryGetValue((x, y, z), out var bucket))
                grid[(x, y, z)] = bucket = [];
            bucket.Add(second);
        }

        var matches = new List<Match>();
        foreach (var (key, choice) in choices)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var candidate in choice.Matches)
            {
                if (candidate.FirstId != key.Id)
                    continue;
                var firstPlate = holes[candidate.FirstId].Hole.PlateId;
                var reciprocal = choices[(candidate.SecondId, firstPlate)];
                if (reciprocal.OffsetMm + EpsilonMm < candidate.OffsetMm)
                    continue;
                matches.Add(candidate with { IsAmbiguous = choice.Matches.Count > 1 || reciprocal.Matches.Count > 1 });
            }
        }
        return matches;
    }

    private static (long X, long Y, long Z) CellOf(HolePoint center, double width) =>
        (checked((long)Math.Floor(center.X / width)),
         checked((long)Math.Floor(center.Y / width)),
         checked((long)Math.Floor(center.Z / width)));

    private static void AddChoice(Dictionary<(int Id, string OtherPlate), BestChoice> choices,
        (int Id, string OtherPlate) key, Match match)
    {
        if (!choices.TryGetValue(key, out var choice))
        {
            choices.Add(key, new BestChoice(match));
            return;
        }
        if (match.OffsetMm > choice.OffsetMm + EpsilonMm)
            return;
        if (match.OffsetMm < choice.OffsetMm)
        {
            choice.OffsetMm = match.OffsetMm;
            choice.Matches.RemoveAll(candidate => candidate.OffsetMm > choice.OffsetMm + EpsilonMm);
        }
        choice.Matches.Add(match);
    }

    private static void AddAdjacency(Dictionary<int, List<Match>> adjacency, int id, Match match)
    {
        if (!adjacency.TryGetValue(id, out var list))
            adjacency[id] = list = [];
        list.Add(match);
    }

    private static HoleGeometry[] SortLayers(IEnumerable<int> component, Dictionary<int, HoleGeometry> geometry)
    {
        var layers = component.Select(id => geometry[id]).ToArray();
        var origin = layers[0].Hole.Center;
        var reference = layers[0].UnitAxis;
        return layers.OrderBy(layer => (layer.Hole.Center - origin).Dot(reference))
            .ThenBy(layer => layer.Hole.Id).ToArray();
    }

    private static bool TryGetPosition(
        HoleGeometry[] layers, Dictionary<Pair, Match> matches, HoleInspectionOptions options,
        out List<Match> interfaces, out double maxOffset)
    {
        interfaces = [];
        maxOffset = 0;
        if (layers.Select(layer => layer.Hole.PlateId).Distinct().Count() != layers.Length
            || matches.Values.Any(match => match.IsAmbiguous))
            return false;

        for (var index = 1; index < layers.Length; index++)
        {
            if (!matches.TryGetValue(Pair.Of(layers[index - 1].Hole.Id, layers[index].Hole.Id), out var match))
                return false;
            interfaces.Add(match);
            maxOffset = Math.Max(maxOffset, match.OffsetMm);
        }

        if (layers.Length == 3)
        {
            // The outer holes may be more than 30 mm apart across the full stack.
            if (!TryMeasure(layers[0], layers[2], out var outerOffset, out _)
                || outerOffset > options.SearchMm + EpsilonMm)
                return false;
            maxOffset = Math.Max(maxOffset, outerOffset);
        }
        return true;
    }

    private static bool TryMeasure(HoleGeometry first, HoleGeometry second, out double offset, out double axial)
    {
        offset = axial = 0;
        var cosine = first.UnitAxis.Dot(second.UnitAxis);
        // Opposite cylinder orientations still describe the same hole direction.
        if (Math.Abs(cosine) < MinimumAxisDot)
            return false;
        var commonAxis = first.UnitAxis + second.UnitAxis * (cosine < 0 ? -1 : 1);
        commonAxis *= 1 / commonAxis.Length;
        var delta = second.Hole.Center - first.Hole.Center;
        var axialProjection = delta.Dot(commonAxis);
        axial = Math.Abs(axialProjection);
        offset = (delta - commonAxis * axialProjection).Length;
        return true;
    }

    private static HoleMatchStatus Classify(double offset, double tolerance) =>
        offset <= tolerance + EpsilonMm ? HoleMatchStatus.Aligned : HoleMatchStatus.Offset;

    private static HoleMatchRow ToRow(Dictionary<int, HoleGeometry> geometry, Match match,
        HoleMatchStatus status, int? positionId) =>
        new(geometry[match.FirstId].Hole, geometry[match.SecondId].Hole, match.OffsetMm, match.AxialMm, status, positionId);

    private readonly record struct HoleGeometry(InspectionHole Hole, HolePoint UnitAxis);
    private readonly record struct Match(int FirstId, int SecondId, double OffsetMm, double AxialMm, bool IsAmbiguous);

    private readonly record struct Pair(int First, int Second)
    {
        public static Pair Of(int a, int b) => a < b ? new Pair(a, b) : new Pair(b, a);
    }

    private sealed class BestChoice(Match match)
    {
        public double OffsetMm { get; set; } = match.OffsetMm;
        public List<Match> Matches { get; } = [match];
    }
}
