using InventorDxfExporter.Core;

internal static class HoleMatcherValidation
{
    private static readonly HoleInspectionOptions Options = new();

    public static void Run()
    {
        var exactTolerance = Inspect(Hole(2, "B", 0.05, 30, new HolePoint(0, 0, -2)), Hole(1, "A", 0, 0));
        var boundaryRow = exactTolerance.Rows.Single();
        Assert(exactTolerance.Positions.Single().Status == HoleMatchStatus.Aligned
            && boundaryRow.Status == HoleMatchStatus.Aligned && boundaryRow.First.Id == 1 && boundaryRow.Second?.Id == 2
            && Near(boundaryRow.OffsetMm, 0.05) && Near(boundaryRow.AxialMm, 30),
            "0.05 mm lateral and 30 mm axial are inclusive and reversed axis directions still pair A–B once.");

        var searchLimit = Inspect(Hole(1, "A", 0, 0), Hole(2, "B", 3, 30));
        Assert(searchLimit.Positions.Single().Status == HoleMatchStatus.Offset && Near(searchLimit.Rows.Single().OffsetMm, 3),
            "A lateral offset of 3 mm is still paired as offset.");
        AssertUnmatched(Inspect(Hole(1, "A", 0, 0), Hole(2, "B", 3.001, 0)), "Offsets above 3 mm were paired.");
        AssertUnmatched(Inspect(Hole(1, "A", 0, 0), Hole(2, "B", 0, 30.001)), "Axial distances above 30 mm were paired.");
        AssertUnmatched(Inspect(Hole(1, "A", 0, 0), Hole(2, "B", 0, 12, new HolePoint(0, 1, 0))),
            "Nonparallel holes were paired.");

        var diagonal = new HolePoint(1, 0, -1);
        var offsetThroughWall = Inspect(
            Hole(1, "A", -30, 30, diagonal), Hole(2, "B", -14, 14, diagonal));
        Assert(offsetThroughWall.Positions.Single().Status == HoleMatchStatus.Aligned
            && Near(offsetThroughWall.Rows.Single().AxialMm, Math.Sqrt(512)),
            "Axis projection must work outside the world Z direction and across negative spatial cells.");
        var halfAngle = Math.PI * 0.49 / 180;
        var atAxisLimit = HoleMatcher.Inspect(
            [Hole(1, "A", -0.1, 0), Hole(2, "B", -0.1 + 30 * Math.Sin(halfAngle), 30 * Math.Cos(halfAngle),
                new HolePoint(Math.Sin(2 * halfAngle), 0, Math.Cos(2 * halfAngle)))],
            Options with { SearchMm = 0.05 });
        Assert(atAxisLimit.Positions.Single().Status == HoleMatchStatus.Aligned
            && Near(atAxisLimit.Rows.Single().AxialMm, 30),
            "The spatial prefilter must include the shared-axis displacement for slightly angled holes across cell boundaries.");

        var triple = Inspect(Hole(3, "C", 0.08, 40), Hole(1, "A", 0, 0), Hole(2, "B", 0.04, 20));
        var triplePosition = triple.Positions.Single();
        Assert(triplePosition.Holes.Count == 3 && triplePosition.Status == HoleMatchStatus.Offset
            && Near(triplePosition.MaxOffsetMm, 0.08) && triple.Rows.Count == 2
            && triple.Rows.All(row => row.Status == HoleMatchStatus.Aligned && row.PositionId == triplePosition.Id),
            "Three layers must count as one bolt, with two adjacent rows and the outer offset considered in the position.");

        var chainedOffset = Inspect(Hole(1, "A", 0, 0), Hole(2, "B", 2, 15), Hole(3, "C", 4, 30));
        Assert(chainedOffset.Positions.Count == 0 && chainedOffset.Rows.All(row => row.Status == HoleMatchStatus.Ambiguous),
            "A transitive chain with outer offset above 3 mm must not be counted.");

        var fourLayers = Inspect(Hole(1, "A", 0, 0), Hole(2, "B", 0, 10), Hole(3, "C", 0, 20), Hole(4, "D", 0, 30));
        Assert(fourLayers.Positions.Count == 0 && fourLayers.Rows.All(row => row.Status == HoleMatchStatus.Ambiguous),
            "An unsupported four-layer position must be reported for confirmation.");

        var multipleCandidates = Inspect(Hole(1, "A", 0, 0), Hole(2, "B", -1, 10), Hole(3, "B", 1, 10));
        Assert(multipleCandidates.Positions.Count == 0 && multipleCandidates.Rows.Count == 2
            && multipleCandidates.Rows.All(row => row.Status == HoleMatchStatus.Ambiguous),
            "Equally plausible partners on a single plate must not be forced into a position.");

        var nearbyPositions = Inspect(
            Hole(1, "A", 0, 0), Hole(2, "A", 2, 0), Hole(3, "B", 0, 10), Hole(4, "B", 2, 10));
        Assert(nearbyPositions.Positions.Count == 2 && nearbyPositions.Rows.Count == 2
            && nearbyPositions.Rows.All(row => row.Status == HoleMatchStatus.Aligned),
            "Distinct nearby bolt positions must receive one-to-one matches without counting cross pairs.");

        var diameterFilter = Options with { DiameterPair = new HoleDiameterPair(6, 8) };
        InspectionHole[] mixedDiameters =
        [
            Hole(1, "A", 0, 0) with { DiameterMm = 8.01 },
            Hole(2, "B", 0, 10) with { DiameterMm = 5.99 },
            Hole(3, "A", 25, 0),
            Hole(4, "B", 25, 10),
            Hole(5, "A", 50, 0) with { DiameterMm = 9 },
            Hole(6, "B", 50, 10) with { DiameterMm = 9 },
            Hole(7, "A", 100, 0) with { DiameterMm = 8.011 },
            Hole(8, "B", 100, 10),
            Hole(9, "A", 150, 0) with { DiameterMm = 8 }
        ];
        var filtered = HoleMatcher.Inspect(mixedDiameters, diameterFilter);
        Assert(filtered.Positions.Count == 1 && filtered.Rows.Single() is { First.Id: 1, Second.Id: 2 },
            "An unordered pair filter must use both diameters, accept the inclusive ±0.01 mm and omit unmatched holes.");
        var reversed = HoleMatcher.Inspect(mixedDiameters, diameterFilter with { DiameterPair = new HoleDiameterPair(8, 6) });
        Assert(reversed.Rows.SequenceEqual(filtered.Rows), "Reversing the requested diameters must preserve matches.");
        var equal = HoleMatcher.Inspect(mixedDiameters, diameterFilter with { DiameterPair = new HoleDiameterPair(6, 6) });
        Assert(equal.Positions.Count == 1 && equal.Rows.Single() is { First.Id: 3, Second.Id: 4 },
            "Entering the same size twice must match two holes of that size.");
        var filteredTriple = HoleMatcher.Inspect(
            [Hole(1, "A", 0, 0), Hole(2, "B", 0, 20) with { DiameterMm = 8 }, Hole(3, "C", 0, 40)],
            diameterFilter);
        Assert(filteredTriple.Positions.Single().Holes.Count == 3 && filteredTriple.Rows.Count == 2,
            "A three-plate position is valid when each adjacent pair passes the diameter filter.");
        var disconnectedLayer = HoleMatcher.Inspect(
            [Hole(1, "A", 0, 0), Hole(2, "B", 0, 20), Hole(3, "C", 0, 40) with { DiameterMm = 8 }],
            diameterFilter);
        Assert(disconnectedLayer.Positions.Single().Holes.Count == 2 && disconnectedLayer.Rows.Count == 1,
            "A diameter filter must not make a third layer with an excluded interface part of a position.");
        try
        {
            HoleMatcher.Inspect([], diameterFilter with { DiameterPair = new HoleDiameterPair(0, 8) });
            throw new InvalidOperationException("A nonpositive filter diameter passed validation.");
        }
        catch (ArgumentOutOfRangeException)
        {
        }

        using var stopped = new CancellationTokenSource();
        stopped.Cancel();
        try
        {
            HoleMatcher.Inspect([], Options, stopped.Token);
            throw new InvalidOperationException("Hole inspection did not honor cancellation.");
        }
        catch (OperationCanceledException)
        {
        }

        Console.WriteLine("Hole matching validation passed.");
    }

    private static HoleInspectionResult Inspect(params InspectionHole[] holes) => HoleMatcher.Inspect(holes, Options);

    private static InspectionHole Hole(int id, string plate, double x, double z, HolePoint? axis = null) =>
        new(id, plate, plate, new HolePoint(x, 0, z), axis ?? new HolePoint(0, 0, 1), 6);

    private static bool Near(double? actual, double expected) =>
        actual is double value && Math.Abs(value - expected) < 1e-8;

    private static void AssertUnmatched(HoleInspectionResult result, string message) =>
        Assert(result.Positions.Count == 0 && result.Rows.Count == 2
            && result.Rows.All(row => row.Status == HoleMatchStatus.Unmatched && row.Second is null), message);

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
