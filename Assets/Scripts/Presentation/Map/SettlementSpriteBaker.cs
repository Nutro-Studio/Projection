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
    /// to represent villages, towns, capital cities, and faction landmarks (forts, churches, trading posts).
    /// </summary>
    public static class SettlementSpriteBaker
    {
        private const int DesignSize = 192;
        private const float RenderScale = 2f;
        private const int TextureSize = 384;
        private const float PixelsPerUnit = 192f;
        private const float CosIso = 0.8944f;
        private const float SinIso = 0.4472f;

        private enum CuboidKind
        {
            Generic = 0,
            Fort = 1,
            Church = 2,
            TradingPost = 3
        }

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
            public CuboidKind Kind;
        }

        public static Sprite Bake(
            SettlementTier tier,
            int seed,
            bool hasFort = false,
            bool hasChurch = false,
            bool hasTradingPost = false)
        {
            if (tier == SettlementTier.None && !hasFort && !hasChurch && !hasTradingPost)
            {
                return null;
            }

            var rng = new System.Random(seed);
            var cuboids = GenerateCuboids(tier, hasFort, hasChurch, hasTradingPost, rng);

            // Painter's algorithm: back (higher Y) to front (lower Y)
            cuboids.Sort((a, b) => b.CenterY.CompareTo(a.CenterY));

            var pixels = new Color32[TextureSize * TextureSize];

            // Soft ground shadow pass first so shadows never cover front walls
            for (int i = 0; i < cuboids.Count; i++)
            {
                DrawGroundShadow(pixels, cuboids[i]);
            }

            // Rasterize cuboids and landmark details back-to-front
            for (int i = 0; i < cuboids.Count; i++)
            {
                DrawCuboidAndDetails(pixels, cuboids[i]);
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

        private static List<Cuboid> GenerateCuboids(
            SettlementTier tier,
            bool hasFort,
            bool hasChurch,
            bool hasTradingPost,
            System.Random rng)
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
                case SettlementTier.Village:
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
                default: // Neutral province with only faction buildings
                    count = 0;
                    spreadRadius = 32f;
                    minW = 6f;
                    maxW = 9f;
                    minH = 10f;
                    maxH = 16f;
                    minGap = 8.0f;
                    footprintSepScale = 1.25f;
                    radialPow = 0.50f;
                    break;
            }

            var list = new List<Cuboid>(count + 3);
            float centerX = DesignSize * 0.5f;
            float centerY = DesignSize * 0.43f;

            // Place faction landmarks first so they are prominent and never crowded out
            if (hasFort)
            {
                Vector2 pos = FindLandmarkPosition(list, centerX, centerY, 0f, 16f, 12f, 6f, rng);
                list.Add(CreateLandmarkCuboid(pos.x, pos.y, CuboidKind.Fort));
            }

            if (hasChurch)
            {
                Vector2 pos = FindLandmarkPosition(list, centerX, centerY, 2.2f, 20f, 10f, 6f, rng);
                list.Add(CreateLandmarkCuboid(pos.x, pos.y, CuboidKind.Church));
            }

            if (hasTradingPost)
            {
                Vector2 pos = FindLandmarkPosition(list, centerX, centerY, 4.4f, 22f, 11f, 6f, rng);
                list.Add(CreateLandmarkCuboid(pos.x, pos.y, CuboidKind.TradingPost));
            }

            // City gets a generic central keep only if it doesn't already have a Fort or Church
            if (tier == SettlementTier.City && !hasFort && !hasChurch)
            {
                list.Add(CreateGenericCuboid(
                    centerX + NextRange(rng, -4f, 4f),
                    centerY + NextRange(rng, -2f, 4f),
                    NextRange(rng, 11f, 14f),
                    NextRange(rng, 10f, 13f),
                    NextRange(rng, 38f, 48f),
                    tier,
                    isKeep: true,
                    rng));
            }

            int targetTotal = count + (tier == SettlementTier.None ? list.Count : 0);
            int attempts = 0;
            while (list.Count < targetTotal && attempts < count * 24)
            {
                attempts++;
                float angle = NextRange(rng, 0f, Mathf.PI * 2f);
                float distFactor = Mathf.Pow(NextRange(rng, 0f, 1f), radialPow);
                float r = distFactor * spreadRadius;
                float cx = centerX + Mathf.Cos(angle) * r;
                float cy = centerY + Mathf.Sin(angle) * r * 0.68f;

                float w = NextRange(rng, minW, maxW);
                float d = NextRange(rng, minW * 0.85f, maxW * 0.95f);

                float heightBias = 1f - distFactor * 0.55f;
                float h = Mathf.Lerp(minH, maxH, NextRange(rng, 0f, 1f) * heightBias + NextRange(rng, 0f, 0.25f));
                h = Mathf.Clamp(h, minH, maxH);

                if (IsTooClose(list, cx, cy, w, footprintSepScale, minGap)) continue;

                list.Add(CreateGenericCuboid(cx, cy, w, d, h, tier, isKeep: false, rng));
            }

            return list;
        }

        private static Vector2 FindLandmarkPosition(
            List<Cuboid> existing,
            float centerX,
            float centerY,
            float preferredAngle,
            float preferredRadius,
            float halfW,
            float minGap,
            System.Random rng)
        {
            if (existing.Count == 0)
            {
                return new Vector2(
                    centerX + NextRange(rng, -6f, 6f),
                    centerY + NextRange(rng, -4f, 4f));
            }

            for (int i = 0; i < 32; i++)
            {
                float angle = preferredAngle + i * 0.65f + NextRange(rng, -0.2f, 0.2f);
                float r = preferredRadius + (i / 6) * 6f;
                float cx = centerX + Mathf.Cos(angle) * r;
                float cy = centerY + Mathf.Sin(angle) * r * 0.68f;

                if (!IsTooClose(existing, cx, cy, halfW, 1.2f, minGap))
                {
                    return new Vector2(cx, cy);
                }
            }

            return new Vector2(
                centerX + Mathf.Cos(preferredAngle) * preferredRadius,
                centerY + Mathf.Sin(preferredAngle) * preferredRadius * 0.68f);
        }

        private static bool IsTooClose(
            List<Cuboid> existing,
            float cx,
            float cy,
            float halfW,
            float footprintSepScale,
            float minGap)
        {
            for (int j = 0; j < existing.Count; j++)
            {
                float dx = existing[j].CenterX - cx;
                float dy = (existing[j].CenterY - cy) / 0.68f;
                float minSep = (existing[j].HalfW + halfW) * footprintSepScale + minGap;
                if (dx * dx + dy * dy < minSep * minSep)
                {
                    return true;
                }
            }

            return false;
        }

        private static Cuboid CreateLandmarkCuboid(float cx, float cy, CuboidKind kind)
        {
            switch (kind)
            {
                case CuboidKind.Fort:
                    return new Cuboid
                    {
                        CenterX = cx,
                        CenterY = cy,
                        HalfW = 13.5f,
                        HalfD = 13.5f,
                        Height = 24f,
                        RoofColor = new Color(0.45f, 0.48f, 0.54f, 1f),  // Stone battlement deck
                        LeftColor = new Color(0.60f, 0.63f, 0.68f, 1f),  // Lit castle stone
                        RightColor = new Color(0.38f, 0.41f, 0.47f, 1f), // Shaded castle stone
                        Kind = CuboidKind.Fort
                    };
                case CuboidKind.Church:
                    return new Cuboid
                    {
                        CenterX = cx,
                        CenterY = cy,
                        HalfW = 10.5f,
                        HalfD = 13.5f,
                        Height = 22f,
                        RoofColor = new Color(0.24f, 0.37f, 0.62f, 1f),  // Royal-blue slate nave roof
                        LeftColor = new Color(0.92f, 0.89f, 0.82f, 1f),  // Bright ivory limestone
                        RightColor = new Color(0.68f, 0.65f, 0.59f, 1f), // Shaded limestone
                        Kind = CuboidKind.Church
                    };
                default: // TradingPost
                    return new Cuboid
                    {
                        CenterX = cx,
                        CenterY = cy,
                        HalfW = 13f,
                        HalfD = 10f,
                        Height = 17f,
                        RoofColor = new Color(0.84f, 0.64f, 0.22f, 1f),  // Warm guild-gold roof
                        LeftColor = new Color(0.82f, 0.72f, 0.55f, 1f),  // Timber & sandstone
                        RightColor = new Color(0.56f, 0.47f, 0.34f, 1f), // Shaded timber
                        Kind = CuboidKind.TradingPost
                    };
            }
        }

        private static Cuboid CreateGenericCuboid(
            float cx,
            float cy,
            float halfW,
            float halfD,
            float height,
            SettlementTier tier,
            bool isKeep,
            System.Random rng)
        {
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
                roofColor = new Color(0.68f, 0.24f, 0.20f, 1f);
            }
            else if (tier == SettlementTier.City)
            {
                double pick = rng.NextDouble();
                roofColor = pick < 0.45
                    ? new Color(0.66f, 0.30f, 0.22f, 1f)
                    : (pick < 0.80
                        ? new Color(0.36f, 0.42f, 0.50f, 1f)
                        : new Color(0.76f, 0.64f, 0.36f, 1f));
            }
            else if (tier == SettlementTier.Town)
            {
                roofColor = rng.NextDouble() < 0.6
                    ? new Color(0.64f, 0.33f, 0.23f, 1f)
                    : new Color(0.42f, 0.44f, 0.48f, 1f);
            }
            else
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
                RightColor = rightColor,
                Kind = CuboidKind.Generic
            };
        }

        private static void DrawGroundShadow(Color32[] pixels, Cuboid c)
        {
            Vector2 ax = new Vector2(CosIso, SinIso) * c.HalfW;
            Vector2 ad = new Vector2(-CosIso, SinIso) * c.HalfD;
            Vector2 center = new(c.CenterX + c.Height * 0.16f, c.CenterY - c.Height * 0.08f);

            Vector2 bN = center + ax + ad;
            Vector2 bE = center + ax - ad;
            Vector2 bS = center - ax - ad;
            Vector2 bW = center - ax + ad;

            FillQuad(pixels, bN, bE, bS, bW, new Color(0.06f, 0.05f, 0.04f, 0.28f));
        }

        private static void DrawCuboidAndDetails(Color32[] pixels, Cuboid c)
        {
            switch (c.Kind)
            {
                case CuboidKind.Fort:
                    DrawFort(pixels, c);
                    break;
                case CuboidKind.Church:
                    DrawChurch(pixels, c);
                    break;
                case CuboidKind.TradingPost:
                    DrawTradingPost(pixels, c);
                    break;
                default:
                    DrawCuboidBox(pixels, c.CenterX, c.CenterY, c.HalfW, c.HalfD, c.Height, c.RoofColor, c.LeftColor, c.RightColor);
                    break;
            }
        }

        private static void DrawFort(Color32[] pixels, Cuboid c)
        {
            // Main bastion base
            DrawCuboidBox(pixels, c.CenterX, c.CenterY, c.HalfW, c.HalfD, c.Height, c.RoofColor, c.LeftColor, c.RightColor);

            // 4 corner crenellated turrets (back-to-front: N, W/E, S)
            float tw = 4.0f;
            float th = 9.0f;
            Color tRoof = new(0.55f, 0.58f, 0.64f, 1f);
            Color tLeft = c.LeftColor * 1.06f;
            Color tRight = c.RightColor * 1.05f;
            tLeft.a = 1f;
            tRight.a = 1f;

            Vector2 ax = new Vector2(CosIso, SinIso) * (c.HalfW - tw * 0.8f);
            Vector2 ad = new Vector2(-CosIso, SinIso) * (c.HalfD - tw * 0.8f);
            Vector2 topCenter = new(c.CenterX, c.CenterY + c.Height);

            Vector2[] turretBases =
            {
                topCenter + ax + ad, // North (back)
                topCenter - ax + ad, // West
                topCenter + ax - ad, // East
                topCenter - ax - ad  // South (front)
            };

            for (int i = 0; i < turretBases.Length; i++)
            {
                DrawCuboidBox(pixels, turretBases[i].x, turretBases[i].y, tw, tw, th, tRoof, tLeft, tRight);
            }

            // Central raised donjon keep + crimson pennant banner
            DrawCuboidBox(pixels, c.CenterX, c.CenterY + c.Height, 6.0f, 6.0f, 14f,
                new Color(0.58f, 0.24f, 0.22f, 1f), tLeft, tRight);

            Vector2 flagBase = new(c.CenterX, c.CenterY + c.Height + 14f);
            Vector2 flagTop = flagBase + new Vector2(0f, 12f);
            DrawLine(pixels, flagBase, flagTop, new Color(0.18f, 0.14f, 0.10f, 1f));
            FillTriangle(pixels, flagTop, flagTop + new Vector2(9f, -3f), flagTop + new Vector2(0f, -6f),
                new Color(0.84f, 0.20f, 0.18f, 1f));
        }

        private static void DrawChurch(Color32[] pixels, Cuboid c)
        {
            // Main ivory limestone nave
            DrawCuboidBox(pixels, c.CenterX, c.CenterY, c.HalfW, c.HalfD, c.Height, c.RoofColor, c.LeftColor, c.RightColor);

            // Tall slender bell-tower steeple rising from the back-center of the nave
            Vector2 towerPos = new(c.CenterX - 2f, c.CenterY + c.Height - 1f);
            DrawCuboidBox(pixels, towerPos.x, towerPos.y, 5.2f, 5.2f, 24f,
                new Color(0.30f, 0.46f, 0.74f, 1f), c.LeftColor, c.RightColor);

            // Pointed spire pyramid on top of the bell-tower
            Vector2 spireBase = towerPos + new Vector2(0f, 24f);
            Vector2 spirePeak = spireBase + new Vector2(0f, 14f);
            Vector2 ax = new Vector2(CosIso, SinIso) * 5.2f;
            Vector2 ad = new Vector2(-CosIso, SinIso) * 5.2f;
            Vector2 sW = spireBase - ax + ad;
            Vector2 sS = spireBase - ax - ad;
            Vector2 sE = spireBase + ax - ad;

            FillTriangle(pixels, spirePeak, sW, sS, new Color(0.34f, 0.50f, 0.80f, 1f));
            FillTriangle(pixels, spirePeak, sS, sE, new Color(0.20f, 0.32f, 0.56f, 1f));
            Color outline = new(0.14f, 0.11f, 0.09f, 0.85f);
            DrawLine(pixels, spirePeak, sW, outline);
            DrawLine(pixels, spirePeak, sS, outline);
            DrawLine(pixels, spirePeak, sE, outline);

            // Golden cross at the spire peak
            Color gold = new(0.96f, 0.82f, 0.28f, 1f);
            DrawLine(pixels, spirePeak, spirePeak + new Vector2(0f, 9f), gold);
            DrawLine(pixels, spirePeak + new Vector2(-3.5f, 6f), spirePeak + new Vector2(3.5f, 6f), gold);
        }

        private static void DrawTradingPost(Color32[] pixels, Cuboid c)
        {
            // Main merchant warehouse cuboid
            DrawCuboidBox(pixels, c.CenterX, c.CenterY, c.HalfW, c.HalfD, c.Height, c.RoofColor, c.LeftColor, c.RightColor);

            // Front colorful striped market awning / stall (gold & teal)
            Vector2 stallPos = new(c.CenterX - 5f, c.CenterY - 8f);
            DrawCuboidBox(pixels, stallPos.x, stallPos.y, 7.5f, 5.5f, 8f,
                new Color(0.18f, 0.66f, 0.64f, 1f),
                new Color(0.92f, 0.84f, 0.64f, 1f),
                new Color(0.74f, 0.62f, 0.44f, 1f));

            // Small stacked cargo crate cuboids beside the stall
            DrawCuboidBox(pixels, c.CenterX + 8f, c.CenterY - 7f, 4.0f, 4.0f, 6f,
                new Color(0.76f, 0.54f, 0.28f, 1f),
                new Color(0.68f, 0.46f, 0.22f, 1f),
                new Color(0.50f, 0.34f, 0.16f, 1f));
        }

        private static void DrawCuboidBox(
            Color32[] pixels,
            float cx,
            float cy,
            float halfW,
            float halfD,
            float height,
            Color roofColor,
            Color leftColor,
            Color rightColor)
        {
            Vector2 ax = new Vector2(CosIso, SinIso) * halfW;
            Vector2 ad = new Vector2(-CosIso, SinIso) * halfD;
            Vector2 baseCenter = new(cx, cy);
            Vector2 up = new(0f, height);

            Vector2 bN = baseCenter + ax + ad;
            Vector2 bE = baseCenter + ax - ad;
            Vector2 bS = baseCenter - ax - ad;
            Vector2 bW = baseCenter - ax + ad;

            Vector2 tN = bN + up;
            Vector2 tE = bE + up;
            Vector2 tS = bS + up;
            Vector2 tW = bW + up;

            FillQuad(pixels, tW, tS, bS, bW, leftColor);
            FillQuad(pixels, tS, tE, bE, bS, rightColor);
            FillQuad(pixels, tN, tE, tS, tW, roofColor);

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
            a *= RenderScale;
            b *= RenderScale;
            c *= RenderScale;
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
            a *= RenderScale;
            b *= RenderScale;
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
