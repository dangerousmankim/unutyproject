using UnityEngine;

/// <summary>
/// 게임 전체(오프닝 화면, 일시정지, 체력바, 잔탄, 자막, 남은 적, CLEAR/사망 화면, AAR)에서
/// 통일된 모던 전술 글래스(Rounded Dark Glass + 1px Rim + Drop Shadow) UI를 그리기 위한 공용 스킨 유틸.
/// </summary>
public static class TacticalUiSkin
{
    public static readonly Color GlassDark = new Color(0.055f, 0.075f, 0.095f, 0.78f);
    public static readonly Color GlassDeep = new Color(0.04f, 0.058f, 0.075f, 0.90f);
    public static readonly Color GlassHover = new Color(0.11f, 0.16f, 0.20f, 0.92f);
    public static readonly Color RimSubtle = new Color(1f, 1f, 1f, 0.11f);
    public static readonly Color RimBright = new Color(1f, 1f, 1f, 0.24f);
    public static readonly Color TextPrimary = new Color(0.94f, 0.96f, 0.97f, 0.98f);
    public static readonly Color TextMuted = new Color(0.60f, 0.68f, 0.73f, 0.90f);
    public static readonly Color AccentMint = new Color(0.30f, 0.85f, 0.67f, 1f);
    public static readonly Color AccentAmber = new Color(0.94f, 0.71f, 0.28f, 1f);
    public static readonly Color AccentCoral = new Color(0.92f, 0.32f, 0.32f, 1f);
    public static readonly Color AccentBlue = new Color(0.45f, 0.74f, 0.96f, 1f);

    private static Texture2D _roundedFillTex;
    private static Texture2D _roundedBorderTex;
    private static Texture2D _softShadowTex;
    private static Texture2D _pillTex;
    private static Texture2D _radialVignetteTex;
    private static Texture2D _damageArcTex;
    private static GUIStyle _roundedFillStyle;
    private static GUIStyle _roundedBorderStyle;
    private static GUIStyle _softShadowStyle;
    private static GUIStyle _pillStyle;

    private static void EnsureAssets()
    {
        if (_roundedFillTex == null)
        {
            _roundedFillTex = CreateRoundedRectTexture(48, 48, 10, false);
            _roundedFillStyle = new GUIStyle
            {
                normal = { background = _roundedFillTex },
                border = new RectOffset(12, 12, 12, 12)
            };
        }

        if (_roundedBorderTex == null)
        {
            _roundedBorderTex = CreateRoundedRectTexture(48, 48, 10, true);
            _roundedBorderStyle = new GUIStyle
            {
                normal = { background = _roundedBorderTex },
                border = new RectOffset(12, 12, 12, 12)
            };
        }

        if (_softShadowTex == null)
        {
            _softShadowTex = CreateSoftShadowTexture(64, 64, 14);
            _softShadowStyle = new GUIStyle
            {
                normal = { background = _softShadowTex },
                border = new RectOffset(18, 18, 18, 18)
            };
        }

        if (_pillTex == null)
        {
            _pillTex = CreateRoundedRectTexture(32, 32, 15, false);
            _pillStyle = new GUIStyle
            {
                normal = { background = _pillTex },
                border = new RectOffset(15, 15, 15, 15)
            };
        }

        if (_radialVignetteTex == null)
        {
            _radialVignetteTex = CreateRadialVignetteTexture(256);
        }

        if (_damageArcTex == null)
        {
            _damageArcTex = CreateDamageArcTexture(160);
        }
    }

    /// <summary>
    /// 화면 중앙 크로스헤어 주변에 피격 방향을 가리키는 부드러운 곡선 호(Arc) 텍스처 생성 (상단 12시 방향 기준).
    /// </summary>
    private static Texture2D CreateDamageArcTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        Color[] pixels = new Color[size * size];
        float half = (size - 1) * 0.5f;
        float rCenter = 0.80f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                // Unity Texture2D의 y=size-1이 화면 상단(12시)
                float nx = (x - half) / half;
                float ny = (y - half) / half;
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                // 12시 방향(+Y) 기준 각도 (라디안)
                float ang = Mathf.Abs(Mathf.Atan2(nx, ny));
                float maxAng = 28f * Mathf.Deg2Rad;

                if (ang > maxAng)
                {
                    pixels[y * size + x] = Color.clear;
                    continue;
                }

                float angT = 1f - (ang / maxAng);
                float angFalloff = Mathf.SmoothStep(0f, 1f, angT);
                // 중앙이 살짝 더 두껍고 양 끝이 날렵하게 가늘어지는 테이퍼드 호
                float halfThick = Mathf.Lerp(0.012f, 0.058f, angFalloff);
                float radialDist = Mathf.Abs(r - rCenter);

                float core = Mathf.Clamp01(1f - radialDist / Mathf.Max(0.001f, halfThick));
                core = Mathf.SmoothStep(0f, 1f, core);
                float glow = Mathf.Clamp01(1f - radialDist / (halfThick * 2.1f)) * 0.35f;

                float alpha = Mathf.Clamp01((core + glow) * angFalloff);
                // 중심부에 약간의 밝은 코어 하이라이트
                float bright = Mathf.Lerp(0.85f, 1.0f, core * angFalloff);
                pixels[y * size + x] = new Color(bright, bright * 0.92f, bright * 0.92f, alpha);
            }
        }
        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    /// <summary>
    /// 화면 중앙(cx, cy) 기준으로 angleDeg(0=정면, +90=우측, 180=후방, -90=좌측) 방향을 가리키는 피격 방향 호를 그립니다.
    /// </summary>
    public static void DrawDamageDirectionArc(float cx, float cy, float diameter, float angleDeg, float alpha)
    {
        if (alpha <= 0.01f) return;
        EnsureAssets();

        Matrix4x4 prevMatrix = GUI.matrix;
        Color prevColor = GUI.color;

        GUIUtility.RotateAroundPivot(angleDeg, new Vector2(cx, cy));
        Rect r = new Rect(cx - diameter * 0.5f, cy - diameter * 0.5f, diameter, diameter);

        GUI.color = new Color(0.98f, 0.16f, 0.16f, Mathf.Clamp01(alpha));
        GUI.DrawTexture(r, _damageArcTex);

        GUI.color = prevColor;
        GUI.matrix = prevMatrix;
    }

    private static Texture2D CreateRoundedRectTexture(int w, int h, int radius, bool borderOnly)
    {
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        Color[] pixels = new Color[w * h];
        float r = radius;

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float px = x + 0.5f;
                float py = y + 0.5f;
                float dx = Mathf.Max(0f, Mathf.Max(r - px, px - (w - r)));
                float dy = Mathf.Max(0f, Mathf.Max(r - py, py - (h - r)));
                float dist = Mathf.Sqrt(dx * dx + dy * dy) - r;

                float alpha;
                if (borderOnly)
                {
                    float outer = Mathf.Clamp01(0.5f - dist);
                    float inner = Mathf.Clamp01(0.5f - (dist + 1.25f));
                    alpha = Mathf.Clamp01(outer - inner);
                }
                else
                {
                    alpha = Mathf.Clamp01(0.5f - dist);
                }

                // 미세한 상단 하이라이트 그라데이션
                float shade = borderOnly ? 1f : Mathf.Lerp(0.88f, 1.0f, py / h);
                pixels[y * w + x] = new Color(shade, shade, shade, alpha);
            }
        }
        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    private static Texture2D CreateSoftShadowTexture(int w, int h, int blur)
    {
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        Color[] pixels = new Color[w * h];
        float b = blur;

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float px = x + 0.5f;
                float py = y + 0.5f;
                float dx = Mathf.Max(0f, Mathf.Max(b - px, px - (w - b)));
                float dy = Mathf.Max(0f, Mathf.Max(b - py, py - (h - b)));
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float t = Mathf.Clamp01(1f - dist / b);
                float a = t * t * 0.45f;
                pixels[y * w + x] = new Color(0f, 0f, 0f, a);
            }
        }
        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    private static Texture2D CreateRadialVignetteTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        Color[] pixels = new Color[size * size];
        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float nx = (x - half) / half;
                float ny = (y - half) / half;
                float d = Mathf.Sqrt(nx * nx + ny * ny);
                float a = Mathf.SmoothStep(0.42f, 1.18f, d);
                pixels[y * size + x] = new Color(1f, 1f, 1f, a);
            }
        }
        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    /// <summary>드롭 섀도우 + 둥근 모서리 + 반투명 다크 글래스 + 1px 테두리 카드</summary>
    public static void DrawGlassPanel(Rect rect, Color bgColor, Color borderColor, bool withShadow = true)
    {
        EnsureAssets();
        Color prev = GUI.color;

        if (withShadow)
        {
            Rect shadowRect = new Rect(rect.x - 8f, rect.y - 4f, rect.width + 16f, rect.height + 16f);
            GUI.color = new Color(1f, 1f, 1f, bgColor.a);
            GUI.Box(shadowRect, GUIContent.none, _softShadowStyle);
        }

        GUI.color = bgColor;
        GUI.Box(rect, GUIContent.none, _roundedFillStyle);

        if (borderColor.a > 0.005f)
        {
            GUI.color = borderColor;
            GUI.Box(rect, GUIContent.none, _roundedBorderStyle);
        }

        GUI.color = prev;
    }

    /// <summary>완전 둥근 알약(Pill) 배경 박스</summary>
    public static void DrawPill(Rect rect, Color color)
    {
        EnsureAssets();
        Color prev = GUI.color;
        GUI.color = color;
        GUI.Box(rect, GUIContent.none, _pillStyle);
        GUI.color = prev;
    }

    /// <summary>부드러운 단일 진행 바 (트랙 + 채움 + 은은한 상단 광택)</summary>
    public static void DrawProgressBar(Rect rect, float ratio, Color fillColor, Color trackColor)
    {
        EnsureAssets();
        Color prev = GUI.color;
        ratio = Mathf.Clamp01(ratio);

        GUI.color = trackColor;
        GUI.Box(rect, GUIContent.none, _pillStyle);

        if (ratio > 0.005f)
        {
            float fillW = Mathf.Max(rect.height, rect.width * ratio);
            fillW = Mathf.Min(fillW, rect.width);
            Rect fillRect = new Rect(rect.x, rect.y, fillW, rect.height);
            GUI.color = fillColor;
            GUI.Box(fillRect, GUIContent.none, _pillStyle);

            // 상단 1.5px 은은한 하이라이트
            GUI.color = new Color(1f, 1f, 1f, 0.22f * fillColor.a);
            GUI.DrawTexture(new Rect(fillRect.x + 3f, fillRect.y + 1f, Mathf.Max(0f, fillRect.width - 6f), Mathf.Min(1.5f, rect.height * 0.35f)), Texture2D.whiteTexture);
        }

        GUI.color = prev;
    }

    /// <summary>부드러운 방사형 비네트 오버레이 (피격 붉은 점멸 / 사망 / 클리어 배경)</summary>
    public static void DrawVignette(float sw, float sh, Color color)
    {
        EnsureAssets();
        Color prev = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(new Rect(0f, 0f, sw, sh), _radialVignetteTex);
        GUI.color = prev;
    }

    /// <summary>가독성 높은 1px 소프트 드롭섀도우 텍스트</summary>
    public static void DrawShadowLabel(Rect rect, string text, GUIStyle style, Color textColor, float shadowAlpha = 0.65f)
    {
        Color prev = GUI.color;
        GUI.color = Color.white;

        Color prevText = style.normal.textColor;
        style.normal.textColor = new Color(0f, 0f, 0f, textColor.a * shadowAlpha);
        GUI.Label(new Rect(rect.x + 1f, rect.y + 1.2f, rect.width, rect.height), text, style);

        style.normal.textColor = textColor;
        GUI.Label(rect, text, style);

        style.normal.textColor = prevText;
        GUI.color = prev;
    }

    /// <summary>호버/액센트가 적용된 깔끔한 둥근 전술 버튼</summary>
    public static bool DrawGlassButton(Rect rect, string label, Color accent, bool primary, float scale)
    {
        EnsureAssets();
        bool hovered = rect.Contains(Event.current.mousePosition);

        Color bg = primary
            ? (hovered ? new Color(0.11f, 0.29f, 0.26f, 0.96f) : new Color(0.07f, 0.20f, 0.19f, 0.92f))
            : (hovered ? GlassHover : GlassDark);

        Color border = hovered
            ? new Color(accent.r, accent.g, accent.b, 0.72f)
            : (primary ? new Color(accent.r, accent.g, accent.b, 0.42f) : RimSubtle);

        DrawGlassPanel(rect, bg, border, primary || hovered);

        // 좌측 둥근 포인트 인디케이터
        float pillH = rect.height * (hovered ? 0.56f : 0.42f);
        Rect barRect = new Rect(rect.x + 10f * scale, rect.y + (rect.height - pillH) * 0.5f, 3.5f * scale, pillH);
        DrawPill(barRect, hovered ? accent : new Color(accent.r, accent.g, accent.b, primary ? 0.95f : 0.55f));

        GUIStyle st = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt((primary ? 15f : 13.5f) * scale),
            fontStyle = primary || hovered ? FontStyle.Bold : FontStyle.Normal,
            alignment = TextAnchor.MiddleLeft
        };
        DrawShadowLabel(
            new Rect(rect.x + 24f * scale, rect.y, rect.width - 32f * scale, rect.height),
            label,
            st,
            hovered ? Color.white : TextPrimary);

        return GUI.Button(rect, GUIContent.none, GUIStyle.none);
    }

    /// <summary>어두운/밝은 배경 모두에서 또렷한 미니멀 4선 + 중심점 크로스헤어</summary>
    public static void DrawMinimalCrosshair(float cx, float cy, float spreadPx, float alpha)
    {
        if (alpha <= 0.01f) return;
        Color prev = GUI.color;
        float len = 6f;
        float thick = 1.6f;
        float gap = Mathf.Clamp(4.5f + spreadPx, 4f, 16f);

        Color outline = new Color(0f, 0f, 0f, 0.55f * alpha);
        Color main = new Color(0.95f, 0.98f, 0.97f, 0.88f * alpha);

        // 4방향 라인 + 외곽선
        DrawOutlinedRect(new Rect(cx - gap - len, cy - thick * 0.5f, len, thick), main, outline);
        DrawOutlinedRect(new Rect(cx + gap, cy - thick * 0.5f, len, thick), main, outline);
        DrawOutlinedRect(new Rect(cx - thick * 0.5f, cy - gap - len, thick, len), main, outline);
        DrawOutlinedRect(new Rect(cx - thick * 0.5f, cy + gap, thick, len), main, outline);

        // 중앙 도트
        DrawOutlinedRect(new Rect(cx - 1.2f, cy - 1.2f, 2.4f, 2.4f), main, outline);
        GUI.color = prev;
    }

    private static void DrawOutlinedRect(Rect r, Color fill, Color outline)
    {
        GUI.color = outline;
        GUI.DrawTexture(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), Texture2D.whiteTexture);
        GUI.color = fill;
        GUI.DrawTexture(r, Texture2D.whiteTexture);
    }
}
