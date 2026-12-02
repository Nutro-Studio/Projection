using System.Collections.Generic;
using Core.Board;
using Core.Setup;
using UnityEngine;

namespace Presentation.Map
{
    /// <summary>
    /// Renders padded, rounded impassable regions inside 4+ vertex graph polygons
    /// and the outer impassable terrain surrounding the continent graph.
    /// </summary>
    public sealed class MapImpassableRenderer : MonoBehaviour
    {
        [SerializeField] private Color _interiorColor = new(0.16f, 0.72f, 0.80f, 0.92f);
        [SerializeField] private Color _outerColor = new(0.16f, 0.72f, 0.80f, 1f);
        [SerializeField] private Color _passableLandTint = new(0.82f, 0.86f, 0.78f, 1f);
        [SerializeField] private Color _beachColor = new(0.90f, 0.82f, 0.58f, 1f);
        [SerializeField] private Texture2D _interiorTexture;
        [SerializeField] private Texture2D _outerTexture;
        [SerializeField] private Texture2D _beachTexture;
        [SerializeField] private float _interiorPadding = 3.125f;
        [SerializeField] private float _outerPadding = 4.0f;
        [SerializeField] private float _beachWidth = 0.22f;
        [SerializeField] private float _shorelineSegmentLength = 1.15f;
        [SerializeField] private float _interiorIndentAmplitude = 0.18f;
        [SerializeField] private float _outerIndentAmplitude = 0.55f;
        [SerializeField] private int _interiorBezierSamples = 10;
        [SerializeField] private int _outerSmoothingIterations = 2;
        [SerializeField] private float _outerExtent = 320f;
        [SerializeField] private float _textureScale = 0.15f;
        [SerializeField] private float _passableTextureScale = 0.22f;
        [SerializeField] private float _provinceCoreRadius = 2.2f;
        [SerializeField] private float _blendFalloff = 34.4f;
        [SerializeField] private float _borderNoiseStrength = 1.4f;

        [Header("Outer Fog of War (Procedural Clouds)")]
        [SerializeField] private float _fogPadding = 6.0f;
        [SerializeField] private float _fogFadeWidth = 9.5f;
        [SerializeField] private Color _fogLightColor = new(0.95f, 0.96f, 0.99f, 1f);
        [SerializeField] private Color _fogShadowColor = new(0.56f, 0.65f, 0.78f, 1f);
        [SerializeField] private float _fogNoiseScale = 0.032f;
        [SerializeField] private Vector2 _fogWindSpeed = new(0.014f, 0.006f);

        [Header("Player Realm Borders")]
        [SerializeField] private float _borderSolidWidth = 0.22f;
        [SerializeField] private float _borderGradientWidth = 1.15f;
        [SerializeField] private float _borderGradientAlpha = 0.52f;

        private readonly List<GameObject> _objects = new();
        private readonly List<Mesh> _meshes = new();
        private readonly List<Material> _materials = new();
        private Texture2DArray _terrainTexArray;

        private const int SdfResolution = 256;
        private const int BakedLayerResolution = 4096;
        private readonly List<(IReadOnlyList<int> FaceProvinceIds, float[] Sdf)> _lakeSdfs = new();
        private float[] _outerSdf;
        private Vector4 _sdfBounds;
        private Vector4 _bakeBounds;
        private Texture2D _shoreSdfTex;
        private Texture2D _cloudNoiseTex;
        private RenderTexture _bakedPassableRT;
        private RenderTexture _bakedBordersRT;
        private Material _borderBakeMaterial;
        private readonly float[] _provinceOwners = new float[21];
        private int _lastEnclosedLakeMask = -1;
        private bool _ownersDirty = true;

        public void ConfigureTextures(Texture2D interiorTexture, Texture2D outerTexture)
        {
            _interiorTexture = interiorTexture;
            _outerTexture = outerTexture;
        }

        public void Build(
            IReadOnlyList<ProvinceSeed> seeds,
            IReadOnlyList<MapPoint> positions,
            IReadOnlyList<Sprite> terrainTiles = null)
        {
            Clear();
            if (seeds == null || positions == null || seeds.Count == 0) return;

            var faces = PlanarFaceExtractor.Extract(seeds, positions);
            var beachPolygons = new List<List<Vector2>>();
            List<Vector2> outerShorelineCcw = null;
            var lakeEntries = new List<(IReadOnlyList<int> FaceIds, List<Vector2> Poly)>();

            if (faces.OuterBoundary.Count >= 3)
            {
                var holeCcw = ExtractPoints(faces.OuterBoundary, positions);
                var paddedHoleCcw = TryOutsetPolygon(holeCcw, _outerPadding);
                var bezierHoleCcw = SampleClosedBezierSpline(paddedHoleCcw, _shorelineSegmentLength, 6);
                var roundedHoleCcw = ApplyCoastalIndentation(
                    bezierHoleCcw, macroAmplitude: 1.35f, macroFrequency: 0.14f, _outerIndentAmplitude);

                if (roundedHoleCcw.Count >= 3)
                {
                    outerShorelineCcw = roundedHoleCcw;
                    beachPolygons.Add(roundedHoleCcw);

                    var outerMesh = BuildOuterMeshFromRoundedHole(roundedHoleCcw);
                    if (outerMesh != null)
                    {
                        CreateWaterLayerObject("OuterImpassable", outerMesh, _outerColor, _outerTexture, -5, 0.25f, isLake: false);
                    }

                    var fogMesh = BuildOuterFogMesh(holeCcw);
                    if (fogMesh != null)
                    {
                        CreateOuterFogObject(fogMesh);
                    }
                }
            }

            if (faces.InteriorImpassableFaces.Count > 0)
            {
                var interiorMesh = BuildInteriorMesh(faces.InteriorImpassableFaces, positions, beachPolygons, lakeEntries);
                if (interiorMesh != null)
                {
                    CreateWaterLayerObject("InteriorImpassable", interiorMesh, _interiorColor, _interiorTexture, -4, 0.20f, isLake: true);
                }
            }

            if (beachPolygons.Count > 0 && _beachWidth > 0.01f)
            {
                var beachMesh = BuildBeachMesh(beachPolygons);
                if (beachMesh != null)
                {
                    CreateLayerObject("Beaches", beachMesh, _beachColor, _beachTexture, -3, 0.15f);
                }
            }

            if (outerShorelineCcw != null)
            {
                InitializeShoreSdfs(outerShorelineCcw, lakeEntries);

                var passableMesh = BuildPassableLandMesh(outerShorelineCcw, _sdfBounds);
                if (passableMesh != null)
                {
                    CreatePassableLandObject(passableMesh, positions, terrainTiles);
                }

                var borderMesh = BuildPassableLandMesh(outerShorelineCcw, _sdfBounds);
                if (borderMesh != null)
                {
                    borderMesh.name = "PlayerBordersMesh";
                    CreatePlayerBordersObject(borderMesh, positions);
                }
            }
        }

        private void CreateWaterLayerObject(
            string objectName,
            Mesh mesh,
            Color tint,
            Texture2D texture,
            int sortingOrder,
            float zOffset,
            bool isLake)
        {
            var go = new GameObject(objectName);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, zOffset);

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            var mr = go.AddComponent<MeshRenderer>();
            var waterShader = Shader.Find("Projection/ProceduralWaterWaves");
            Material mat;
            if (waterShader != null)
            {
                mat = new Material(waterShader);
                mat.SetColor("_Color", tint);
                mat.SetFloat("_TextureScale", _textureScale);
                mat.SetFloat("_IsLake", isLake ? 1f : 0f);
                mat.SetFloat("_WaveSpeed", isLake ? 0.65f : 1.05f);
            }
            else
            {
                mat = new Material(Shader.Find("Sprites/Default"))
                {
                    color = tint
                };
            }

            if (texture != null)
            {
                texture.wrapMode = TextureWrapMode.Repeat;
                mat.mainTexture = texture;
            }

            mr.sharedMaterial = mat;
            mr.sortingOrder = sortingOrder;

            _objects.Add(go);
            _meshes.Add(mesh);
            _materials.Add(mat);
        }

        private void CreateLayerObject(
            string objectName,
            Mesh mesh,
            Color tint,
            Texture2D texture,
            int sortingOrder,
            float zOffset)
        {
            var go = new GameObject(objectName);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, zOffset);

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            var mr = go.AddComponent<MeshRenderer>();
            var mat = new Material(Shader.Find("Sprites/Default"))
            {
                color = tint
            };
            if (texture != null)
            {
                texture.wrapMode = TextureWrapMode.Repeat;
                mat.mainTexture = texture;
            }

            mr.sharedMaterial = mat;
            mr.sortingOrder = sortingOrder;

            _objects.Add(go);
            _meshes.Add(mesh);
            _materials.Add(mat);
        }

        private Mesh BuildInteriorMesh(
            IReadOnlyList<IReadOnlyList<int>> interiorFaces,
            IReadOnlyList<MapPoint> positions,
            List<List<Vector2>> beachPolygons,
            List<(IReadOnlyList<int> FaceIds, List<Vector2> Poly)> lakeEntries)
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();

            for (int f = 0; f < interiorFaces.Count; f++)
            {
                var poly = ExtractPoints(interiorFaces[f], positions);
                var padded = TryInsetPolygon(poly, _interiorPadding);
                if (padded == null) continue;

                var rounded = BuildBezierLakePolygon(
                    padded, _interiorBezierSamples, _shorelineSegmentLength, _interiorIndentAmplitude);
                if (rounded.Count >= 3)
                {
                    beachPolygons.Add(rounded);
                    lakeEntries.Add((interiorFaces[f], rounded));
                    TriangulateCcw(rounded, vertices, uvs, triangles);
                }
            }

            if (triangles.Count == 0) return null;

            var mesh = new Mesh { name = "InteriorImpassableMesh" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private Mesh BuildBeachMesh(List<List<Vector2>> shorelines)
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colors = new List<Color>();
            var triangles = new List<int>();

            float halfWidth = _beachWidth * 0.5f;
            float opaqueHalfWidth = _beachWidth * 0.18f;
            float[] offsets = { -halfWidth, -opaqueHalfWidth, opaqueHalfWidth, halfWidth };
            float[] alphas = { 0f, 1f, 1f, 0f };

            for (int s = 0; s < shorelines.Count; s++)
            {
                var poly = shorelines[s];
                int n = poly.Count;
                if (n < 3) continue;

                int baseVert = vertices.Count;
                for (int i = 0; i < n; i++)
                {
                    Vector2 prev = poly[(i - 1 + n) % n];
                    Vector2 curr = poly[i];
                    Vector2 next = poly[(i + 1) % n];

                    Vector2 d1 = (curr - prev).normalized;
                    Vector2 d2 = (next - curr).normalized;
                    Vector2 tangent = d1 + d2;
                    tangent = tangent.sqrMagnitude > 1e-6f ? tangent.normalized : d1;
                    Vector2 outwardNormal = new(tangent.y, -tangent.x);

                    for (int r = 0; r < 4; r++)
                    {
                        Vector2 p = curr + outwardNormal * offsets[r];
                        vertices.Add(new Vector3(p.x, p.y, 0f));
                        uvs.Add(p * _textureScale);
                        colors.Add(new Color(1f, 1f, 1f, alphas[r]));
                    }
                }

                for (int i = 0; i < n; i++)
                {
                    int nextI = (i + 1) % n;
                    int rowA = baseVert + i * 4;
                    int rowB = baseVert + nextI * 4;

                    for (int r = 0; r < 3; r++)
                    {
                        int a0 = rowA + r;
                        int a1 = rowA + r + 1;
                        int b0 = rowB + r;
                        int b1 = rowB + r + 1;

                        triangles.Add(a0);
                        triangles.Add(b0);
                        triangles.Add(b1);

                        triangles.Add(a0);
                        triangles.Add(b1);
                        triangles.Add(a1);
                    }
                }
            }

            if (triangles.Count == 0) return null;

            var mesh = new Mesh { name = "BeachesMesh" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private Mesh BuildPassableLandMesh(List<Vector2> roundedOuterCcw, Vector4 sdfBounds)
        {
            var vertices = new List<Vector3>(roundedOuterCcw.Count);
            var uvs = new List<Vector2>(roundedOuterCcw.Count);
            var triangles = new List<int>(roundedOuterCcw.Count * 3);

            TriangulateCcw(roundedOuterCcw, vertices, uvs, triangles);
            if (triangles.Count == 0) return null;

            // Map world-space vertices to [0..1] UVs matching the baked continent RenderTextures
            for (int i = 0; i < vertices.Count; i++)
            {
                Vector3 v = vertices[i];
                uvs[i] = new Vector2((v.x - sdfBounds.x) * sdfBounds.z, (v.y - sdfBounds.y) * sdfBounds.w);
            }

            var mesh = new Mesh { name = "PassableLandMesh" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void CreatePassableLandObject(
            Mesh mesh,
            IReadOnlyList<MapPoint> positions,
            IReadOnlyList<Sprite> terrainTiles)
        {
            var go = new GameObject("PassableLand");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, 0.30f);

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            var mr = go.AddComponent<MeshRenderer>();
            var blendShader = Shader.Find("Projection/PassableTerrainBlend");
            Material mat;
            if (blendShader != null && SystemInfo.supports2DArrayTextures)
            {
                int count = Mathf.Min(positions.Count, 21);
                var texArray = BuildTerrainTextureArray(count, terrainTiles);

                var bakeMat = new Material(blendShader);
                bakeMat.SetColor("_Color", _passableLandTint);
                bakeMat.SetFloat("_TextureScale", _passableTextureScale);
                bakeMat.SetFloat("_CoreRadius", _provinceCoreRadius);
                bakeMat.SetFloat("_BlendFalloff", _blendFalloff);
                bakeMat.SetFloat("_NoiseStrength", _borderNoiseStrength);
                bakeMat.SetInt("_ProvinceCount", count);
                bakeMat.SetVector("_BakeBounds", _bakeBounds);
                bakeMat.SetFloat("_UseBakeUv", 1f);
                bakeMat.SetTexture("_TerrainTexArray", texArray);

                var posArray = new Vector4[21];
                for (int i = 0; i < count; i++)
                {
                    posArray[i] = new Vector4(positions[i].X, positions[i].Y, 0f, 0f);
                }

                bakeMat.SetVectorArray("_ProvincePositions", posArray);

                int rtSize = Mathf.Min(BakedLayerResolution, SystemInfo.maxTextureSize);
                _bakedPassableRT = new RenderTexture(rtSize, rtSize, 0, RenderTextureFormat.ARGB32)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
                var prevActive = RenderTexture.active;
                RenderTexture.active = _bakedPassableRT;
                GL.Clear(true, true, Color.clear);
                RenderTexture.active = prevActive;
                Graphics.Blit(null, _bakedPassableRT, bakeMat);

                Destroy(bakeMat);
                Destroy(texArray);

                mat = new Material(Shader.Find("Sprites/Default"))
                {
                    mainTexture = _bakedPassableRT
                };
            }
            else
            {
                mat = new Material(Shader.Find("Sprites/Default"))
                {
                    color = _passableLandTint
                };
            }

            mr.sharedMaterial = mat;
            mr.sortingOrder = -6;

            _objects.Add(go);
            _meshes.Add(mesh);
            _materials.Add(mat);
        }

        private static Texture2DArray BuildTerrainTextureArray(int provinceCount, IReadOnlyList<Sprite> terrainTiles)
        {
            const int tileSize = 128;
            var array = new Texture2DArray(tileSize, tileSize, Mathf.Max(1, provinceCount), TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear
            };

            var rt = RenderTexture.GetTemporary(tileSize, tileSize, 0, RenderTextureFormat.ARGB32);
            var scratch = new Texture2D(tileSize, tileSize, TextureFormat.RGBA32, false);
            var prevActive = RenderTexture.active;

            Color[] fallbackPalette =
            {
                new(0.46f, 0.62f, 0.36f, 1f),
                new(0.56f, 0.64f, 0.38f, 1f),
                new(0.64f, 0.60f, 0.40f, 1f),
                new(0.42f, 0.56f, 0.42f, 1f),
                new(0.52f, 0.58f, 0.44f, 1f)
            };

            for (int i = 0; i < provinceCount; i++)
            {
                Sprite sprite = null;
                if (terrainTiles != null && terrainTiles.Count > 0)
                {
                    sprite = i < terrainTiles.Count && terrainTiles[i] != null
                        ? terrainTiles[i]
                        : terrainTiles[i % terrainTiles.Count];
                }

                Color32[] pixels;
                if (sprite != null && sprite.texture != null)
                {
                    var tex = sprite.texture;
                    var rect = sprite.textureRect;
                    var scale = new Vector2(rect.width / tex.width, rect.height / tex.height);
                    var offset = new Vector2(rect.x / tex.width, rect.y / tex.height);

                    RenderTexture.active = rt;
                    GL.Clear(true, true, Color.clear);
                    Graphics.Blit(tex, rt, scale, offset);

                    scratch.ReadPixels(new Rect(0, 0, tileSize, tileSize), 0, 0);
                    pixels = scratch.GetPixels32();
                    FillTransparentPixelsOpaque(pixels, tileSize, tileSize, fallbackPalette[i % fallbackPalette.Length]);
                }
                else
                {
                    Color32 c = fallbackPalette[i % fallbackPalette.Length];
                    pixels = new Color32[tileSize * tileSize];
                    for (int p = 0; p < pixels.Length; p++) pixels[p] = c;
                }

                array.SetPixels32(pixels, i);
            }

            array.Apply(false, true);
            RenderTexture.active = prevActive;
            RenderTexture.ReleaseTemporary(rt);
            Destroy(scratch);
            return array;
        }

        /// <summary>
        /// Single-pass BFS dilation of opaque sprite pixels into transparent border/corner regions
        /// so tiled terrain blending never produces transparent holes.
        /// </summary>
        private static void FillTransparentPixelsOpaque(Color32[] pixels, int width, int height, Color32 fallback)
        {
            int count = width * height;
            var filled = new bool[count];
            var queue = new Queue<int>(count / 2);

            for (int i = 0; i < count; i++)
            {
                if (pixels[i].a >= 128)
                {
                    pixels[i].a = 255;
                    filled[i] = true;
                    queue.Enqueue(i);
                }
            }

            if (queue.Count == 0)
            {
                for (int i = 0; i < count; i++) pixels[i] = fallback;
                return;
            }

            while (queue.Count > 0)
            {
                int idx = queue.Dequeue();
                int x = idx % width;
                int y = idx / width;
                Color32 src = pixels[idx];

                for (int dy = -1; dy <= 1; dy++)
                {
                    int ny = y + dy;
                    if (ny < 0 || ny >= height) continue;
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        int nx = x + dx;
                        if (nx < 0 || nx >= width) continue;

                        int nIdx = ny * width + nx;
                        if (filled[nIdx]) continue;

                        filled[nIdx] = true;
                        pixels[nIdx] = src;
                        queue.Enqueue(nIdx);
                    }
                }
            }
        }

        private Mesh BuildOuterMeshFromRoundedHole(List<Vector2> roundedHoleCcw)
        {
            if (roundedHoleCcw.Count < 3) return null;

            // Reverse hole to CW so outer CCW rectangle + CW hole form one simple bridged polygon
            var holeCw = new List<Vector2>(roundedHoleCcw);
            holeCw.Reverse();

            // Find rightmost vertex in holeCw for a guaranteed non-intersecting horizontal bridge
            int rightIdx = 0;
            for (int i = 1; i < holeCw.Count; i++)
            {
                if (holeCw[i].x > holeCw[rightIdx].x) rightIdx = i;
            }

            Vector2 bridgeHolePt = holeCw[rightIdx];
            float ext = Mathf.Max(_outerExtent, Mathf.Abs(bridgeHolePt.x) + 40f);
            Vector2 bridgeOuterPt = new(ext, bridgeHolePt.y);

            var combined = new List<Vector2>(holeCw.Count + 7)
            {
                new(-ext, -ext),
                new(ext, -ext),
                bridgeOuterPt
            };

            for (int i = 0; i <= holeCw.Count; i++)
            {
                combined.Add(holeCw[(rightIdx + i) % holeCw.Count]);
            }

            combined.Add(bridgeOuterPt);
            combined.Add(new Vector2(ext, ext));
            combined.Add(new Vector2(-ext, ext));

            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            TriangulateCcw(combined, vertices, uvs, triangles);

            if (triangles.Count == 0) return null;

            var mesh = new Mesh { name = "OuterImpassableMesh" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private Mesh BuildOuterFogMesh(List<Vector2> outerBoundaryCcw)
        {
            var paddedFogInner = TryOutsetPolygon(outerBoundaryCcw, _outerPadding + _fogPadding);
            var paddedFogOpaque = TryOutsetPolygon(outerBoundaryCcw, _outerPadding + _fogPadding + _fogFadeWidth);
            var (fogInnerCcw, fogOpaqueCcw) = SampleClosedBezierSplinePair(
                paddedFogInner, paddedFogOpaque, _shorelineSegmentLength * 1.5f, 6);
            if (fogInnerCcw.Count < 3 || fogOpaqueCcw.Count != fogInnerCcw.Count) return null;

            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colors = new List<Color>();
            var triangles = new List<int>();

            // 1. Coastal fade strip: alpha 0 at fogInnerCcw -> alpha 1 at fogOpaqueCcw
            int n = fogInnerCcw.Count;
            int stripBase = vertices.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2 pIn = fogInnerCcw[i];
                Vector2 pOut = fogOpaqueCcw[i];
                vertices.Add(new Vector3(pIn.x, pIn.y, 0f));
                uvs.Add(pIn * _textureScale);
                colors.Add(new Color(1f, 1f, 1f, 0f));

                vertices.Add(new Vector3(pOut.x, pOut.y, 0f));
                uvs.Add(pOut * _textureScale);
                colors.Add(new Color(1f, 1f, 1f, 1f));
            }

            for (int i = 0; i < n; i++)
            {
                int nextI = (i + 1) % n;
                int a0 = stripBase + i * 2;
                int a1 = a0 + 1;
                int b0 = stripBase + nextI * 2;
                int b1 = b0 + 1;

                triangles.Add(a0);
                triangles.Add(b0);
                triangles.Add(b1);

                triangles.Add(a0);
                triangles.Add(b1);
                triangles.Add(a1);
            }

            // 2. Full outer ocean cloud cover from fogOpaqueCcw out to _outerExtent (alpha = 1)
            var holeCw = new List<Vector2>(fogOpaqueCcw);
            holeCw.Reverse();

            int rightIdx = 0;
            for (int i = 1; i < holeCw.Count; i++)
            {
                if (holeCw[i].x > holeCw[rightIdx].x) rightIdx = i;
            }

            Vector2 bridgeHolePt = holeCw[rightIdx];
            float ext = Mathf.Max(_outerExtent, Mathf.Abs(bridgeHolePt.x) + 40f);
            Vector2 bridgeOuterPt = new(ext, bridgeHolePt.y);

            var combined = new List<Vector2>(holeCw.Count + 7)
            {
                new(-ext, -ext),
                new(ext, -ext),
                bridgeOuterPt
            };

            for (int i = 0; i <= holeCw.Count; i++)
            {
                combined.Add(holeCw[(rightIdx + i) % holeCw.Count]);
            }

            combined.Add(bridgeOuterPt);
            combined.Add(new Vector2(ext, ext));
            combined.Add(new Vector2(-ext, ext));

            int outerBase = vertices.Count;
            TriangulateCcw(combined, vertices, uvs, triangles);
            for (int i = outerBase; i < vertices.Count; i++)
            {
                colors.Add(new Color(1f, 1f, 1f, 1f));
            }

            if (triangles.Count == 0) return null;

            var mesh = new Mesh { name = "OuterFogOfWarMesh" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void CreateOuterFogObject(Mesh mesh)
        {
            var go = new GameObject("OuterFogOfWar");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, -0.10f);

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            var mr = go.AddComponent<MeshRenderer>();
            var fogShader = Shader.Find("Projection/ProceduralFogClouds");
            Material mat;
            if (fogShader != null)
            {
                _cloudNoiseTex = BuildSeamlessCloudNoiseTexture(256);
                mat = new Material(fogShader);
                mat.SetTexture("_CloudNoiseTex", _cloudNoiseTex);
                mat.SetColor("_CloudLightColor", _fogLightColor);
                mat.SetColor("_CloudShadowColor", _fogShadowColor);
                mat.SetFloat("_NoiseScale", _fogNoiseScale);
                mat.SetVector("_WindSpeed", new Vector4(_fogWindSpeed.x, _fogWindSpeed.y, 0f, 0f));
            }
            else
            {
                mat = new Material(Shader.Find("Sprites/Default"))
                {
                    color = _fogLightColor
                };
            }

            mr.sharedMaterial = mat;
            mr.sortingOrder = 5;

            _objects.Add(go);
            _meshes.Add(mesh);
            _materials.Add(mat);
        }

        private static Texture2D BuildSeamlessCloudNoiseTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear
            };

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float v = (float)y / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    float baseCloud = PeriodicFbm(u, v, 6, 4, 17);
                    float detailPuffs = PeriodicFbm(u, v, 14, 3, 53);
                    float warpX = PeriodicFbm(u, v, 4, 3, 97);
                    float warpY = PeriodicFbm(u, v, 4, 3, 131);

                    pixels[y * size + x] = new Color32(
                        (byte)(Mathf.Clamp01(baseCloud) * 255f),
                        (byte)(Mathf.Clamp01(detailPuffs) * 255f),
                        (byte)(Mathf.Clamp01(warpX) * 255f),
                        (byte)(Mathf.Clamp01(warpY) * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static float PeriodicFbm(float u, float v, int basePeriod, int octaves, int seedOffset)
        {
            float total = 0f;
            float amp = 0.5f;
            float norm = 0f;
            int period = basePeriod;

            for (int o = 0; o < octaves; o++)
            {
                total += PeriodicValueNoise(u * period, v * period, period, seedOffset + o * 31) * amp;
                norm += amp;
                period *= 2;
                amp *= 0.5f;
            }

            return norm > 0f ? total / norm : 0f;
        }

        private static float PeriodicValueNoise(float x, float y, int period, int seed)
        {
            int ix = Mathf.FloorToInt(x);
            int iy = Mathf.FloorToInt(y);
            float fx = x - ix;
            float fy = y - iy;
            float ux = fx * fx * (3f - 2f * fx);
            float uy = fy * fy * (3f - 2f * fy);

            int x0 = ((ix % period) + period) % period;
            int y0 = ((iy % period) + period) % period;
            int x1 = (x0 + 1) % period;
            int y1 = (y0 + 1) % period;

            float a = HashInt(x0, y0, seed);
            float b = HashInt(x1, y0, seed);
            float c = HashInt(x0, y1, seed);
            float d = HashInt(x1, y1, seed);

            return Mathf.Lerp(Mathf.Lerp(a, b, ux), Mathf.Lerp(c, d, ux), uy);
        }

        private static float HashInt(int x, int y, int seed)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + seed * 1442695041;
                h = (h ^ (h >> 13)) * 1274126177;
                h ^= h >> 16;
                return (h & 0x7FFFFFFF) / 2147483647f;
            }
        }

        private static List<Vector2> ExtractPoints(IReadOnlyList<int> cycle, IReadOnlyList<MapPoint> positions)
        {
            var pts = new List<Vector2>(cycle.Count);
            for (int i = 0; i < cycle.Count; i++)
            {
                var p = positions[cycle[i]];
                pts.Add(new Vector2(p.X, p.Y));
            }

            return pts;
        }

        private static List<Vector2> TryInsetPolygon(List<Vector2> ccwPoly, float desiredPadding)
        {
            if (desiredPadding <= 0.01f) return ccwPoly;

            float[] scales = { 1f, 0.75f, 0.5f, 0.25f };
            for (int s = 0; s < scales.Length; s++)
            {
                var candidate = OffsetCcwPolygon(ccwPoly, desiredPadding * scales[s]);
                if (SignedArea(candidate) > 0.5f && !HasSelfIntersection(candidate))
                {
                    return candidate;
                }
            }

            return null;
        }

        private static List<Vector2> TryOutsetPolygon(List<Vector2> ccwPoly, float desiredPadding)
        {
            if (desiredPadding <= 0.01f) return ccwPoly;

            float[] scales = { 1f, 0.75f, 0.5f, 0.25f };
            for (int s = 0; s < scales.Length; s++)
            {
                var candidate = OffsetCcwPolygon(ccwPoly, -desiredPadding * scales[s]);
                if (SignedArea(candidate) > 0.5f && !HasSelfIntersection(candidate))
                {
                    return candidate;
                }
            }

            return ccwPoly;
        }

        private static List<Vector2> OffsetCcwPolygon(List<Vector2> poly, float inwardOffset)
        {
            int n = poly.Count;
            var result = new List<Vector2>(n);
            float maxMiter = Mathf.Abs(inwardOffset) * 2.2f;

            for (int i = 0; i < n; i++)
            {
                Vector2 a = poly[(i - 1 + n) % n];
                Vector2 b = poly[i];
                Vector2 c = poly[(i + 1) % n];

                Vector2 d1 = (b - a).normalized;
                Vector2 d2 = (c - b).normalized;
                Vector2 n1 = new(-d1.y, d1.x);
                Vector2 n2 = new(-d2.y, d2.x);

                Vector2 p1 = b + n1 * inwardOffset;
                Vector2 p2 = b + n2 * inwardOffset;

                float denom = d1.x * d2.y - d1.y * d2.x;
                Vector2 offsetPt;
                if (Mathf.Abs(denom) > 1e-4f)
                {
                    float t = ((p2.x - p1.x) * d2.y - (p2.y - p1.y) * d2.x) / denom;
                    offsetPt = p1 + d1 * t;
                    Vector2 delta = offsetPt - b;
                    if (delta.magnitude > maxMiter)
                    {
                        offsetPt = b + delta.normalized * maxMiter;
                    }
                }
                else
                {
                    offsetPt = p1;
                }

                result.Add(offsetPt);
            }

            return result;
        }

        private static float SignedArea(List<Vector2> poly)
        {
            float sum = 0f;
            int n = poly.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2 a = poly[i];
                Vector2 b = poly[(i + 1) % n];
                sum += a.x * b.y - b.x * a.y;
            }

            return sum * 0.5f;
        }

        private static bool HasSelfIntersection(List<Vector2> poly)
        {
            int n = poly.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2 a1 = poly[i];
                Vector2 a2 = poly[(i + 1) % n];
                for (int j = i + 2; j < n; j++)
                {
                    if (i == 0 && j == n - 1) continue;

                    Vector2 b1 = poly[j];
                    Vector2 b2 = poly[(j + 1) % n];
                    if (SegmentsIntersect(a1, a2, b1, b2)) return true;
                }
            }

            return false;
        }

        private static bool SegmentsIntersect(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            float d1 = Cross(c, d, a);
            float d2 = Cross(c, d, b);
            float d3 = Cross(a, b, c);
            float d4 = Cross(a, b, d);
            return ((d1 > 0f && d2 < 0f) || (d1 < 0f && d2 > 0f))
                && ((d3 > 0f && d4 < 0f) || (d3 < 0f && d4 > 0f));
        }

        private static List<Vector2> BuildBezierLakePolygon(
            List<Vector2> poly,
            int minSamplesPerCorner,
            float segmentLength,
            float indentAmplitude)
        {
            var bezierPts = SampleClosedBezierSpline(poly, segmentLength, minSamplesPerCorner);
            float macroScale = Mathf.Min(1f, Mathf.Sqrt(Mathf.Max(0f, SignedArea(poly))) / 8f);
            return ApplyCoastalIndentation(
                bezierPts,
                macroAmplitude: 0.45f * macroScale,
                macroFrequency: 0.32f,
                detailAmplitude: indentAmplitude);
        }

        private static List<Vector2> SampleClosedBezierSpline(
            List<Vector2> poly,
            float segmentLength,
            int minSamplesPerCorner)
        {
            int n = poly.Count;
            if (n < 3) return new List<Vector2>(poly);

            float segLen = Mathf.Max(0.2f, segmentLength);
            int minSteps = Mathf.Max(4, minSamplesPerCorner);
            var bezierPts = new List<Vector2>(n * minSteps);

            // Closed quadratic Bezier spline through edge midpoints with corners as control points
            for (int i = 0; i < n; i++)
            {
                Vector2 prev = poly[(i - 1 + n) % n];
                Vector2 ctrl = poly[i];
                Vector2 next = poly[(i + 1) % n];

                Vector2 a = (prev + ctrl) * 0.5f;
                Vector2 c = (ctrl + next) * 0.5f;
                float approxLen = Vector2.Distance(a, ctrl) + Vector2.Distance(ctrl, c);
                int steps = Mathf.Max(minSteps, Mathf.CeilToInt(approxLen / segLen));

                for (int s = 0; s < steps; s++)
                {
                    float t = (float)s / steps;
                    float u = 1f - t;
                    bezierPts.Add((u * u) * a + (2f * u * t) * ctrl + (t * t) * c);
                }
            }

            return bezierPts;
        }

        private static (List<Vector2> Inner, List<Vector2> Outer) SampleClosedBezierSplinePair(
            List<Vector2> innerPoly,
            List<Vector2> outerPoly,
            float segmentLength,
            int minSamplesPerCorner)
        {
            int n = innerPoly.Count;
            if (n < 3 || outerPoly.Count != n)
            {
                return (new List<Vector2>(innerPoly), new List<Vector2>(outerPoly));
            }

            float segLen = Mathf.Max(0.2f, segmentLength);
            int minSteps = Mathf.Max(4, minSamplesPerCorner);
            var innerOut = new List<Vector2>(n * minSteps);
            var outerOut = new List<Vector2>(n * minSteps);

            for (int i = 0; i < n; i++)
            {
                Vector2 prevIn = innerPoly[(i - 1 + n) % n];
                Vector2 ctrlIn = innerPoly[i];
                Vector2 nextIn = innerPoly[(i + 1) % n];
                Vector2 aIn = (prevIn + ctrlIn) * 0.5f;
                Vector2 cIn = (ctrlIn + nextIn) * 0.5f;

                Vector2 prevOut = outerPoly[(i - 1 + n) % n];
                Vector2 ctrlOut = outerPoly[i];
                Vector2 nextOut = outerPoly[(i + 1) % n];
                Vector2 aOut = (prevOut + ctrlOut) * 0.5f;
                Vector2 cOut = (ctrlOut + nextOut) * 0.5f;

                float approxLen = Vector2.Distance(aIn, ctrlIn) + Vector2.Distance(ctrlIn, cIn);
                int steps = Mathf.Max(minSteps, Mathf.CeilToInt(approxLen / segLen));

                for (int s = 0; s < steps; s++)
                {
                    float t = (float)s / steps;
                    float u = 1f - t;
                    float w0 = u * u;
                    float w1 = 2f * u * t;
                    float w2 = t * t;
                    innerOut.Add(w0 * aIn + w1 * ctrlIn + w2 * cIn);
                    outerOut.Add(w0 * aOut + w1 * ctrlOut + w2 * cOut);
                }
            }

            return (innerOut, outerOut);
        }

        private static List<Vector2> ApplyCoastalIndentation(
            List<Vector2> curve,
            float macroAmplitude,
            float macroFrequency,
            float detailAmplitude)
        {
            int count = curve.Count;
            if (count < 3 || (macroAmplitude <= 0.001f && detailAmplitude <= 0.001f))
            {
                return curve;
            }

            var varied = new List<Vector2>(count);
            for (int i = 0; i < count; i++)
            {
                Vector2 pPrev = curve[(i - 1 + count) % count];
                Vector2 pCurr = curve[i];
                Vector2 pNext = curve[(i + 1) % count];

                Vector2 tangent = pNext - pPrev;
                float len = tangent.magnitude;
                if (len < 1e-4f)
                {
                    varied.Add(pCurr);
                    continue;
                }

                Vector2 outwardNormal = new(tangent.y / len, -tangent.x / len);

                float macro = 0f;
                if (macroAmplitude > 0.001f)
                {
                    float m1 = Mathf.Sin(pCurr.x * macroFrequency + pCurr.y * (macroFrequency * 0.79f)) * 0.60f;
                    float m2 = Mathf.Cos(pCurr.x * (macroFrequency * 1.43f) - pCurr.y * (macroFrequency * 1.17f)) * 0.40f;
                    macro = (m1 + m2) * macroAmplitude;
                }

                float detail = 0f;
                if (detailAmplitude > 0.001f)
                {
                    float n1 = Mathf.Sin(pCurr.x * 1.15f + pCurr.y * 0.85f) * 0.55f;
                    float n2 = Mathf.Cos(pCurr.x * 2.45f - pCurr.y * 2.15f) * 0.30f;
                    float n3 = Mathf.Sin(pCurr.x * 4.30f + pCurr.y * 3.90f) * 0.15f;
                    detail = (n1 + n2 + n3) * detailAmplitude;
                }

                varied.Add(pCurr + outwardNormal * (macro + detail));
            }

            return SmoothClosedPolygon(varied, 1);
        }

        private static List<Vector2> SmoothClosedPolygon(List<Vector2> poly, int iterations)
        {
            var current = new List<Vector2>(poly);
            for (int iter = 0; iter < iterations; iter++)
            {
                int n = current.Count;
                if (n < 3) break;

                var next = new List<Vector2>(n * 2);
                for (int i = 0; i < n; i++)
                {
                    Vector2 a = current[i];
                    Vector2 b = current[(i + 1) % n];
                    next.Add(Vector2.Lerp(a, b, 0.25f));
                    next.Add(Vector2.Lerp(a, b, 0.75f));
                }

                current = next;
            }

            return current;
        }

        private void TriangulateCcw(
            List<Vector2> poly,
            List<Vector3> outVerts,
            List<Vector2> outUvs,
            List<int> outTris)
        {
            int n = poly.Count;
            if (n < 3) return;

            int baseVert = outVerts.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2 p = poly[i];
                outVerts.Add(new Vector3(p.x, p.y, 0f));
                outUvs.Add(p * _textureScale);
            }

            var indices = new List<int>(n);
            for (int i = 0; i < n; i++) indices.Add(i);

            int guard = n * n;
            int cursor = 0;
            while (indices.Count > 3 && guard-- > 0)
            {
                int count = indices.Count;
                int prevIdx = (cursor - 1 + count) % count;
                int currIdx = cursor % count;
                int nextIdx = (cursor + 1) % count;

                int iPrev = indices[prevIdx];
                int iCurr = indices[currIdx];
                int iNext = indices[nextIdx];

                if (IsEar(poly, indices, iPrev, iCurr, iNext))
                {
                    outTris.Add(baseVert + iPrev);
                    outTris.Add(baseVert + iCurr);
                    outTris.Add(baseVert + iNext);
                    indices.RemoveAt(currIdx);
                    cursor = currIdx % indices.Count;
                }
                else
                {
                    cursor = (cursor + 1) % count;
                }
            }

            if (indices.Count == 3)
            {
                outTris.Add(baseVert + indices[0]);
                outTris.Add(baseVert + indices[1]);
                outTris.Add(baseVert + indices[2]);
            }
        }

        private static bool IsEar(List<Vector2> poly, List<int> remaining, int iPrev, int iCurr, int iNext)
        {
            Vector2 a = poly[iPrev];
            Vector2 b = poly[iCurr];
            Vector2 c = poly[iNext];

            // Must be a strictly convex CCW corner
            if (Cross(a, b, c) <= 1e-6f) return false;

            for (int i = 0; i < remaining.Count; i++)
            {
                int idx = remaining[i];
                if (idx == iPrev || idx == iCurr || idx == iNext) continue;

                Vector2 p = poly[idx];
                if ((p - a).sqrMagnitude < 1e-6f
                    || (p - b).sqrMagnitude < 1e-6f
                    || (p - c).sqrMagnitude < 1e-6f)
                {
                    continue;
                }

                if (PointInTriangle(p, a, b, c)) return false;
            }

            return true;
        }

        private static float Cross(Vector2 a, Vector2 b, Vector2 c) =>
            (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);

        private static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float c1 = Cross(a, b, p);
            float c2 = Cross(b, c, p);
            float c3 = Cross(c, a, p);
            return c1 >= -1e-6f && c2 >= -1e-6f && c3 >= -1e-6f;
        }

        private void OnDestroy()
        {
            Clear();
        }

        public void UpdateProvinceOwners(IReadOnlyList<ProvinceState> provinces)
        {
            if (_borderBakeMaterial == null || _bakedBordersRT == null || provinces == null) return;

            int count = Mathf.Min(provinces.Count, 21);
            bool changed = _ownersDirty;
            for (int i = 0; i < count; i++)
            {
                int ownerId = provinces[i].OwnerId;
                float nextOwner = ownerId > 0 ? ownerId : 0f;
                if (!Mathf.Approximately(_provinceOwners[i], nextOwner))
                {
                    _provinceOwners[i] = nextOwner;
                    changed = true;
                }
            }

            int enclosedMask = 0;
            for (int k = 0; k < _lakeSdfs.Count && k < 31; k++)
            {
                if (IsLakeFullyEnclosed(_lakeSdfs[k].FaceProvinceIds, provinces))
                {
                    enclosedMask |= 1 << k;
                }
            }

            if (enclosedMask != _lastEnclosedLakeMask)
            {
                _lastEnclosedLakeMask = enclosedMask;
                RebuildShoreSdfTexture(enclosedMask);
                changed = true;
            }

            if (changed)
            {
                _ownersDirty = false;
                _borderBakeMaterial.SetFloatArray("_ProvinceOwners", _provinceOwners);
                var prevActive = RenderTexture.active;
                RenderTexture.active = _bakedBordersRT;
                GL.Clear(true, true, Color.clear);
                RenderTexture.active = prevActive;
                Graphics.Blit(null, _bakedBordersRT, _borderBakeMaterial);
            }
        }

        private void InitializeShoreSdfs(
            List<Vector2> outerShoreCcw,
            List<(IReadOnlyList<int> FaceIds, List<Vector2> Poly)> lakes)
        {
            _lakeSdfs.Clear();
            _lastEnclosedLakeMask = -1;
            _ownersDirty = true;

            Vector2 min = outerShoreCcw[0];
            Vector2 max = outerShoreCcw[0];
            for (int i = 1; i < outerShoreCcw.Count; i++)
            {
                min = Vector2.Min(min, outerShoreCcw[i]);
                max = Vector2.Max(max, outerShoreCcw[i]);
            }

            min -= Vector2.one * 2f;
            max += Vector2.one * 2f;
            Vector2 size = Vector2.Max(max - min, Vector2.one);
            _sdfBounds = new Vector4(min.x, min.y, 1f / size.x, 1f / size.y);
            _bakeBounds = new Vector4(min.x, min.y, size.x, size.y);

            int totalPixels = SdfResolution * SdfResolution;
            _outerSdf = new float[totalPixels];

            for (int k = 0; k < lakes.Count; k++)
            {
                _lakeSdfs.Add((lakes[k].FaceIds, new float[totalPixels]));
            }

            for (int y = 0; y < SdfResolution; y++)
            {
                float py = min.y + ((y + 0.5f) / SdfResolution) * size.y;
                for (int x = 0; x < SdfResolution; x++)
                {
                    float px = min.x + ((x + 0.5f) / SdfResolution) * size.x;
                    int idx = y * SdfResolution + x;
                    var p = new Vector2(px, py);

                    _outerSdf[idx] = SignedDistanceToCcwPolygon(p, outerShoreCcw);
                    for (int k = 0; k < lakes.Count; k++)
                    {
                        // Positive outside lake (on passable land), negative inside lake
                        _lakeSdfs[k].Sdf[idx] = -SignedDistanceToCcwPolygon(p, lakes[k].Poly);
                    }
                }
            }

            _shoreSdfTex = new Texture2D(SdfResolution, SdfResolution, TextureFormat.RGBAFloat, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
        }

        private void RebuildShoreSdfTexture(int enclosedMask)
        {
            if (_shoreSdfTex == null || _outerSdf == null) return;

            int totalPixels = SdfResolution * SdfResolution;
            var colors = new Color[totalPixels];

            for (int i = 0; i < totalPixels; i++)
            {
                float dOuter = _outerSdf[i];
                float dActiveLake = 250f;
                float dAnyLake = 250f;

                for (int k = 0; k < _lakeSdfs.Count; k++)
                {
                    float dLake = _lakeSdfs[k].Sdf[i];
                    if (dLake < dAnyLake) dAnyLake = dLake;

                    bool isEnclosed = (enclosedMask & (1 << k)) != 0;
                    if (!isEnclosed && dLake < dActiveLake)
                    {
                        dActiveLake = dLake;
                    }
                }

                float activeShoreDist = Mathf.Min(dOuter, dActiveLake);
                float landMaskDist = Mathf.Min(dOuter, dAnyLake);
                colors[i] = new Color(activeShoreDist, landMaskDist, 0f, 1f);
            }

            _shoreSdfTex.SetPixels(colors);
            _shoreSdfTex.Apply(false, false);
        }

        private void CreatePlayerBordersObject(Mesh mesh, IReadOnlyList<MapPoint> positions)
        {
            var borderShader = Shader.Find("Projection/PlayerRealmBorders");
            if (borderShader == null)
            {
                Destroy(mesh);
                return;
            }

            var go = new GameObject("PlayerBorders");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, 0.12f);

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            var mr = go.AddComponent<MeshRenderer>();
            _borderBakeMaterial = new Material(borderShader);
            int count = Mathf.Min(positions.Count, 21);

            _borderBakeMaterial.SetFloat("_CoreRadius", _provinceCoreRadius);
            _borderBakeMaterial.SetFloat("_NoiseStrength", _borderNoiseStrength);
            _borderBakeMaterial.SetFloat("_SolidWidth", _borderSolidWidth);
            _borderBakeMaterial.SetFloat("_GradientWidth", _borderGradientWidth);
            _borderBakeMaterial.SetFloat("_GradientAlpha", _borderGradientAlpha);
            _borderBakeMaterial.SetInt("_ProvinceCount", count);
            _borderBakeMaterial.SetVector("_SdfBounds", _sdfBounds);
            _borderBakeMaterial.SetVector("_BakeBounds", _bakeBounds);
            _borderBakeMaterial.SetFloat("_UseBakeUv", 1f);
            _borderBakeMaterial.SetTexture("_ShoreSdfTex", _shoreSdfTex);

            var posArray = new Vector4[21];
            for (int i = 0; i < count; i++)
            {
                posArray[i] = new Vector4(positions[i].X, positions[i].Y, 0f, 0f);
            }

            _borderBakeMaterial.SetVectorArray("_ProvincePositions", posArray);
            _borderBakeMaterial.SetFloatArray("_ProvinceOwners", _provinceOwners);

            var borderColors = new Vector4[10];
            var fillColors = new Vector4[10];
            for (int pid = 1; pid <= 9; pid++)
            {
                Color cBorder = PlayerPalette.ForPlayerId(pid);
                Color cFill = PlayerPalette.ComplementaryForPlayerId(pid);
                borderColors[pid] = new Vector4(cBorder.r, cBorder.g, cBorder.b, 1f);
                fillColors[pid] = new Vector4(cFill.r, cFill.g, cFill.b, 1f);
            }

            _borderBakeMaterial.SetVectorArray("_PlayerBorderColors", borderColors);
            _borderBakeMaterial.SetVectorArray("_PlayerFillColors", fillColors);

            int rtSize = Mathf.Min(BakedLayerResolution, SystemInfo.maxTextureSize);
            _bakedBordersRT = new RenderTexture(rtSize, rtSize, 0, RenderTextureFormat.ARGB32)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var displayMat = new Material(Shader.Find("Sprites/Default"))
            {
                mainTexture = _bakedBordersRT
            };
            mr.sharedMaterial = displayMat;
            mr.sortingOrder = -2;

            _objects.Add(go);
            _meshes.Add(mesh);
            _materials.Add(displayMat);
            _materials.Add(_borderBakeMaterial);
        }

        private static bool IsLakeFullyEnclosed(IReadOnlyList<int> faceProvinceIds, IReadOnlyList<ProvinceState> provinces)
        {
            if (faceProvinceIds == null || faceProvinceIds.Count == 0) return false;

            int firstOwner = provinces[faceProvinceIds[0]].OwnerId;
            if (firstOwner <= 0) return false;

            for (int i = 1; i < faceProvinceIds.Count; i++)
            {
                if (provinces[faceProvinceIds[i]].OwnerId != firstOwner) return false;
            }

            return true;
        }

        private static float SignedDistanceToCcwPolygon(Vector2 p, List<Vector2> poly)
        {
            int n = poly.Count;
            float minDistSq = float.MaxValue;
            bool inside = false;

            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                Vector2 a = poly[j];
                Vector2 b = poly[i];

                if (((a.y > p.y) != (b.y > p.y))
                    && (p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y + 1e-12f) + a.x))
                {
                    inside = !inside;
                }

                Vector2 ab = b - a;
                float lenSq = ab.sqrMagnitude;
                float t = lenSq > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq) : 0f;
                Vector2 proj = a + ab * t;
                float dSq = (p - proj).sqrMagnitude;
                if (dSq < minDistSq) minDistSq = dSq;
            }

            float dist = Mathf.Sqrt(minDistSq);
            return inside ? dist : -dist;
        }

        private void Clear()
        {
            for (int i = 0; i < _objects.Count; i++)
            {
                if (_objects[i] != null) Destroy(_objects[i]);
            }

            for (int i = 0; i < _meshes.Count; i++)
            {
                if (_meshes[i] != null) Destroy(_meshes[i]);
            }

            for (int i = 0; i < _materials.Count; i++)
            {
                if (_materials[i] != null) Destroy(_materials[i]);
            }

            if (_terrainTexArray != null)
            {
                Destroy(_terrainTexArray);
                _terrainTexArray = null;
            }

            if (_shoreSdfTex != null)
            {
                Destroy(_shoreSdfTex);
                _shoreSdfTex = null;
            }

            if (_cloudNoiseTex != null)
            {
                Destroy(_cloudNoiseTex);
                _cloudNoiseTex = null;
            }

            if (_bakedPassableRT != null)
            {
                _bakedPassableRT.Release();
                Destroy(_bakedPassableRT);
                _bakedPassableRT = null;
            }

            if (_bakedBordersRT != null)
            {
                _bakedBordersRT.Release();
                Destroy(_bakedBordersRT);
                _bakedBordersRT = null;
            }

            _borderBakeMaterial = null;
            _outerSdf = null;
            _lakeSdfs.Clear();
            _lastEnclosedLakeMask = -1;
            _ownersDirty = true;

            _objects.Clear();
            _meshes.Clear();
            _materials.Clear();
        }
    }
}
