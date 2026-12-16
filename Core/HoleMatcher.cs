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

public sealed record HoleInspectionOptions(double ToleranceMm = 0.05, double SearchMm = 3, double AxialLimitMm = 30)
{
    public HoleDiameterPair? DiameterPair { get; init; }
}

public sealed record HoleDiameterPair(double FirstMm, double SecondMm)
{
    public const double ToleranceMm = 0.01;

    public bool Includes(double diameterMm) => Near(diameterMm, FirstMm) || Near(diameterMm, SecondMm);

    public bool Matches(double firstMm, double secondMm) =>
        Near(firstMm, FirstMm) && Near(secondMm, SecondMm)
        || Near(firstMm, SecondMm) && Near(secondMm, FirstMm);

    private static bool Near(double actual, double expected) =>
        Math.Abs(actual - expected) <= ToleranceMm + 1e-9;
}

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
    private static readonly double MaximumCommonAxisDifference = 2 * Math.Sin(Math.PI / 720);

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
        var diameterPair = options.DiameterPair;
        if (diameterPair is not null && (!double.IsFinite(diameterPair.FirstMm) || diameterPair.FirstMm <= 0
            || !double.IsFinite(diameterPair.SecondMm) || diameterPair.SecondMm <= 0))
            throw new ArgumentOutOfRangeException(nameof(options), "Hai đường kính phải là số lớn hơn 0.");

        var geometry = new Dictionary<int, HoleGeometry>(holes.Count);
        var plateIndexes = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var hole in holes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var axisLength = hole.Axis.Length;
            if (!hole.Center.IsFinite || !double.IsFinite(axisLength) || axisLength <= 0
                || !double.IsFinite(hole.DiameterMm) || hole.DiameterMm <= 0
                || string.IsNullOrEmpty(hole.PlateId))
                throw new ArgumentException($"Hình học lỗ {hole.Id} không hợp lệ.", nameof(holes));
            var plateIndex = -1;
            if ((diameterPair is null || diameterPair.Includes(hole.DiameterMm))
                && !plateIndexes.TryGetValue(hole.PlateId, out plateIndex))
            {
                plateIndex = plateIndexes.Count;
                plateIndexes.Add(hole.PlateId, plateIndex);
            }
            if (!geometry.TryAdd(hole.Id, new HoleGeometry(hole, hole.Axis * (1 / axisLength), plateIndex)))
                throw new ArgumentException($"Mã lỗ {hole.Id} bị trùng.", nameof(holes));
        }

        var matches = plateIndexes.Count > 1 ? FindMatches(geometry, options, cancellationToken) : [];
        var adjacency = new Dictionary<int, List<Match>>();
        foreach (var match in matches)
        {
            cancellationToken.ThrowIfCancellationRequested();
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
            if (!adjacency.TryGetValue(id, out var incident))
            {
                if (diameterPair is null)
                    rows.Add(new HoleMatchRow(geometry[id].Hole, null, null, null, HoleMatchStatus.Unmatched, null));
                continue;
            }

            // Most connected components are one bolt between two plates. No graph allocation is needed.
            if (incident.Count == 1 && !incident[0].IsAmbiguous)
            {
                var match = incident[0];
                var neighbor = match.FirstId == id ? match.SecondId : match.FirstId;
                if (adjacency[neighbor].Count == 1)
                {
                    visited.Add(neighbor);
                    var first = geometry[id];
                    var second = geometry[neighbor];
                    var reversed = (second.Hole.Center - first.Hole.Center).Dot(first.UnitAxis) < 0;
                    InspectionHole[] layers = reversed ? [second.Hole, first.Hole] : [first.Hole, second.Hole];
                    var status = Classify(match.OffsetMm, options.ToleranceMm);
                    var position = new BoltPosition(positions.Count + 1, layers, status) { MaxOffsetMm = match.OffsetMm };
                    positions.Add(position);
                    rows.Add(ToRow(geometry, match, status, position.Id));
                    continue;
                }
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
            {
                cancellationToken.ThrowIfCancellationRequested();
                rows.Add(ToRow(geometry, match, HoleMatchStatus.Ambiguous, null));
            }
        }

        return new HoleInspectionResult(rows, positions);
    }

    private static List<Match> FindMatches(
        Dictionary<int, HoleGeometry> holes, HoleInspectionOptions options, CancellationToken cancellationToken)
    {
        // A qualifying pair lies inside this radius regardless of its hole-axis orientation.
        var maxOffset = options.SearchMm + EpsilonMm;
        var maxAxial = options.AxialLimitMm + EpsilonMm;
        var cellWidth = Math.Max(1, double.Hypot(maxOffset, maxAxial));
        // At most 1° separates the axes. The common axis is at most 0.5° from either.
        var coordinateMargin = maxOffset + maxAxial * MaximumCommonAxisDifference;
        var grid = new Dictionary<(long X, long Y, long Z), List<HoleGeometry>>();
        var choices = new Dictionary<(int Id, int OtherPlate), BestChoice>();
        var diameterPair = options.DiameterPair;
        var inspected = 0;
        foreach (var second in holes.Values)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (second.PlateIndex < 0)
                continue;
            var center = second.Hole.Center;
            var (x, y, z) = CellOf(center, cellWidth);
            var boundX = Math.Abs(second.UnitAxis.X) * maxAxial + coordinateMargin;
            var boundY = Math.Abs(second.UnitAxis.Y) * maxAxial + coordinateMargin;
            var boundZ = Math.Abs(second.UnitAxis.Z) * maxAxial + coordinateMargin;
            var (minX, maxX) = NeighborOffsets(center.X, boundX, cellWidth, x);
            var (minY, maxY) = NeighborOffsets(center.Y, boundY, cellWidth, y);
            var (minZ, maxZ) = NeighborOffsets(center.Z, boundZ, cellWidth, z);
            for (var dx = minX; dx <= maxX; dx++)
            for (var dy = minY; dy <= maxY; dy++)
            for (var dz = minZ; dz <= maxZ; dz++)
            {
                if (!grid.TryGetValue((x + dx, y + dy, z + dz), out var cell))
                    continue;
                foreach (var first in cell)
                {
                    if ((++inspected & 255) == 0)
                        cancellationToken.ThrowIfCancellationRequested();
                    if (first.PlateIndex == second.PlateIndex
                        || Math.Abs(first.Hole.Center.X - center.X) > boundX
                        || Math.Abs(first.Hole.Center.Y - center.Y) > boundY
                        || Math.Abs(first.Hole.Center.Z - center.Z) > boundZ
                        || diameterPair is not null && !diameterPair.Matches(first.Hole.DiameterMm, second.Hole.DiameterMm)
                        || !TryMeasure(first, second, out var offset, out var axial)
                        || offset > maxOffset || axial > maxAxial)
                        continue;
                    var pair = Pair.Of(first.Hole.Id, second.Hole.Id);
                    var match = new Match(pair.First, pair.Second, offset, axial, IsAmbiguous: false);
                    AddChoice(choices, (first.Hole.Id, second.PlateIndex), match);
                    AddChoice(choices, (second.Hole.Id, first.PlateIndex), match);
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
                if ((++inspected & 255) == 0)
                    cancellationToken.ThrowIfCancellationRequested();
                if (candidate.FirstId != key.Id)
                    continue;
                var firstPlate = holes[candidate.FirstId].PlateIndex;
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

    private static (int Lower, int Upper) NeighborOffsets(double center, double bound, double width, long cell) =>
        (Math.Floor((center - bound) / width) < cell ? -1 : 0,
         Math.Floor((center + bound) / width) > cell ? 1 : 0);

    private static void AddChoice(Dictionary<(int Id, int OtherPlate), BestChoice> choices,
        (int Id, int OtherPlate) key, Match match)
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
        if (layers.Select(layer => layer.PlateIndex).Distinct().Count() != layers.Length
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

    private readonly record struct HoleGeometry(InspectionHole Hole, HolePoint UnitAxis, int PlateIndex);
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
