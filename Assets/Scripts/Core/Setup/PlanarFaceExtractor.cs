using System;
using System.Collections.Generic;

namespace Core.Setup
{
    public sealed class PlanarFacesResult
    {
        public IReadOnlyList<IReadOnlyList<int>> InteriorImpassableFaces { get; }
        public IReadOnlyList<int> OuterBoundary { get; }

        public PlanarFacesResult(
            IReadOnlyList<IReadOnlyList<int>> interiorImpassableFaces,
            IReadOnlyList<int> outerBoundary)
        {
            InteriorImpassableFaces = interiorImpassableFaces;
            OuterBoundary = outerBoundary;
        }
    }

    /// <summary>
    /// Extracts bounded interior faces with 4+ vertices (impassable regions)
    /// and the outer boundary ring from a connected planar straight-line graph.
    /// </summary>
    public static class PlanarFaceExtractor
    {
        public static PlanarFacesResult Extract(
            IReadOnlyList<ProvinceSeed> seeds,
            IReadOnlyList<MapPoint> positions)
        {
            int n = seeds.Count;
            if (n == 0 || positions.Count != n)
            {
                return new PlanarFacesResult(Array.Empty<IReadOnlyList<int>>(), Array.Empty<int>());
            }

            var sortedAdj = new List<int>[n];
            for (int u = 0; u < n; u++)
            {
                var list = new List<int>(seeds[u].Neighbours);
                var origin = positions[u];
                list.Sort((a, b) =>
                {
                    double angA = Math.Atan2(positions[a].Y - origin.Y, positions[a].X - origin.X);
                    double angB = Math.Atan2(positions[b].Y - origin.Y, positions[b].X - origin.X);
                    return angA.CompareTo(angB);
                });
                sortedAdj[u] = list;
            }

            var visited = new HashSet<(int From, int To)>();
            var interiorImpassable = new List<IReadOnlyList<int>>();
            List<int> outerBoundary = null;
            double largestOuterAbsArea = 0.0;
            int maxSteps = n * 4;

            for (int u = 0; u < n; u++)
            {
                var neighbors = sortedAdj[u];
                for (int i = 0; i < neighbors.Count; i++)
                {
                    int v = neighbors[i];
                    if (visited.Contains((u, v))) continue;

                    var cycle = new List<int>();
                    int currU = u;
                    int currV = v;

                    for (int step = 0; step < maxSteps; step++)
                    {
                        if (!visited.Add((currU, currV))) break;

                        cycle.Add(currU);
                        var adjV = sortedAdj[currV];
                        int idx = adjV.IndexOf(currU);
                        if (idx < 0 || adjV.Count == 0) break;

                        int nextW = adjV[(idx - 1 + adjV.Count) % adjV.Count];
                        currU = currV;
                        currV = nextW;

                        if (currU == u && currV == v) break;
                    }

                    if (cycle.Count < 3) continue;

                    double signedArea = ComputeSignedArea(cycle, positions);
                    if (signedArea > 1e-4)
                    {
                        if (cycle.Count >= 4)
                        {
                            interiorImpassable.Add(cycle);
                        }
                    }
                    else if (signedArea < -1e-4)
                    {
                        double absArea = -signedArea;
                        if (absArea > largestOuterAbsArea)
                        {
                            largestOuterAbsArea = absArea;
                            cycle.Reverse();
                            outerBoundary = cycle;
                        }
                    }
                }
            }

            return new PlanarFacesResult(
                interiorImpassable,
                outerBoundary ?? (IReadOnlyList<int>)Array.Empty<int>());
        }

        public static double ComputeSignedArea(IReadOnlyList<int> cycle, IReadOnlyList<MapPoint> positions)
        {
            double sum = 0.0;
            int count = cycle.Count;
            for (int i = 0; i < count; i++)
            {
                var a = positions[cycle[i]];
                var b = positions[cycle[(i + 1) % count]];
                sum += (double)a.X * b.Y - (double)b.X * a.Y;
            }

            return sum * 0.5;
        }
    }
}
