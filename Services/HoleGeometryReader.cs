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
    private sealed record Rim(HolePoint Center, HolePoint Normal, bool Inner, Edge[] Edges);
    private sealed record Opening(Rim Rim, double Distance, double Outward);
    private sealed record Bore(HolePoint Center, HolePoint Direction, double DiameterMm, IReadOnlyList<object> Rims);

    public static HoleGeometryReadResult Read(AssemblyDocument document, bool selectedOnly, IOperationMonitor monitor)
    {
        var warnings = new List<string>();
        var selected = selectedOnly ? SelectedPaths(document) : null;
        var plates = new List<Plate>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var ignoredContentParts = 0;
        monitor.Report(new OperationProgress(0, 0, "Assembly", "Đang xác định phạm vi"));
        foreach (ComponentOccurrence occurrence in document.ComponentDefinition.Occurrences.AllLeafOccurrences[Type.Missing])
        {
            monitor.CancellationToken.ThrowIfCancellationRequested();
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
                    plates.Add(new Plate(occurrence, id, path));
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
            monitor.Report(new OperationProgress(index, plates.Count, plate.Label, "Đang đọc hình học lỗ xuyên"));
            try
            {
                var nonSolid = 0;
                foreach (SurfaceBody body in plate.Occurrence.SurfaceBodies)
                {
                    monitor.CancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        if (!body.IsSolid)
                        {
                            nonSolid++;
                            continue;
                        }

                        var reader = new BodyReader(scale, monitor.CancellationToken);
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
        monitor.Report(new OperationProgress(plates.Count, plates.Count, string.Empty, "Đã đọc hình học lỗ"));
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

    private sealed class BodyReader(double scale, CancellationToken cancellationToken)
    {
        // Transient keys identify topology only within this body and the unchanged document state.
        private readonly Dictionary<int, BoreAxis?> _axes = [];
        private readonly Dictionary<int, Rim[]> _loops = [];
        private readonly HashSet<int> _visitedWalls = [];
        private readonly HashSet<int> _nonRoundPlanes = [];
        private readonly HashSet<int> _handledRims = [];
        private readonly HashSet<int> _holesOnPlanarFaces = [];

        public int Skipped { get; private set; }

        public IReadOnlyList<Bore> Read(SurfaceBody body)
        {
            var bores = new List<Bore>();
            foreach (Face face in body.Faces)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (face.SurfaceType == SurfaceTypeEnum.kPlaneSurface)
                {
                    GetRoundLoops(face);
                    continue;
                }
                if (face.SurfaceType != SurfaceTypeEnum.kCylinderSurface || _visitedWalls.Contains(face.TransientKey)
                    || ReadAxis(face) is not { } axis)
                    continue;

                var bore = FollowBore(face, axis);
                if (bore is not null)
                    bores.Add(bore);
                else
                    Skipped++;
            }
            // Count unsupported openings unless the component already describes them as partial.
            Skipped += _holesOnPlanarFaces.Count(key => !_handledRims.Contains(key));
            return bores;
        }

        private Bore? FollowBore(Face first, BoreAxis reference)
        {
            var queue = new Queue<Face>();
            queue.Enqueue(first);
            _visitedWalls.Add(first.TransientKey);
            var minRadius = reference.RadiusMm!.Value;
            var openings = new List<Opening>();
            var examinedPlanarEdges = new HashSet<int>();
            while (queue.TryDequeue(out var wall))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (ReadAxis(wall)?.RadiusMm is { } radius)
                    minRadius = Math.Min(radius, minRadius);

                foreach (Edge edge in wall.Edges)
                foreach (Face neighbor in edge.Faces)
                {
                    if (VisitWall(neighbor, reference, queue))
                        continue;
                    if (neighbor.SurfaceType != SurfaceTypeEnum.kPlaneSurface || !examinedPlanarEdges.Add(edge.TransientKey))
                        continue;

                    var loops = GetRoundLoops(neighbor);
                    var rim = loops.FirstOrDefault(loop => loop.Edges.Any(item => item.TransientKey == edge.TransientKey));
                    if (rim is null || !SameLine(reference, rim.Center, rim.Normal))
                        continue;

                    // An annular shoulder connects the two diameters of a stepped bore.
                    if (loops.Length == 2 && !_nonRoundPlanes.Contains(neighbor.TransientKey)
                        && loops[0].Inner != loops[1].Inner && loops.All(loop => SameLine(reference, loop.Center, loop.Normal))
                        && VisitOtherSide(loops.Single(loop => !ReferenceEquals(loop, rim)), reference, queue))
                    {
                        _handledRims.Add(loops.Single(loop => loop.Inner).Edges[0].TransientKey);
                        continue;
                    }
                    if (!rim.Inner)
                        continue;

                    var faceNormal = ReadNormal(neighbor, neighbor.PointOnFace);
                    var direction = faceNormal.Dot(reference.Direction);
                    if (Math.Abs(direction) >= ParallelLimit)
                    {
                        _handledRims.Add(rim.Edges[0].TransientKey);
                        foreach (var rimEdge in rim.Edges)
                            examinedPlanarEdges.Add(rimEdge.TransientKey);
                        openings.Add(new Opening(rim, (rim.Center - reference.Origin).Dot(reference.Direction), direction));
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
                .DistinctBy(edge => edge.TransientKey).Cast<object>().ToArray();
            return new Bore(center, reference.Direction, minRadius * 2, edges);
        }

        private bool VisitOtherSide(Rim rim, BoreAxis reference, Queue<Face> queue)
        {
            var visited = false;
            foreach (var edge in rim.Edges)
            foreach (Face face in edge.Faces)
                visited |= VisitWall(face, reference, queue);
            return visited;
        }

        private bool VisitWall(Face face, BoreAxis reference, Queue<Face> queue)
        {
            if (ReadAxis(face) is not { } next || !SameLine(reference, next.Origin, next.Direction))
                return false;
            if (_visitedWalls.Add(face.TransientKey))
                queue.Enqueue(face);
            return true;
        }

        private BoreAxis? ReadAxis(Face face)
        {
            if (face.SurfaceType is not (SurfaceTypeEnum.kCylinderSurface or SurfaceTypeEnum.kConeSurface))
                return null;
            var key = face.TransientKey;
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

        private Rim[] GetRoundLoops(Face face)
        {
            var key = face.TransientKey;
            if (_loops.TryGetValue(key, out var cached))
                return cached;
            var loops = new List<Rim>();
            foreach (EdgeLoop loop in face.EdgeLoops)
            {
                var edges = loop.Edges.Cast<Edge>().ToArray();
                if (edges.Length == 0)
                    continue;

                var inner = !loop.IsOuterEdgeLoop;
                var first = ReadCircle(edges[0]);
                if (first is null || edges.Skip(1).Any(edge => ReadCircle(edge) is not { } arc
                        || (first.Value.Center - arc.Center).Length > JoinToleranceMm
                        || Math.Abs(first.Value.Radius - arc.Radius) > JoinToleranceMm
                        || Math.Abs(first.Value.Normal.Dot(arc.Normal)) < ParallelLimit))
                {
                    _nonRoundPlanes.Add(key);
                    Skipped += inner ? 1 : 0;
                    continue;
                }

                if (inner)
                    _holesOnPlanarFaces.Add(edges[0].TransientKey);
                loops.Add(new Rim(first.Value.Center, first.Value.Normal, inner, edges));
            }
            return _loops[key] = loops.ToArray();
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
