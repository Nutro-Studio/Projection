using System.Collections.Generic;
using Core.Board;
using UnityEngine;

namespace Presentation.Map
{
    public sealed class MapEdgeRenderer : MonoBehaviour
    {
        private const float RoadWidth = 0.62f;
        private const float RoadTileLengthWorld = 2.2f;
        private const float TargetSegmentLength = 0.35f;
        private const float DetailAmplitude = 0.32f;
        private const int RoadTexWidth = 256;
        private const int RoadTexHeight = 64;

        private readonly Dictionary<(int, int), Vector2[]> _roadPaths = new();
        private GameObject _roadObject;
        private Mesh _roadMesh;
        private Material _roadMaterial;
        private Texture2D _roadTexture;

        public void BuildEdges(IReadOnlyList<ProvinceState> provinces, IReadOnlyList<ProvinceView> views)
        {
            Clear();
            if (provinces == null || views == null || provinces.Count == 0) return;

            _roadTexture = BuildMedievalRoadTexture();
            _roadMaterial = new Material(Shader.Find("Sprites/Default"))
            {
                mainTexture = _roadTexture,
                color = Color.white
            };

            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();

            for (int i = 0; i < provinces.Count; i++)
            {
                var province = provinces[i];
                Vector2 start = views[province.Id].transform.position;

                for (int n = 0; n < province.Neighbours.Count; n++)
                {
                    int neighbourId = province.Neighbours[n];
                    if (province.Id >= neighbourId || neighbourId < 0 || neighbourId >= views.Count) continue;

                    Vector2 end = views[neighbourId].transform.position;
                    Vector2[] pts = AppendCurvedRoad(province.Id, neighbourId, start, end, vertices, uvs, triangles);
                    if (pts != null)
                    {
                        _roadPaths[(province.Id, neighbourId)] = pts;
                    }
                }
            }

            if (triangles.Count == 0) return;

            _roadMesh = new Mesh { name = "MedievalRoadsMesh" };
            _roadMesh.SetVertices(vertices);
            _roadMesh.SetUVs(0, uvs);
            _roadMesh.SetTriangles(triangles, 0);
            _roadMesh.RecalculateNormals();
            _roadMesh.RecalculateBounds();

            _roadObject = new GameObject("MedievalRoads");
            _roadObject.transform.SetParent(transform, false);
            _roadObject.transform.localPosition = new Vector3(0f, 0f, 0.1f);

            var mf = _roadObject.AddComponent<MeshFilter>();
            mf.sharedMesh = _roadMesh;

            var mr = _roadObject.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _roadMaterial;
            mr.sortingOrder = -1;
        }

        public bool TryGetRoadPoints(int fromProvinceId, int toProvinceId, List<Vector2> outPoints)
        {
            if (outPoints == null) return false;

            int minId = Mathf.Min(fromProvinceId, toProvinceId);
            int maxId = Mathf.Max(fromProvinceId, toProvinceId);
            if (!_roadPaths.TryGetValue((minId, maxId), out var pts) || pts == null || pts.Length == 0)
            {
                return false;
            }

            if (fromProvinceId <= toProvinceId)
            {
                for (int i = 0; i < pts.Length; i++) outPoints.Add(pts[i]);
            }
            else
            {
                for (int i = pts.Length - 1; i >= 0; i--) outPoints.Add(pts[i]);
            }

            return true;
        }

        private static Vector2[] AppendCurvedRoad(
            int idA,
            int idB,
            Vector2 start,
            Vector2 end,
            List<Vector3> outVerts,
            List<Vector2> outUvs,
            List<int> outTris)
        {
            Vector2 delta = end - start;
            float len = delta.magnitude;
            if (len < 0.05f) return null;

            Vector2 forward = delta / len;
            Vector2 perp = new(-forward.y, forward.x);

            // Macro shape: 1-2 smooth sweeping curves via a cubic Bezier
            float r1 = HashEdge(idA, idB, 17) * 2f - 1f;
            float r2 = HashEdge(idA, idB, 53) * 2f - 1f;
            float r3 = HashEdge(idA, idB, 97) * 2f - 1f;

            float maxOffset = Mathf.Min(len * 0.15f, 2.6f);
            float offset1 = r1 * maxOffset;
            float offset2 = (r2 * 0.75f + r1 * 0.25f) * maxOffset;

            Vector2 p0 = start;
            Vector2 p1 = Vector2.Lerp(start, end, 0.32f + r3 * 0.06f) + perp * offset1;
            Vector2 p2 = Vector2.Lerp(start, end, 0.68f - r3 * 0.06f) + perp * offset2;
            Vector2 p3 = end;

            int steps = Mathf.Clamp(Mathf.CeilToInt(len / TargetSegmentLength), 24, 96);
            var smoothPts = new Vector2[steps + 1];
            var pts = new Vector2[steps + 1];

            // Fine multi-octave local variety along the curve (like shoreline indentation)
            float phase1 = HashEdge(idA, idB, 131) * Mathf.PI * 2f;
            float phase2 = HashEdge(idA, idB, 173) * Mathf.PI * 2f;
            float phase3 = HashEdge(idA, idB, 211) * Mathf.PI * 2f;

            for (int s = 0; s <= steps; s++)
            {
                float t = (float)s / steps;
                Vector2 basePt = EvalCubicBezier(p0, p1, p2, p3, t);
                smoothPts[s] = basePt;

                float taper = Mathf.Sin(t * Mathf.PI);
                float d = t * len;
                float n1 = Mathf.Sin(d * 0.95f + phase1) * 0.55f;
                float n2 = Mathf.Cos(d * 2.15f + phase2) * 0.30f;
                float n3 = Mathf.Sin(d * 3.85f + phase3) * 0.15f;
                float detailOffset = (n1 + n2 + n3) * DetailAmplitude * taper;

                pts[s] = basePt + perp * detailOffset;
            }

            float halfWidth = RoadWidth * 0.5f;
            float distAlongRoad = 0f;
            int baseVert = outVerts.Count;

            for (int s = 0; s <= steps; s++)
            {
                if (s > 0)
                {
                    distAlongRoad += Vector2.Distance(pts[s - 1], pts[s]);
                }

                Vector2 tangent;
                if (s == 0) tangent = pts[1] - pts[0];
                else if (s == steps) tangent = pts[steps] - pts[steps - 1];
                else tangent = pts[s + 1] - pts[s - 1];

                float tLen = tangent.magnitude;
                Vector2 normal = tLen > 1e-5f
                    ? new Vector2(-tangent.y / tLen, tangent.x / tLen)
                    : perp;

                Vector2 left = pts[s] - normal * halfWidth;
                Vector2 right = pts[s] + normal * halfWidth;
                float u = distAlongRoad / RoadTileLengthWorld;

                outVerts.Add(new Vector3(left.x, left.y, 0f));
                outVerts.Add(new Vector3(right.x, right.y, 0f));
                outUvs.Add(new Vector2(u, 0f));
                outUvs.Add(new Vector2(u, 1f));
            }

            for (int s = 0; s < steps; s++)
            {
                int a0 = baseVert + s * 2;
                int a1 = a0 + 1;
                int b0 = a0 + 2;
                int b1 = a0 + 3;

                outTris.Add(a0);
                outTris.Add(b0);
                outTris.Add(b1);

                outTris.Add(a0);
                outTris.Add(b1);
                outTris.Add(a1);
            }

            return smoothPts;
        }

        private static Vector2 EvalCubicBezier(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
        {
            float u = 1f - t;
            float uu = u * u;
            float tt = t * t;
            return (uu * u) * p0
                 + (3f * uu * t) * p1
                 + (3f * u * tt) * p2
                 + (tt * t) * p3;
        }

        private static Texture2D BuildMedievalRoadTexture()
        {
            var tex = new Texture2D(RoadTexWidth, RoadTexHeight, TextureFormat.RGBA32, true)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear
            };

            // Pre-bake a seamless tileable medieval cobblestone & cart-track road
            const int cellsU = 24;
            const int cellsV = 6;

            var pixels = new Color32[RoadTexWidth * RoadTexHeight];
            Color mortarCol = new(0.24f, 0.19f, 0.14f, 1f);
            Color shoulderCol = new(0.46f, 0.37f, 0.27f, 1f);
            Color vergeCol = new(0.22f, 0.16f, 0.11f, 1f);
            Color stoneLight = new(0.74f, 0.68f, 0.57f, 1f);
            Color stoneMid = new(0.60f, 0.54f, 0.45f, 1f);
            Color stoneWarm = new(0.67f, 0.58f, 0.46f, 1f);

            for (int y = 0; y < RoadTexHeight; y++)
            {
                float v = (y + 0.5f) / RoadTexHeight;
                float edgeDist = Mathf.Abs(v - 0.5f) * 2f; // 0 at center, 1 at outer edge

                for (int x = 0; x < RoadTexWidth; x++)
                {
                    float u = (x + 0.5f) / RoadTexWidth;

                    // Organic wobble on road shoulders so the edges aren't ruler-straight
                    float edgeWobble = (Mathf.Sin(u * Mathf.PI * 4f) * 0.03f
                                      + Mathf.Cos(u * Mathf.PI * 10f) * 0.015f);
                    float d = edgeDist + edgeWobble;

                    // Outer soft alpha verge
                    float alpha = 1f - Mathf.SmoothStep(0.76f, 0.98f, d);
                    if (alpha <= 0.01f)
                    {
                        pixels[y * RoadTexWidth + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    // Periodic cellular cobblestone pattern in (u * cellsU, v * cellsV)
                    ComputeCobbleCell(
                        u * cellsU, v * cellsV, cellsU,
                        out float minDist, out float secondDist, out float stoneHash);

                    float borderDist = secondDist - minDist;
                    float stoneMask = Mathf.SmoothStep(0.06f, 0.18f, borderDist);

                    Color stoneCol = stoneHash < 0.33f
                        ? Color.Lerp(stoneMid, stoneLight, stoneHash * 3f)
                        : (stoneHash < 0.66f
                            ? Color.Lerp(stoneMid, stoneWarm, (stoneHash - 0.33f) * 3f)
                            : Color.Lerp(stoneWarm, stoneLight, (stoneHash - 0.66f) * 3f));

                    // Subtle surface grain per stone
                    float grain = (Hash2D(x, y, 101) - 0.5f) * 0.08f;
                    stoneCol.r = Mathf.Clamp01(stoneCol.r + grain);
                    stoneCol.g = Mathf.Clamp01(stoneCol.g + grain);
                    stoneCol.b = Mathf.Clamp01(stoneCol.b + grain);

                    Color cobbleCol = Color.Lerp(mortarCol, stoneCol, stoneMask);

                    // Dual worn cart-wheel tracks along the road
                    float track1 = Mathf.Exp(-Mathf.Pow((v - 0.34f) / 0.08f, 2f));
                    float track2 = Mathf.Exp(-Mathf.Pow((v - 0.66f) / 0.08f, 2f));
                    float rutFactor = Mathf.Clamp01(track1 + track2) * 0.22f;
                    cobbleCol = Color.Lerp(cobbleCol, mortarCol, rutFactor);

                    // Blend from cobblestone core -> dirt/gravel shoulder -> dark earth verge
                    float shoulderBlend = Mathf.SmoothStep(0.54f, 0.72f, d);
                    float vergeBlend = Mathf.SmoothStep(0.72f, 0.92f, d);

                    Color finalCol = Color.Lerp(cobbleCol, shoulderCol, shoulderBlend);
                    finalCol = Color.Lerp(finalCol, vergeCol, vergeBlend);
                    finalCol.a = alpha;

                    pixels[y * RoadTexWidth + x] = finalCol;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(true, true);
            return tex;
        }

        private static void ComputeCobbleCell(
            float px,
            float py,
            int periodU,
            out float minDist,
            out float secondDist,
            out float cellHash)
        {
            int ix = Mathf.FloorToInt(px);
            int iy = Mathf.FloorToInt(py);

            minDist = 999f;
            secondDist = 999f;
            cellHash = 0.5f;

            for (int dy = -1; dy <= 1; dy++)
            {
                int cy = iy + dy;
                for (int dx = -1; dx <= 1; dx++)
                {
                    int cx = ix + dx;
                    int wrappedX = ((cx % periodU) + periodU) % periodU;

                    float jx = 0.2f + 0.6f * Hash2D(wrappedX, cy, 11);
                    float jy = 0.2f + 0.6f * Hash2D(wrappedX, cy, 37);

                    float fx = cx + jx - px;
                    float fy = cy + jy - py;
                    float dist = Mathf.Sqrt(fx * fx + fy * fy);

                    if (dist < minDist)
                    {
                        secondDist = minDist;
                        minDist = dist;
                        cellHash = Hash2D(wrappedX, cy, 73);
                    }
                    else if (dist < secondDist)
                    {
                        secondDist = dist;
                    }
                }
            }
        }

        private static float HashEdge(int a, int b, int salt)
        {
            int minId = a < b ? a : b;
            int maxId = a < b ? b : a;
            return Hash2D(minId * 31 + salt, maxId * 17 + salt, salt);
        }

        private static float Hash2D(int x, int y, int seed)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + seed * 1442695041;
                h = (h ^ (h >> 13)) * 1274126177;
                h ^= h >> 16;
                return (h & 0x7FFFFFFF) / 2147483647f;
            }
        }

        private void OnDestroy()
        {
            Clear();
        }

        private void Clear()
        {
            _roadPaths.Clear();

            if (_roadObject != null)
            {
                Destroy(_roadObject);
                _roadObject = null;
            }

            if (_roadMesh != null)
            {
                Destroy(_roadMesh);
                _roadMesh = null;
            }

            if (_roadMaterial != null)
            {
                Destroy(_roadMaterial);
                _roadMaterial = null;
            }

            if (_roadTexture != null)
            {
                Destroy(_roadTexture);
                _roadTexture = null;
            }
        }
    }
}
