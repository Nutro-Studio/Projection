using System;
using System.Collections.Generic;
using Core.Board;

namespace Core.Setup
{
    public readonly struct MapPoint
    {
        public float X { get; }
        public float Y { get; }

        public MapPoint(float x, float y)
        {
            X = x;
            Y = y;
        }
    }

    public sealed class GeneratedMap
    {
        public ProvinceSeed[] Seeds { get; }
        public IReadOnlyList<MapPoint> Positions { get; }
        public IReadOnlyList<int> EdgeProvinceIds { get; }

        public GeneratedMap(
            ProvinceSeed[] seeds,
            IReadOnlyList<MapPoint> positions,
            IReadOnlyList<int> edgeProvinceIds)
        {
            Seeds = seeds;
            Positions = positions;
            EdgeProvinceIds = edgeProvinceIds;
        }
    }

    /// <summary>
    /// Generates a connected, planar 21-province graph with 3-4 connections per node
    /// and non-overlapping 2D positions.
    /// </summary>
    public static class RandomMapGenerator
    {
        public const int ProvinceCount = 21;
        public const float WorldScale = 2.5f;
        private const int MinDegree = 3;
        private const int MaxDegree = 4;
        public const float MinNodeDistance = 6.2f * WorldScale;
        public const float IdealSpacing = 8.4f * WorldScale;
        public const float MaxEdgeLength = 13.0f * WorldScale;
        public const float MinEdgeNodeClearance = 3.0f * WorldScale;
        private const int MaxAttempts = 512;

        public static GeneratedMap Generate21(Random rng = null)
        {
            var random = rng ?? new Random();

            for (int attempt = 0; attempt < MaxAttempts; attempt++)
            {
                var points = GenerateSpacedPoints(ProvinceCount, random);
                var edges = ComputeDelaunayEdges(points);
                var adj = BuildAdjacency(ProvinceCount, edges);

                PruneBadEdges(adj, points);

                if (!HasMinDegree(adj, MinDegree) || !IsConnected(adj))
                {
                    continue;
                }

                if (!PruneToDegreeRange(adj, points, random))
                {
                    continue;
                }

                if (!HasValidEdgeGeometry(adj, points))
                {
                    continue;
                }

                var edgeNodes = ComputeOuterFaceVertices(adj, points);
                if (edgeNodes.Count < 4)
                {
                    continue;
                }

                var seeds = new ProvinceSeed[ProvinceCount];
                for (int i = 0; i < ProvinceCount; i++)
                {
                    adj[i].Sort();
                    seeds[i] = new ProvinceSeed(
                        id: i,
                        name: string.Empty,
                        hasFort: false,
                        neighbours: adj[i].ToArray(),
                        ownerId: ProvinceState.NeutralOwner,
                        regularUnits: 0);
                }

                return new GeneratedMap(seeds, points, edgeNodes);
            }

            throw new InvalidOperationException("Failed to generate a valid 21-province planar map.");
        }

        private static MapPoint[] GenerateSpacedPoints(int count, Random rng)
        {
            const float goldenAngle = 2.39996323f;
            const float radiusX = 16.5f * WorldScale;
            const float radiusY = 12.2f * WorldScale;

            float baseRotation = (float)(rng.NextDouble() * Math.PI * 2.0);
            var indices = new int[count];
            for (int i = 0; i < count; i++) indices[i] = i;
            Shuffle(indices, rng);

            var points = new MapPoint[count];
            for (int i = 0; i < count; i++)
            {
                int slot = indices[i];
                float rNorm = MathF.Sqrt((slot + 0.5f) / count);
                float angle = baseRotation + slot * goldenAngle + ((float)rng.NextDouble() - 0.5f) * 0.45f;
                float radialJitter = 0.85f + (float)rng.NextDouble() * 0.30f;

                float x = MathF.Cos(angle) * rNorm * radiusX * radialJitter;
                float y = MathF.Sin(angle) * rNorm * radiusY * radialJitter;
                points[i] = new MapPoint(x, y);
            }

            RelaxEvenSpacing(points, IdealSpacing, MinNodeDistance);
            CenterPoints(points);
            return points;
        }

        private static void RelaxEvenSpacing(MapPoint[] points, float idealSpacing, float minDistance)
        {
            var dispX = new float[points.Length];
            var dispY = new float[points.Length];

            for (int iter = 0; iter < 60; iter++)
            {
                Array.Clear(dispX, 0, points.Length);
                Array.Clear(dispY, 0, points.Length);

                for (int i = 0; i < points.Length; i++)
                {
                    for (int j = i + 1; j < points.Length; j++)
                    {
                        float dx = points[i].X - points[j].X;
                        float dy = points[i].Y - points[j].Y;
                        float dist = MathF.Sqrt(dx * dx + dy * dy);
                        if (dist >= idealSpacing) continue;

                        float nx = dist > 0.0001f ? dx / dist : 1f;
                        float ny = dist > 0.0001f ? dy / dist : 0f;
                        float push = (idealSpacing - dist) * 0.28f;

                        dispX[i] += nx * push;
                        dispY[i] += ny * push;
                        dispX[j] -= nx * push;
                        dispY[j] -= ny * push;
                    }

                    // Gentle elliptical pull toward origin to keep a cohesive round-ish continent
                    dispX[i] -= points[i].X * 0.03f;
                    dispY[i] -= points[i].Y * 0.045f;
                }

                for (int i = 0; i < points.Length; i++)
                {
                    points[i] = new MapPoint(points[i].X + dispX[i], points[i].Y + dispY[i]);
                }
            }

            SeparateOverlappingPoints(points, minDistance);
        }

        private static void SeparateOverlappingPoints(MapPoint[] points, float minDistance)
        {
            for (int pass = 0; pass < 40; pass++)
            {
                bool moved = false;
                for (int i = 0; i < points.Length; i++)
                {
                    for (int j = i + 1; j < points.Length; j++)
                    {
                        float dx = points[i].X - points[j].X;
                        float dy = points[i].Y - points[j].Y;
                        float dist = MathF.Sqrt(dx * dx + dy * dy);
                        if (dist >= minDistance) continue;

                        float nx = dist > 0.0001f ? dx / dist : 1f;
                        float ny = dist > 0.0001f ? dy / dist : 0f;
                        float push = (minDistance - dist) * 0.5f;

                        points[i] = new MapPoint(points[i].X + nx * push, points[i].Y + ny * push);
                        points[j] = new MapPoint(points[j].X - nx * push, points[j].Y - ny * push);
                        moved = true;
                    }
                }

                if (!moved) break;
            }
        }

        private static void CenterPoints(MapPoint[] points)
        {
            float sumX = 0f;
            float sumY = 0f;
            for (int i = 0; i < points.Length; i++)
            {
                sumX += points[i].X;
                sumY += points[i].Y;
            }

            float cx = sumX / points.Length;
            float cy = sumY / points.Length;
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = new MapPoint(points[i].X - cx, points[i].Y - cy);
            }
        }

        private readonly struct Triangle
        {
            public readonly int A;
            public readonly int B;
            public readonly int C;

            public Triangle(int a, int b, int c)
            {
                A = a;
                B = b;
                C = c;
            }
        }

        private readonly struct Edge : IEquatable<Edge>
        {
            public readonly int U;
            public readonly int V;

            public Edge(int u, int v)
            {
                if (u < v)
                {
                    U = u;
                    V = v;
                }
                else
                {
                    U = v;
                    V = u;
                }
            }

            public bool Equals(Edge other) => U == other.U && V == other.V;
            public override bool Equals(object obj) => obj is Edge other && Equals(other);
            public override int GetHashCode() => (U * 397) ^ V;
        }

        /// <summary>
        /// Bowyer-Watson Delaunay triangulation guaranteeing a planar edge set.
        /// </summary>
        private static List<Edge> ComputeDelaunayEdges(MapPoint[] points)
        {
            int n = points.Length;
            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                if (points[i].X < minX) minX = points[i].X;
                if (points[i].Y < minY) minY = points[i].Y;
                if (points[i].X > maxX) maxX = points[i].X;
                if (points[i].Y > maxY) maxY = points[i].Y;
            }

            float dx = maxX - minX;
            float dy = maxY - minY;
            float deltaMax = MathF.Max(dx, dy);
            float midX = (minX + maxX) * 0.5f;
            float midY = (minY + maxY) * 0.5f;

            var allPoints = new MapPoint[n + 3];
            Array.Copy(points, allPoints, n);
            allPoints[n] = new MapPoint(midX - 20f * deltaMax, midY - deltaMax);
            allPoints[n + 1] = new MapPoint(midX, midY + 20f * deltaMax);
            allPoints[n + 2] = new MapPoint(midX + 20f * deltaMax, midY - deltaMax);

            var triangles = new List<Triangle> { new(n, n + 1, n + 2) };

            for (int p = 0; p < n; p++)
            {
                var badTriangles = new List<Triangle>();
                for (int t = 0; t < triangles.Count; t++)
                {
                    var tri = triangles[t];
                    if (IsInCircumcircle(allPoints[p], allPoints[tri.A], allPoints[tri.B], allPoints[tri.C]))
                    {
                        badTriangles.Add(tri);
                    }
                }

                var edgeCounts = new Dictionary<Edge, int>();
                for (int b = 0; b < badTriangles.Count; b++)
                {
                    var tri = badTriangles[b];
                    IncrementEdge(edgeCounts, new Edge(tri.A, tri.B));
                    IncrementEdge(edgeCounts, new Edge(tri.B, tri.C));
                    IncrementEdge(edgeCounts, new Edge(tri.C, tri.A));
                    triangles.Remove(tri);
                }

                foreach (var kvp in edgeCounts)
                {
                    if (kvp.Value == 1)
                    {
                        triangles.Add(new Triangle(kvp.Key.U, kvp.Key.V, p));
                    }
                }
            }

            var edgeSet = new HashSet<Edge>();
            for (int t = 0; t < triangles.Count; t++)
            {
                var tri = triangles[t];
                if (tri.A >= n || tri.B >= n || tri.C >= n) continue;

                edgeSet.Add(new Edge(tri.A, tri.B));
                edgeSet.Add(new Edge(tri.B, tri.C));
                edgeSet.Add(new Edge(tri.C, tri.A));
            }

            return new List<Edge>(edgeSet);
        }

        private static void IncrementEdge(Dictionary<Edge, int> counts, Edge e)
        {
            counts[e] = counts.TryGetValue(e, out int c) ? c + 1 : 1;
        }

        private static bool IsInCircumcircle(MapPoint p, MapPoint a, MapPoint b, MapPoint c)
        {
            float ax = a.X - p.X;
            float ay = a.Y - p.Y;
            float bx = b.X - p.X;
            float by = b.Y - p.Y;
            float cx = c.X - p.X;
            float cy = c.Y - p.Y;

            double det = (ax * ax + ay * ay) * (bx * cy - cx * by)
                       - (bx * bx + by * by) * (ax * cy - cx * ay)
                       + (cx * cx + cy * cy) * (ax * by - bx * ay);

            double orient = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
            return orient > 0 ? det > 1e-6 : det < -1e-6;
        }

        private static List<int>[] BuildAdjacency(int count, List<Edge> edges)
        {
            var adj = new List<int>[count];
            for (int i = 0; i < count; i++) adj[i] = new List<int>();
            for (int i = 0; i < edges.Count; i++)
            {
                adj[edges[i].U].Add(edges[i].V);
                adj[edges[i].V].Add(edges[i].U);
            }

            return adj;
        }

        private static bool PruneToDegreeRange(List<int>[] adj, MapPoint[] points, Random rng)
        {
            while (true)
            {
                int overNode = -1;
                int highestDegree = MaxDegree;
                for (int i = 0; i < adj.Length; i++)
                {
                    if (adj[i].Count > highestDegree)
                    {
                        highestDegree = adj[i].Count;
                        overNode = i;
                    }
                }

                if (overNode < 0) break;

                var candidates = new List<(int Neighbor, float Score)>();
                var neighbors = adj[overNode];
                for (int i = 0; i < neighbors.Count; i++)
                {
                    int nb = neighbors[i];
                    if (adj[nb].Count <= MinDegree) continue;

                    float dist = EdgeLength(points[overNode], points[nb]);
                    float clearance = MinPointToSegmentDistance(overNode, nb, points);
                    float clearancePenalty = clearance < MinEdgeNodeClearance
                        ? (MinEdgeNodeClearance - clearance) * 10000f
                        : 0f;
                    float lengthPenalty = dist > MaxEdgeLength ? (dist - MaxEdgeLength) * 2000f + 5000f : 0f;
                    float degreeBonus = adj[nb].Count > MaxDegree ? 1000f : 0f;
                    float jitter = (float)rng.NextDouble() * 5f;
                    candidates.Add((nb, clearancePenalty + lengthPenalty + degreeBonus + dist * dist + jitter));
                }

                candidates.Sort((a, b) => b.Score.CompareTo(a.Score));

                bool removed = false;
                for (int i = 0; i < candidates.Count; i++)
                {
                    int nb = candidates[i].Neighbor;
                    adj[overNode].Remove(nb);
                    adj[nb].Remove(overNode);

                    if (IsConnected(adj))
                    {
                        removed = true;
                        break;
                    }

                    adj[overNode].Add(nb);
                    adj[nb].Add(overNode);
                }

                if (!removed) return false;
            }

            return HasMinDegree(adj, MinDegree) && IsConnected(adj);
        }

        private static void PruneBadEdges(List<int>[] adj, MapPoint[] points)
        {
            var badEdges = new List<(int U, int V, float Severity)>();
            for (int u = 0; u < adj.Length; u++)
            {
                for (int i = 0; i < adj[u].Count; i++)
                {
                    int v = adj[u][i];
                    if (u >= v) continue;

                    float dist = EdgeLength(points[u], points[v]);
                    float clearance = MinPointToSegmentDistance(u, v, points);
                    if (dist > MaxEdgeLength || clearance < MinEdgeNodeClearance)
                    {
                        float severity = (clearance < MinEdgeNodeClearance ? (MinEdgeNodeClearance - clearance) * 100f : 0f)
                                         + (dist > MaxEdgeLength ? dist - MaxEdgeLength : 0f);
                        badEdges.Add((u, v, severity));
                    }
                }
            }

            badEdges.Sort((a, b) => b.Severity.CompareTo(a.Severity));

            for (int i = 0; i < badEdges.Count; i++)
            {
                int u = badEdges[i].U;
                int v = badEdges[i].V;
                if (adj[u].Count <= MinDegree || adj[v].Count <= MinDegree) continue;

                adj[u].Remove(v);
                adj[v].Remove(u);
                if (!IsConnected(adj))
                {
                    adj[u].Add(v);
                    adj[v].Add(u);
                }
            }
        }

        private static bool HasValidEdgeGeometry(List<int>[] adj, MapPoint[] points)
        {
            for (int u = 0; u < adj.Length; u++)
            {
                var neighbors = adj[u];
                for (int i = 0; i < neighbors.Count; i++)
                {
                    int v = neighbors[i];
                    if (u >= v) continue;

                    if (EdgeLength(points[u], points[v]) > MaxEdgeLength) return false;
                    if (MinPointToSegmentDistance(u, v, points) < MinEdgeNodeClearance) return false;
                }
            }

            return true;
        }

        private static float EdgeLength(MapPoint a, MapPoint b)
        {
            float dx = a.X - b.X;
            float dy = a.Y - b.Y;
            return MathF.Sqrt(dx * dx + dy * dy);
        }

        private static float MinPointToSegmentDistance(int u, int v, MapPoint[] points)
        {
            var a = points[u];
            var b = points[v];
            float abX = b.X - a.X;
            float abY = b.Y - a.Y;
            float abLenSq = abX * abX + abY * abY;
            float minDist = float.MaxValue;

            for (int w = 0; w < points.Length; w++)
            {
                if (w == u || w == v) continue;

                var p = points[w];
                float t = abLenSq > 1e-6f
                    ? Math.Clamp(((p.X - a.X) * abX + (p.Y - a.Y) * abY) / abLenSq, 0f, 1f)
                    : 0f;
                float projX = a.X + t * abX;
                float projY = a.Y + t * abY;
                float dx = p.X - projX;
                float dy = p.Y - projY;
                float dist = MathF.Sqrt(dx * dx + dy * dy);
                if (dist < minDist) minDist = dist;
            }

            return minDist;
        }

        private static bool HasMinDegree(List<int>[] adj, int minDegree)
        {
            for (int i = 0; i < adj.Length; i++)
            {
                if (adj[i].Count < minDegree) return false;
            }

            return true;
        }

        private static bool IsConnected(List<int>[] adj)
        {
            var visited = new bool[adj.Length];
            var queue = new Queue<int>();
            visited[0] = true;
            queue.Enqueue(0);
            int count = 1;

            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                var neighbors = adj[cur];
                for (int i = 0; i < neighbors.Count; i++)
                {
                    int next = neighbors[i];
                    if (visited[next]) continue;
                    visited[next] = true;
                    count++;
                    queue.Enqueue(next);
                }
            }

            return count == adj.Length;
        }

        /// <summary>
        /// Walks the unbounded outer face of the planar embedding counter-clockwise
        /// so all perimeter provinces (including concave bays) are marked as edge nodes.
        /// </summary>
        private static List<int> ComputeOuterFaceVertices(List<int>[] adj, MapPoint[] points)
        {
            int start = 0;
            for (int i = 1; i < points.Length; i++)
            {
                if (points[i].X < points[start].X
                    || (MathF.Abs(points[i].X - points[start].X) < 1e-5f && points[i].Y < points[start].Y))
                {
                    start = i;
                }
            }

            var outerNodes = new List<int>();
            var seen = new HashSet<int>();

            int curr = start;
            double backAngle = -Math.PI * 0.5; // Virtual ray straight down from leftmost-lowest vertex
            int firstNext = PickNextOuterNeighbor(curr, backAngle, adj, points);
            if (firstNext < 0) return outerNodes;

            outerNodes.Add(start);
            seen.Add(start);

            int prev = start;
            curr = firstNext;
            int maxSteps = adj.Length * 4;

            for (int step = 0; step < maxSteps; step++)
            {
                if (curr == start && prev != start) break;
                if (seen.Add(curr)) outerNodes.Add(curr);

                backAngle = Math.Atan2(points[prev].Y - points[curr].Y, points[prev].X - points[curr].X);
                int next = PickNextOuterNeighbor(curr, backAngle, adj, points);
                if (next < 0) break;

                if (curr == start && next == firstNext) break;
                prev = curr;
                curr = next;
            }

            return outerNodes;
        }

        private static int PickNextOuterNeighbor(
            int curr,
            double backAngle,
            List<int>[] adj,
            MapPoint[] points)
        {
            var neighbors = adj[curr];
            int best = -1;
            double bestDelta = double.MaxValue;
            const double twoPi = Math.PI * 2.0;

            for (int i = 0; i < neighbors.Count; i++)
            {
                int nb = neighbors[i];
                double angle = Math.Atan2(points[nb].Y - points[curr].Y, points[nb].X - points[curr].X);
                double delta = (angle - backAngle) % twoPi;
                if (delta <= 1e-7) delta += twoPi;

                if (delta < bestDelta)
                {
                    bestDelta = delta;
                    best = nb;
                }
            }

            return best;
        }

        private static void Shuffle(int[] array, Random rng)
        {
            for (int i = array.Length - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (array[i], array[j]) = (array[j], array[i]);
            }
        }
    }
}
