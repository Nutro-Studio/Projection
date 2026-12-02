using System;
using System.Collections.Generic;
using UnityEngine;

namespace Presentation.Map
{
    public enum SettlementTier
    {
        None = 0,
        Village = 1,
        Town = 2,
        City = 3
    }

    /// <summary>
    /// Pre-bakes pseudo-isometric gatherings of cuboids of varying heights
    /// to represent villages, towns, and capital cities on province nodes.
    /// </summary>
    public static class SettlementSpriteBaker
    {
        private const int TextureSize = 192;
        private const float PixelsPerUnit = 192f;

        private struct Cuboid
        {
            public float CenterX;
            public float CenterY;
            public float HalfW;
            public float HalfD;
            public float Height;
            public Color RoofColor;
            public Color LeftColor;
            public Color RightColor;
        }

        public static Sprite Bake(SettlementTier tier, int seed)
        {
            if (tier == SettlementTier.None) return null;

            var rng = new System.Random(seed);
            var cuboids = GenerateCuboids(tier, rng);

            // Painter's algorithm: back (higher Y) to front (lower Y)
            cuboids.Sort((a, b) => b.CenterY.CompareTo(a.CenterY));

            var pixels = new Color32[TextureSize * TextureSize];

            // Soft ground shadow pass first so shadows never cover front walls
            for (int i = 0; i < cuboids.Count; i++)
            {
                DrawGroundShadow(pixels, cuboids[i]);
            }

            // Rasterize cuboids back-to-front
            for (int i = 0; i < cuboids.Count; i++)
            {
                DrawIsometricCuboid(pixels, cuboids[i]);
            }

            var tex = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            tex.SetPixels32(pixels);
            tex.Apply(false, true);

            return Sprite.Create(
                tex,
                new Rect(0f, 0f, TextureSize, TextureSize),
                new Vector2(0.5f, 0.5f),
                PixelsPerUnit);
        }

        private static List<Cuboid> GenerateCuboids(SettlementTier tier, System.Random rng)
        {
            int count;
            float spreadRadius;
            float minW, maxW;
            float minH, maxH;
            float minGap;
            float footprintSepScale;
            float radialPow;

            switch (tier)
            {
                case SettlementTier.City:
                    count = rng.Next(16, 22);
                    spreadRadius = 62f;
                    minW = 6f;
                    maxW = 11f;
                    minH = 14f;
                    maxH = 42f;
                    minGap = 5.0f;
                    footprintSepScale = 1.20f;
                    radialPow = 0.55f;
                    break;
                case SettlementTier.Town:
                    count = rng.Next(9, 14);
                    spreadRadius = 52f;
                    minW = 6f;
                    maxW = 10.5f;
                    minH = 11f;
                    maxH = 26f;
                    minGap = 7.0f;
                    footprintSepScale = 1.25f;
                    radialPow = 0.55f;
                    break;
                default: // Village
                    count = rng.Next(4, 7);
                    spreadRadius = 44f;
                    minW = 5.5f;
                    maxW = 9f;
                    minH = 8f;
                    maxH = 16f;
                    minGap = 10.5f;
                    footprintSepScale = 1.35f;
                    radialPow = 0.50f;
                    break;
            }

            var list = new List<Cuboid>(count);
            float centerX = TextureSize * 0.5f;
            float centerY = TextureSize * 0.43f; // Slightly below center so tall roofs stay centered

            // City gets a prominent central keep/citadel
            if (tier == SettlementTier.City)
            {
                list.Add(CreateCuboid(
                    centerX + NextRange(rng, -4f, 4f),
                    centerY + NextRange(rng, -2f, 4f),
                    NextRange(rng, 11f, 14f),
                    NextRange(rng, 10f, 13f),
                    NextRange(rng, 38f, 48f),
                    tier,
                    isKeep: true,
                    rng));
            }

            int attempts = 0;
            while (list.Count < count && attempts < count * 24)
            {
                attempts++;
                float angle = NextRange(rng, 0f, Mathf.PI * 2f);
                float distFactor = Mathf.Pow(NextRange(rng, 0f, 1f), radialPow);
                float r = distFactor * spreadRadius;
                float cx = centerX + Mathf.Cos(angle) * r;
                float cy = centerY + Mathf.Sin(angle) * r * 0.68f; // Squashed vertically for iso ground plane

                float w = NextRange(rng, minW, maxW);
                float d = NextRange(rng, minW * 0.85f, maxW * 0.95f);

                // Taller buildings cluster nearer the center
                float heightBias = 1f - distFactor * 0.55f;
                float h = Mathf.Lerp(minH, maxH, NextRange(rng, 0f, 1f) * heightBias + NextRange(rng, 0f, 0.25f));
                h = Mathf.Clamp(h, minH, maxH);

                // Enforce minimum ground-plane distance (un-squashing Y so iso depth spacing matches horizontal)
                bool tooClose = false;
                for (int j = 0; j < list.Count; j++)
                {
                    float dx = list[j].CenterX - cx;
                    float dy = (list[j].CenterY - cy) / 0.68f;
                    float minSep = (list[j].HalfW + w) * footprintSepScale + minGap;
                    if (dx * dx + dy * dy < minSep * minSep)
                    {
                        tooClose = true;
                        break;
                    }
                }

                if (tooClose) continue;

                list.Add(CreateCuboid(cx, cy, w, d, h, tier, isKeep: false, rng));
            }

            return list;
        }

        private static Cuboid CreateCuboid(
            float cx,
            float cy,
            float halfW,
            float halfD,
            float height,
            SettlementTier tier,
            bool isKeep,
            System.Random rng)
        {
            // Medieval stone, timber-plaster, and terracotta/slate roof palette
            float wallTone = NextRange(rng, 0.72f, 0.88f);
            float warmShift = NextRange(rng, -0.04f, 0.05f);
            Color baseWall = new(
                Mathf.Clamp01(wallTone + warmShift),
                Mathf.Clamp01(wallTone * 0.96f),
                Mathf.Clamp01(wallTone * 0.88f - warmShift),
                1f);

            Color leftColor = baseWall * 0.92f;
            Color rightColor = baseWall * 0.62f;
            leftColor.a = 1f;
            rightColor.a = 1f;

            Color roofColor;
            if (isKeep)
            {
                roofColor = new Color(0.68f, 0.24f, 0.20f, 1f); // Rich crimson-terracotta citadel roof
            }
            else if (tier == SettlementTier.City)
            {
                double pick = rng.NextDouble();
                roofColor = pick < 0.45
                    ? new Color(0.66f, 0.30f, 0.22f, 1f) // Terracotta
                    : (pick < 0.80
                        ? new Color(0.36f, 0.42f, 0.50f, 1f) // Slate blue-grey
                        : new Color(0.76f, 0.64f, 0.36f, 1f)); // Gilded/ochre guild roof
            }
            else if (tier == SettlementTier.Town)
            {
                roofColor = rng.NextDouble() < 0.6
                    ? new Color(0.64f, 0.33f, 0.23f, 1f)
                    : new Color(0.42f, 0.44f, 0.48f, 1f);
            }
            else // Village: thatch & weathered wood/slate
            {
                roofColor = rng.NextDouble() < 0.65
                    ? new Color(0.68f, 0.56f, 0.34f, 1f)
                    : new Color(0.52f, 0.38f, 0.27f, 1f);
            }

            float shadeVar = NextRange(rng, 0.90f, 1.10f);
            roofColor.r = Mathf.Clamp01(roofColor.r * shadeVar);
            roofColor.g = Mathf.Clamp01(roofColor.g * shadeVar);
            roofColor.b = Mathf.Clamp01(roofColor.b * shadeVar);

            return new Cuboid
            {
                CenterX = cx,
                CenterY = cy,
                HalfW = halfW,
                HalfD = halfD,
                Height = height,
                RoofColor = roofColor,
                LeftColor = leftColor,
                RightColor = rightColor
            };
        }

        private static void DrawGroundShadow(Color32[] pixels, Cuboid c)
        {
            // 2:1 pseudo-isometric footprint + slight cast offset
            const float cosIso = 0.8944f;
            const float sinIso = 0.4472f;

            Vector2 ax = new Vector2(cosIso, sinIso) * c.HalfW;
            Vector2 ad = new Vector2(-cosIso, sinIso) * c.HalfD;
            Vector2 center = new(c.CenterX + c.Height * 0.16f, c.CenterY - c.Height * 0.08f);

            Vector2 bN = center + ax + ad;
            Vector2 bE = center + ax - ad;
            Vector2 bS = center - ax - ad;
            Vector2 bW = center - ax + ad;

            Color shadowCol = new(0.06f, 0.05f, 0.04f, 0.28f);
            FillQuad(pixels, bN, bE, bS, bW, shadowCol);
        }

        private static void DrawIsometricCuboid(Color32[] pixels, Cuboid c)
        {
            const float cosIso = 0.8944f;
            const float sinIso = 0.4472f;

            Vector2 ax = new Vector2(cosIso, sinIso) * c.HalfW;
            Vector2 ad = new Vector2(-cosIso, sinIso) * c.HalfD;
            Vector2 baseCenter = new(c.CenterX, c.CenterY);
            Vector2 up = new(0f, c.Height);

            // Base corners: Back (N), Right (E), Front (S), Left (W)
            Vector2 bN = baseCenter + ax + ad;
            Vector2 bE = baseCenter + ax - ad;
            Vector2 bS = baseCenter - ax - ad;
            Vector2 bW = baseCenter - ax + ad;

            // Top corners
            Vector2 tN = bN + up;
            Vector2 tE = bE + up;
            Vector2 tS = bS + up;
            Vector2 tW = bW + up;

            // Left-front face (W -> S)
            FillQuad(pixels, tW, tS, bS, bW, c.LeftColor);
            // Right-front face (S -> E)
            FillQuad(pixels, tS, tE, bE, bS, c.RightColor);
            // Top roof face (N -> E -> S -> W)
            FillQuad(pixels, tN, tE, tS, tW, c.RoofColor);

            // Crisp dark outline for silhouette separation
            Color outline = new(0.14f, 0.11f, 0.09f, 0.85f);
            DrawLine(pixels, tN, tE, outline);
            DrawLine(pixels, tE, tS, outline);
            DrawLine(pixels, tS, tW, outline);
            DrawLine(pixels, tW, tN, outline);
            DrawLine(pixels, tW, bW, outline);
            DrawLine(pixels, tS, bS, new Color(0.14f, 0.11f, 0.09f, 0.45f));
            DrawLine(pixels, tE, bE, outline);
            DrawLine(pixels, bW, bS, outline);
            DrawLine(pixels, bS, bE, outline);
        }

        private static void FillQuad(Color32[] pixels, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, Color col)
        {
            FillTriangle(pixels, p0, p1, p2, col);
            FillTriangle(pixels, p0, p2, p3, col);
        }

        private static void FillTriangle(Color32[] pixels, Vector2 a, Vector2 b, Vector2 c, Color col)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x))));
            int maxX = Mathf.Min(TextureSize - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))));
            int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y))));
            int maxY = Mathf.Min(TextureSize - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));

            float area = Edge(a, b, c);
            if (Mathf.Abs(area) < 1e-4f) return;
            float sign = area > 0f ? 1f : -1f;

            for (int y = minY; y <= maxY; y++)
            {
                float py = y + 0.5f;
                for (int x = minX; x <= maxX; x++)
                {
                    float px = x + 0.5f;
                    var p = new Vector2(px, py);
                    if (Edge(a, b, p) * sign >= -0.05f
                        && Edge(b, c, p) * sign >= -0.05f
                        && Edge(c, a, p) * sign >= -0.05f)
                    {
                        BlendPixel(pixels, y * TextureSize + x, col);
                    }
                }
            }
        }

        private static void DrawLine(Color32[] pixels, Vector2 a, Vector2 b, Color col)
        {
            float dist = Vector2.Distance(a, b);
            int steps = Mathf.Max(1, Mathf.CeilToInt(dist * 1.5f));
            for (int i = 0; i <= steps; i++)
            {
                Vector2 p = Vector2.Lerp(a, b, (float)i / steps);
                int x = Mathf.RoundToInt(p.x);
                int y = Mathf.RoundToInt(p.y);
                if (x >= 0 && x < TextureSize && y >= 0 && y < TextureSize)
                {
                    BlendPixel(pixels, y * TextureSize + x, col);
                }
            }
        }

        private static void BlendPixel(Color32[] pixels, int idx, Color src)
        {
            if (src.a >= 0.99f)
            {
                pixels[idx] = src;
                return;
            }

            Color dst = pixels[idx];
            float outA = src.a + dst.a * (1f - src.a);
            if (outA <= 1e-4f) return;

            float r = (src.r * src.a + dst.r * dst.a * (1f - src.a)) / outA;
            float g = (src.g * src.a + dst.g * dst.a * (1f - src.a)) / outA;
            float b = (src.b * src.a + dst.b * dst.a * (1f - src.a)) / outA;
            pixels[idx] = new Color(r, g, b, outA);
        }

        private static float Edge(Vector2 a, Vector2 b, Vector2 p) =>
            (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);

        private static float NextRange(System.Random rng, float min, float max) =>
            min + (float)rng.NextDouble() * (max - min);
    }
}
