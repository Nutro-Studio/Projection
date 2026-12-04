using Core.Combat;
using UnityEngine;

namespace Presentation.Map
{
    /// <summary>
    /// Pre-bakes pseudo-isometric unit sprites (Military, Missionary, Trader)
    /// tinted with the owning player's color so units stand out from settlements and each other.
    /// </summary>
    public static class UnitSpriteBaker
    {
        private const int DesignSize = 96;
        private const float RenderScale = 2f;
        private const int TextureSize = 192;
        private const float PixelsPerUnit = 42f;
        private const float CosIso = 0.8944f;
        private const float SinIso = 0.4472f;

        private static readonly Color OutlineColor = new(0.10f, 0.08f, 0.07f, 0.95f);

        public static Sprite Bake(UnitType unitType, Color ownerColor)
        {
            var pixels = new Color32[TextureSize * TextureSize];
            float cx = DesignSize * 0.5f;
            float baseY = 18f;

            // Player-colored pseudo-isometric plinth base so ownership is immediately readable
            Color plinthTop = Color.Lerp(ownerColor, Color.white, 0.18f);
            Color plinthLeft = ownerColor * 0.85f;
            Color plinthRight = ownerColor * 0.58f;
            plinthTop.a = 1f;
            plinthLeft.a = 1f;
            plinthRight.a = 1f;
            DrawIsoBox(pixels, cx, baseY, 17f, 17f, 5f, plinthTop, plinthLeft, plinthRight);

            float standY = baseY + 5f;
            switch (unitType)
            {
                case UnitType.RegularMilitary:
                    DrawMilitaryUnit(pixels, cx, standY, ownerColor);
                    break;
                case UnitType.Missionary:
                    DrawMissionaryUnit(pixels, cx, standY, ownerColor);
                    break;
                case UnitType.Trader:
                    DrawTraderUnit(pixels, cx, standY, ownerColor);
                    break;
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

        private static void DrawMilitaryUnit(Color32[] pixels, float cx, float baseY, Color ownerColor)
        {
            // Armored steel torso
            Color steelTop = new(0.84f, 0.88f, 0.93f, 1f);
            Color steelLeft = new(0.72f, 0.77f, 0.84f, 1f);
            Color steelRight = new(0.46f, 0.51f, 0.58f, 1f);

            // Legs / greaves
            DrawIsoBox(pixels, cx - 3f, baseY, 4f, 4f, 10f, steelTop, steelLeft, steelRight);
            DrawIsoBox(pixels, cx + 4f, baseY + 2f, 4f, 4f, 10f, steelTop, steelLeft, steelRight);

            // Broad armored chestplate + player-colored surcoat trim
            Color surcoatLeft = Color.Lerp(ownerColor, steelLeft, 0.25f);
            Color surcoatRight = Color.Lerp(ownerColor * 0.65f, steelRight, 0.25f);
            surcoatLeft.a = 1f;
            surcoatRight.a = 1f;
            DrawIsoBox(pixels, cx, baseY + 10f, 8.5f, 7f, 16f, steelTop, surcoatLeft, surcoatRight);

            // Visored great-helm
            DrawIsoBox(pixels, cx, baseY + 26f, 6f, 6f, 11f, steelTop, steelLeft, steelRight);
            // Dark visor slit
            DrawLine(pixels, new Vector2(cx - 4f, baseY + 31f), new Vector2(cx, baseY + 29f), OutlineColor);

            // Tall player-colored kite shield on the front-left
            Color shieldTop = Color.Lerp(ownerColor, Color.white, 0.25f);
            Color shieldLeft = ownerColor;
            Color shieldRight = ownerColor * 0.7f;
            shieldTop.a = 1f;
            shieldRight.a = 1f;
            DrawIsoBox(pixels, cx - 8f, baseY + 6f, 3.5f, 8f, 20f, shieldTop, shieldLeft, shieldRight);

            // Tall spear/lance on the right with fluttering player pennant
            Vector2 spearBase = new(cx + 10f, baseY + 3f);
            Vector2 spearTip = new(cx + 10f, baseY + 52f);
            DrawThickLine(pixels, spearBase, spearTip, new Color(0.45f, 0.30f, 0.16f, 1f), 1.4f);
            FillTriangle(
                pixels,
                spearTip,
                spearTip + new Vector2(-2.5f, -6f),
                spearTip + new Vector2(2.5f, -6f),
                steelTop);
            FillTriangle(
                pixels,
                spearTip + new Vector2(0f, -6f),
                spearTip + new Vector2(12f, -10f),
                spearTip + new Vector2(0f, -15f),
                ownerColor);
        }

        private static void DrawMissionaryUnit(Color32[] pixels, float cx, float baseY, Color ownerColor)
        {
            // Tall ivory/cream clerical robe
            Color robeTop = new(0.96f, 0.93f, 0.85f, 1f);
            Color robeLeft = new(0.91f, 0.87f, 0.78f, 1f);
            Color robeRight = new(0.68f, 0.64f, 0.56f, 1f);
            DrawIsoBox(pixels, cx - 1f, baseY, 8.5f, 8.5f, 24f, robeTop, robeLeft, robeRight);

            // Player-colored liturgical stole / sash across the front
            Color stoleTop = Color.Lerp(ownerColor, Color.white, 0.2f);
            Color stoleLeft = ownerColor;
            Color stoleRight = ownerColor * 0.7f;
            stoleTop.a = 1f;
            stoleRight.a = 1f;
            DrawIsoBox(pixels, cx - 1f, baseY + 14f, 9f, 9f, 6f, stoleTop, stoleLeft, stoleRight);

            // Hooded head
            DrawIsoBox(pixels, cx - 1f, baseY + 24f, 5.5f, 5.5f, 10f, stoleTop, robeLeft, robeRight);

            // Tall golden cross staff held on the right
            Color gold = new(0.96f, 0.80f, 0.24f, 1f);
            Color wood = new(0.52f, 0.34f, 0.18f, 1f);
            Vector2 staffBase = new(cx + 10f, baseY + 2f);
            Vector2 staffTop = new(cx + 10f, baseY + 46f);
            DrawThickLine(pixels, staffBase, staffTop, wood, 1.4f);

            // Crossbar & halo-top
            DrawThickLine(pixels, staffTop + new Vector2(0f, -4f), staffTop + new Vector2(0f, 8f), gold, 1.6f);
            DrawThickLine(pixels, staffTop + new Vector2(-5.5f, 2.5f), staffTop + new Vector2(5.5f, 2.5f), gold, 1.6f);
        }

        private static void DrawTraderUnit(Color32[] pixels, float cx, float baseY, Color ownerColor)
        {
            // Wooden cart wheels (front-left and front-right)
            Color wheelCol = new(0.34f, 0.22f, 0.12f, 1f);
            DrawIsoBox(pixels, cx - 9f, baseY - 2f, 3.5f, 3.5f, 7f, wheelCol, wheelCol, wheelCol * 0.8f);
            DrawIsoBox(pixels, cx + 6f, baseY + 2f, 3.5f, 3.5f, 7f, wheelCol, wheelCol, wheelCol * 0.8f);

            // Wide oak wagon bed
            Color woodTop = new(0.68f, 0.48f, 0.26f, 1f);
            Color woodLeft = new(0.58f, 0.39f, 0.20f, 1f);
            Color woodRight = new(0.40f, 0.27f, 0.14f, 1f);
            DrawIsoBox(pixels, cx, baseY + 4f, 13f, 9.5f, 8f, woodTop, woodLeft, woodRight);

            // Covered merchant canopy (player-colored canvas with bright trim)
            Color canopyTop = Color.Lerp(ownerColor, Color.white, 0.28f);
            Color canopyLeft = ownerColor;
            Color canopyRight = ownerColor * 0.68f;
            canopyTop.a = 1f;
            canopyRight.a = 1f;
            DrawIsoBox(pixels, cx - 2f, baseY + 12f, 10.5f, 8.5f, 13f, canopyTop, canopyLeft, canopyRight);

            // Raised central canopy ridge
            DrawIsoBox(pixels, cx - 2f, baseY + 25f, 7f, 6.5f, 4.5f,
                Color.Lerp(canopyTop, Color.white, 0.25f), canopyTop, canopyLeft);

            // Stacked golden coin/cargo chests on the rear/front-right of the wagon
            Color goldTop = new(0.98f, 0.84f, 0.28f, 1f);
            Color goldLeft = new(0.86f, 0.68f, 0.18f, 1f);
            Color goldRight = new(0.64f, 0.48f, 0.12f, 1f);
            DrawIsoBox(pixels, cx + 9f, baseY + 11f, 5f, 5f, 7f, goldTop, goldLeft, goldRight);
        }

        private static void DrawIsoBox(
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

            DrawLine(pixels, tN, tE, OutlineColor);
            DrawLine(pixels, tE, tS, OutlineColor);
            DrawLine(pixels, tS, tW, OutlineColor);
            DrawLine(pixels, tW, tN, OutlineColor);
            DrawLine(pixels, tW, bW, OutlineColor);
            DrawLine(pixels, tS, bS, new Color(OutlineColor.r, OutlineColor.g, OutlineColor.b, 0.55f));
            DrawLine(pixels, tE, bE, OutlineColor);
            DrawLine(pixels, bW, bS, OutlineColor);
            DrawLine(pixels, bS, bE, OutlineColor);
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

        private static void DrawThickLine(Color32[] pixels, Vector2 a, Vector2 b, Color col, float radius)
        {
            a *= RenderScale;
            b *= RenderScale;
            radius *= RenderScale;
            float dist = Vector2.Distance(a, b);
            int steps = Mathf.Max(1, Mathf.CeilToInt(dist * 2f));
            int rInt = Mathf.CeilToInt(radius);
            for (int i = 0; i <= steps; i++)
            {
                Vector2 p = Vector2.Lerp(a, b, (float)i / steps);
                int cx = Mathf.RoundToInt(p.x);
                int cy = Mathf.RoundToInt(p.y);
                for (int dy = -rInt; dy <= rInt; dy++)
                {
                    for (int dx = -rInt; dx <= rInt; dx++)
                    {
                        if (dx * dx + dy * dy > radius * radius) continue;
                        int x = cx + dx;
                        int y = cy + dy;
                        if (x >= 0 && x < TextureSize && y >= 0 && y < TextureSize)
                        {
                            BlendPixel(pixels, y * TextureSize + x, col);
                        }
                    }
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
    }
}
