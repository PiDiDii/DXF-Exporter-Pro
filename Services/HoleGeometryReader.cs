using System.Diagnostics;
using System.Runtime.InteropServices;
using Inventor;
using InventorDxfExporter.Core;
using InventorPoint = Inventor.Point;

namespace InventorDxfExporter.Services;

internal sealed record HoleGeometry(InspectionHole Hole, IReadOnlyList<object> HighlightEntities);

internal sealed record HoleGeometryReadResult(IReadOnlyList<HoleGeometry> Holes, IReadOnlyList<string> Warnings);

internal static class HoleGeometryReader
{
    // Used only to reconstruct one bore from co-axial B-Rep fragments.
    private const double JoinToleranceMm = 0.001;
    private const double ParallelLimit = 0.999999;

    private sealed record Plate(ComponentOccurrence Occurrence, string Id, string Label);
    private sealed record BoreAxis(HolePoint Origin, HolePoint Direction, double? RadiusMm);
    private readonly record struct RimEdge(int Key, Edge Entity);
    private sealed record Rim(HolePoint Center, HolePoint Normal, bool Inner, RimEdge[] Edges);
    private sealed record PlanarLoops(Rim[] Round, Dictionary<int, Rim> ByEdge, bool HasNonRound);
    private sealed record Opening(Rim Rim, double Distance, double Outward);
    private sealed record Bore(HolePoint Center, HolePoint Direction, double DiameterMm, IReadOnlyList<object> Rims);

    public static HoleGeometryReadResult Read(AssemblyDocument document, bool selectedOnly, IOperationMonitor monitor)
    {
        var warnings = new List<string>();
        var progress = new ScanProgress(monitor);
        progress.SetStage(0, 0, "Assembly", "Đang xác định phạm vi", immediate: true);
        var selected = selectedOnly ? SelectedPaths(document) : null;
        var plates = new List<Plate>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var ignoredContentParts = 0;
        foreach (ComponentOccurrence occurrence in document.ComponentDefinition.Occurrences.AllLeafOccurrences[Type.Missing])
        {
            progress.Checkpoint();
            string? label = null;
            try
            {
                if (occurrence.Suppressed || occurrence.DefinitionDocumentType != DocumentTypeEnum.kPartDocumentObject)
                    continue;
                label = occurrence.Name;
                if (selected is null && occurrence.Definition is
                    PartComponentDefinition { IsContentMember: true } or SheetMetalComponentDefinition { IsContentMember: true })
                {
                    ignoredContentParts++;
                    continue;
                }
                var (id, path) = GetPath(occurrence);
                if ((selected is null || selected.Contains(id)) && seen.Add(id))
                {
                    plates.Add(new Plate(occurrence, id, path));
                    if (selected is not null && plates.Count == selected.Count)
                        break;
                }
            }
            catch (COMException ex)
            {
                if (selected is null)
                    warnings.Add($"{label ?? "Chi tiết trong Assembly"}: không xác định được chi tiết trong phạm vi quét ({ex.Message}).");
            }
        }

        if (selected is not null && plates.Count != selected.Count)
            throw new InvalidOperationException("Không xác định được tất cả tấm đã chọn trong ngữ cảnh Assembly đang mở.");
        if (ignoredContentParts > 0)
            warnings.Add($"Quét toàn Assembly: đã bỏ qua {ignoredContentParts} chi tiết Content Center.");

        var scale = document.UnitsOfMeasure.ConvertUnits(1, UnitsTypeEnum.kDatabaseLengthUnits, UnitsTypeEnum.kMillimeterLengthUnits);
        var holes = new List<HoleGeometry>();
        for (var index = 0; index < plates.Count; index++)
        {
            var plate = plates[index];
            progress.SetStage(index, plates.Count, plate.Label, "Đang đọc hình học lỗ xuyên");
            try
            {
                var nonSolid = 0;
                foreach (SurfaceBody body in plate.Occurrence.SurfaceBodies)
                {
                    progress.Checkpoint();
                    try
                    {
                        if (!body.IsSolid)
                        {
                            nonSolid++;
                            continue;
                        }

                        var reader = new BodyReader(scale, progress);
                        var bores = reader.Read(body);
                        foreach (var bore in bores)
                        {
                            var hole = new InspectionHole(holes.Count + 1, plate.Id, plate.Label,
                                bore.Center, bore.Direction, bore.DiameterMm);
                            holes.Add(new HoleGeometry(hole, bore.Rims));
                        }
                        if (reader.Skipped != 0)
                            warnings.Add($"{plate.Label}: {reader.Skipped} mục hình học chưa xác nhận là lỗ tròn xuyên (lỗ mù, miệng hoặc vách không hỗ trợ).");
                    }
                    catch (COMException ex)
                    {
                        warnings.Add($"{plate.Label}: không đọc được một khối hình học ({ex.Message}).");
                    }
                }
                if (nonSolid != 0)
                    warnings.Add($"{plate.Label}: bỏ qua {nonSolid} khối mặt không phải khối đặc.");
            }
            catch (COMException ex)
            {
                warnings.Add($"{plate.Label}: không đọc hết hình học chi tiết ({ex.Message}).");
            }
        }
        progress.SetStage(plates.Count, plates.Count, string.Empty, "Đã đọc hình học lỗ", immediate: true);
        return new HoleGeometryReadResult(holes, warnings);
    }

    private static HashSet<string> SelectedPaths(AssemblyDocument document)
    {
        var paths = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in document.SelectSet)
        {
            if (item is not ComponentOccurrence occurrence || occurrence.Suppressed
                || occurrence.DefinitionDocumentType != DocumentTypeEnum.kPartDocumentObject)
                throw new InvalidOperationException("Hãy chọn trực tiếp 2 hoặc 3 chi tiết Part trong Assembly.");
            paths.Add(GetPath(occurrence).Id);
        }
        if (paths.Count is not (2 or 3))
            throw new InvalidOperationException("Hãy chọn 2 hoặc 3 tấm khác nhau trong Assembly.");
        return paths;
    }

    private static (string Id, string Label) GetPath(ComponentOccurrence occurrence)
    {
        var names = occurrence.OccurrencePath.Cast<ComponentOccurrence>().Select(item => item.Name).ToArray();
        if (names.Length == 0)
            names = [occurrence.Name];
        return (string.Concat(names.Select(name => $"{name.Length}:{name}")), string.Join(" › ", names));
    }

    private sealed class ScanProgress(IOperationMonitor monitor)
    {
        private static readonly TimeSpan ReportInterval = TimeSpan.FromMilliseconds(80);
        private readonly CancellationToken _cancellation = monitor.CancellationToken;
        private OperationProgress _current = new(0, 0, string.Empty, string.Empty);
        private long _lastReport;

        public void SetStage(int completed, int total, string item, string stage, bool immediate = false)
        {
            _current = new OperationProgress(completed, total, item, stage);
            Checkpoint(immediate);
        }

        public void Checkpoint(bool immediate = false)
        {
            _cancellation.ThrowIfCancellationRequested();
            if (!immediate && Stopwatch.GetElapsedTime(_lastReport) < ReportInterval)
                return;

            monitor.Report(_current);
            _lastReport = Stopwatch.GetTimestamp();
            _cancellation.ThrowIfCancellationRequested();
        }
    }

    private sealed class BodyReader(double scale, ScanProgress progress)
    {
        // Transient keys identify topology only within this body and the unchanged document state.
        private readonly Dictionary<int, BoreAxis?> _axes = [];
        private readonly Dictionary<int, PlanarLoops> _loops = [];
        private readonly Dictionary<int, HolePoint> _planarNormals = [];
        private readonly HashSet<int> _visitedWalls = [];
        private readonly HashSet<int> _handledRims = [];
        private readonly HashSet<int> _holesOnPlanarFaces = [];

        public int Skipped { get; private set; }

        public IReadOnlyList<Bore> Read(SurfaceBody body)
        {
            var bores = new List<Bore>();
            foreach (Face face in body.Faces)
            {
                progress.Checkpoint();
                var type = face.SurfaceType;
                if (type == SurfaceTypeEnum.kPlaneSurface)
                {
                    GetRoundLoops(face, face.TransientKey);
                    continue;
                }
                if (type != SurfaceTypeEnum.kCylinderSurface)
                    continue;
                var key = face.TransientKey;
                if (_visitedWalls.Contains(key) || ReadAxis(face, key) is not { } axis)
                    continue;

                var bore = FollowBore(face, key, axis);
                if (bore is not null)
                    bores.Add(bore);
                else
                    Skipped++;
            }
            // Count unsupported openings unless the component already describes them as partial.
            Skipped += _holesOnPlanarFaces.Count(key => !_handledRims.Contains(key));
            return bores;
        }

        private Bore? FollowBore(Face first, int firstKey, BoreAxis reference)
        {
            var queue = new Queue<(Face Face, BoreAxis Axis)>();
            queue.Enqueue((first, reference));
            _visitedWalls.Add(firstKey);
            var minRadius = reference.RadiusMm!.Value;
            var openings = new List<Opening>();
            var examinedPlanarEdges = new HashSet<int>();
            while (queue.TryDequeue(out var wall))
            {
                progress.Checkpoint();
                if (wall.Axis.RadiusMm is { } radius)
                    minRadius = Math.Min(radius, minRadius);

                foreach (Edge edge in wall.Face.Edges)
                {
                    progress.Checkpoint();
                    int? edgeKey = null;
                    foreach (Face neighbor in edge.Faces)
                    {
                        var type = neighbor.SurfaceType;
                        if (VisitWall(neighbor, type, reference, queue) || type != SurfaceTypeEnum.kPlaneSurface)
                            continue;
                        edgeKey ??= edge.TransientKey;
                        if (!examinedPlanarEdges.Add(edgeKey.Value))
                            continue;

                        var planeKey = neighbor.TransientKey;
                        var plane = GetRoundLoops(neighbor, planeKey);
                        if (!plane.ByEdge.TryGetValue(edgeKey.Value, out var rim) || !SameLine(reference, rim.Center, rim.Normal))
                            continue;

                        // An annular shoulder connects the two diameters of a stepped bore.
                        var loops = plane.Round;
                        if (loops.Length == 2 && !plane.HasNonRound
                            && loops[0].Inner != loops[1].Inner && loops.All(loop => SameLine(reference, loop.Center, loop.Normal))
                            && VisitOtherSide(ReferenceEquals(loops[0], rim) ? loops[1] : loops[0], reference, queue))
                        {
                            _handledRims.Add((loops[0].Inner ? loops[0] : loops[1]).Edges[0].Key);
                            continue;
                        }
                        if (!rim.Inner)
                            continue;

                        if (!_planarNormals.TryGetValue(planeKey, out var faceNormal))
                            _planarNormals[planeKey] = faceNormal = ReadNormal(neighbor, neighbor.PointOnFace);
                        var direction = faceNormal.Dot(reference.Direction);
                        if (Math.Abs(direction) >= ParallelLimit)
                        {
                            _handledRims.Add(rim.Edges[0].Key);
                            foreach (var rimEdge in rim.Edges)
                                examinedPlanarEdges.Add(rimEdge.Key);
                            openings.Add(new Opening(rim, (rim.Center - reference.Origin).Dot(reference.Direction), direction));
                        }
                    }
                }
            }

            var ordered = openings.OrderBy(opening => opening.Distance).ToArray();
            if (ordered.Length == 0)
                return null;
            var start = ordered[0];
            var end = ordered[^1];
            var span = end.Distance - start.Distance;
            if (span <= JoinToleranceMm || ordered.Any(opening => opening.Outward < 0
                    ? opening.Distance - start.Distance > JoinToleranceMm
                    : end.Distance - opening.Distance > JoinToleranceMm)
                || start.Outward >= 0 || end.Outward <= 0)
                return null;

            var center = reference.Origin + reference.Direction * (start.Distance + span / 2);
            var edges = ordered.SelectMany(opening => opening.Rim.Edges)
                .DistinctBy(edge => edge.Key).Select(edge => (object)edge.Entity).ToArray();
            return new Bore(center, reference.Direction, minRadius * 2, edges);
        }

        private bool VisitOtherSide(Rim rim, BoreAxis reference, Queue<(Face Face, BoreAxis Axis)> queue)
        {
            var visited = false;
            foreach (var edge in rim.Edges)
            foreach (Face face in edge.Entity.Faces)
                visited |= VisitWall(face, face.SurfaceType, reference, queue);
            return visited;
        }

        private bool VisitWall(Face face, SurfaceTypeEnum type, BoreAxis reference, Queue<(Face Face, BoreAxis Axis)> queue)
        {
            if (type is not (SurfaceTypeEnum.kCylinderSurface or SurfaceTypeEnum.kConeSurface))
                return false;
            var key = face.TransientKey;
            if (ReadAxis(face, key) is not { } next || !SameLine(reference, next.Origin, next.Direction))
                return false;
            if (_visitedWalls.Add(key))
                queue.Enqueue((face, next));
            return true;
        }

        private BoreAxis? ReadAxis(Face face, int key)
        {
            if (_axes.TryGetValue(key, out var axis))
                return axis;
            axis = face.Geometry switch
            {
                Cylinder cylinder => new BoreAxis(ToMm(cylinder.BasePoint, scale), ToPoint(cylinder.AxisVector), cylinder.Radius * scale),
                Cone cone => new BoreAxis(ToMm(cone.BasePoint, scale), ToPoint(cone.AxisVector), null),
                _ => null
            };
            if (axis is not null)
            {
                // On a void wall the face normal has a component toward the axis.
                var point = face.PointOnFace;
                var delta = ToMm(point, scale) - axis.Origin;
                var radial = delta - axis.Direction * delta.Dot(axis.Direction);
                if (!radial.IsFinite || radial.Dot(ReadNormal(face, point)) >= -JoinToleranceMm)
                    axis = null;
            }
            _axes[key] = axis;
            return axis;
        }

        private PlanarLoops GetRoundLoops(Face face, int key)
        {
            if (_loops.TryGetValue(key, out var cached))
                return cached;
            var loops = new List<Rim>();
            var byEdge = new Dictionary<int, Rim>();
            var hasNonRound = false;
            foreach (EdgeLoop loop in face.EdgeLoops)
            {
                progress.Checkpoint();
                var inner = !loop.IsOuterEdgeLoop;
                (HolePoint Center, HolePoint Normal, double Radius)? first = null;
                var edges = new List<RimEdge>();
                var round = true;
                foreach (Edge edge in loop.Edges)
                {
                    progress.Checkpoint();
                    var circle = ReadCircle(edge);
                    if (circle is not { } arc || first is { } reference
                        && ((reference.Center - arc.Center).Length > JoinToleranceMm
                            || Math.Abs(reference.Radius - arc.Radius) > JoinToleranceMm
                            || Math.Abs(reference.Normal.Dot(arc.Normal)) < ParallelLimit))
                    {
                        round = false;
                        break;
                    }

                    first ??= arc;
                    edges.Add(new RimEdge(edge.TransientKey, edge));
                }
                if (!round)
                {
                    hasNonRound = true;
                    Skipped += inner ? 1 : 0;
                    continue;
                }
                if (first is not { } firstCircle)
                    continue;

                if (inner)
                    _holesOnPlanarFaces.Add(edges[0].Key);
                var rim = new Rim(firstCircle.Center, firstCircle.Normal, inner, edges.ToArray());
                loops.Add(rim);
                foreach (var edge in rim.Edges)
                    byEdge.TryAdd(edge.Key, rim);
            }
            return _loops[key] = new PlanarLoops(loops.ToArray(), byEdge, hasNonRound);
        }

        private (HolePoint Center, HolePoint Normal, double Radius)? ReadCircle(Edge edge)
        {
            if (edge.GeometryType is not (CurveTypeEnum.kCircleCurve or CurveTypeEnum.kCircularArcCurve))
                return null;
            return edge.Geometry switch
            {
                Circle circle => (ToMm(circle.Center, scale), ToPoint(circle.Normal), circle.Radius * scale),
                Arc3d arc => (ToMm(arc.Center, scale), ToPoint(arc.Normal), arc.Radius * scale),
                _ => null
            };
        }
    }

    private static HolePoint ReadNormal(Face face, InventorPoint point)
    {
        double[] coordinates = [point.X, point.Y, point.Z];
        var normal = new double[3];
        face.Evaluator.GetNormalAtPoint(ref coordinates, ref normal);
        if (normal.Length < 3 || !double.IsFinite(normal[0]) || !double.IsFinite(normal[1]) || !double.IsFinite(normal[2]))
            return new HolePoint(0, 0, 0);
        return new HolePoint(normal[0], normal[1], normal[2]);
    }

    private static bool SameLine(BoreAxis axis, HolePoint origin, HolePoint direction)
    {
        var delta = origin - axis.Origin;
        var radial = delta - axis.Direction * delta.Dot(axis.Direction);
        return Math.Abs(axis.Direction.Dot(direction)) >= ParallelLimit
            && radial.Dot(radial) <= JoinToleranceMm * JoinToleranceMm;
    }

    private static HolePoint ToMm(InventorPoint point, double scale) => new(point.X * scale, point.Y * scale, point.Z * scale);
    private static HolePoint ToPoint(UnitVector vector) => new(vector.X, vector.Y, vector.Z);
}
