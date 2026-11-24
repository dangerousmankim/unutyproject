using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Ready or Not / 전술 CQB 스타일의 게임 오프닝(타이틀) 화면 및 ESC 일시정지 메뉴.
/// - 게임 시작 시 SciFi Warehouse 내부를 천천히 비추는 라이브 3D 시네마틱 카메라 위에서 작전 브리핑/타이틀 UI 표시
/// - [작전 시작] 클릭 또는 Enter/Space 입력 시 부드러운 페이드 전환 후 1인칭/3인칭 플레이 시작
/// - 플레이 중 [ESC] 키로 일시정지 메뉴(계속하기 / 조작법 / 작전 재시작 / 오프닝 화면 / 종료) 호출
/// </summary>
[DefaultExecutionOrder(-50)]
public class GameOpeningMenu : MonoBehaviour
{
    public static GameOpeningMenu Instance { get; private set; }

    /// <summary>오프닝 화면 또는 일시정지 메뉴가 열려 있는지 여부 (열려 있으면 플레이어/AI/HUD 정지)</summary>
    public static bool IsMenuOpen => Instance != null && Instance._mode != MenuMode.Playing;

    /// <summary>메뉴 버튼을 클릭한 직후 총기가 오발되는 것을 막기 위한 짧은 입력 유예 시간</summary>
    public static bool IsInputCooldownActive => Instance != null && Time.unscaledTime < Instance._resumeInputUnlockTime;

    public enum MenuMode
    {
        Opening,
        Playing,
        Paused
    }

    [Header("--- [오프닝 화면 타이틀 설정] ---")]
    public string gameTitle = "SECTOR ZERO";
    public string gameTagline = "TACTICAL CQB OPERATION  //  SCIFI WAREHOUSE";
    public string weaponSummary = "FN SCAR-L  5.56x45mm  (Bravo4 4x · 30R · Laser)";
    public bool showOpeningOnStart = true;

    [Header("--- [시네마틱 카메라 설정] ---")]
    public float shotDuration = 9.5f;
    public float cinematicFov = 58f;

    private MenuMode _mode = MenuMode.Opening;
    private bool _showControlsPanel;
    private bool _startInThirdPerson;
    private float _resumeInputUnlockTime = -10f;

    // 페이드 전환
    private float _fadeAlpha = 1f;
    private float _fadeTarget = 0f;
    private float _fadeSpeed = 2.2f;
    private System.Action _onFadeBlackAction;

    // 시네마틱 카메라
    private Camera _openingCam;
    private Camera _playerCam;
    private PlayerControllers.FPP_PlayerController _playerController;
    private float _camTimer;

    private struct CameraShot
    {
        public Vector3 startPos;
        public Vector3 endPos;
        public Vector3 lookStart;
        public Vector3 lookEnd;
    }

    private static readonly CameraShot[] WarehouseShots = new CameraShot[]
    {
        // 샷 1: 창고 본관 상단에서 전체 물류 선반과 통로를 내려다보는 광각 패닝
        new CameraShot
        {
            startPos = new Vector3(26.5f, 5.4f, 23.0f),
            endPos = new Vector3(29.5f, 4.7f, 14.5f),
            lookStart = new Vector3(12.5f, 1.4f, 11.0f),
            lookEnd = new Vector3(14.5f, 1.6f, 13.5f)
        },
        // 샷 2: 창고 중앙 화물 통로 낮은 시점 전술 패닝
        new CameraShot
        {
            startPos = new Vector3(7.0f, 2.3f, 18.0f),
            endPos = new Vector3(12.0f, 2.6f, 21.0f),
            lookStart = new Vector3(22.0f, 2.0f, 10.5f),
            lookEnd = new Vector3(24.0f, 2.3f, 13.0f)
        },
        // 샷 3: 상층 캣워크 감시 카메라 구도
        new CameraShot
        {
            startPos = new Vector3(36.0f, 7.0f, 21.5f),
            endPos = new Vector3(32.0f, 6.4f, 9.0f),
            lookStart = new Vector3(13.0f, 1.5f, 13.5f),
            lookEnd = new Vector3(15.5f, 1.2f, 11.5f)
        }
    };

    // 절차적 UI 텍스처
    private static Texture2D _leftGradientTex;
    private static Texture2D _scanlineTex;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureOpeningMenuExists()
    {
        if (Instance != null) return;
        GameOpeningMenu existing = Object.FindFirstObjectByType<GameOpeningMenu>();
        if (existing != null) return;

        GameObject menuObj = new GameObject("GameOpeningMenu");
        menuObj.AddComponent<GameOpeningMenu>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        EnsureUiTextures();

        if (showOpeningOnStart)
        {
            _mode = MenuMode.Opening;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            _fadeAlpha = 1f;
            _fadeTarget = 0f;
            _fadeSpeed = 1.6f;
        }
        else
        {
            _mode = MenuMode.Playing;
            _fadeAlpha = 0f;
            _fadeTarget = 0f;
        }
    }

    private void Start()
    {
        VlmClient.GetOrCreate();
        ResolvePlayerReferences();
        if (_mode == MenuMode.Opening)
        {
            EnterOpeningMode(false);
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Time.timeScale = 1f;
            Instance = null;
        }
    }

    private void ResolvePlayerReferences()
    {
        if (_playerController == null)
        {
            _playerController = Object.FindFirstObjectByType<PlayerControllers.FPP_PlayerController>();
        }
        if (_playerController != null && _playerCam == null)
        {
            _playerCam = _playerController.PlayerCamera;
            if (_playerCam == null && _playerController.cameraTransform != null)
            {
                _playerCam = _playerController.cameraTransform.GetComponent<Camera>();
            }
        }
    }

    private void EnsureOpeningCamera()
    {
        if (_openingCam != null) return;

        GameObject camObj = new GameObject("Opening_CinematicCamera");
        camObj.transform.SetParent(transform, false);
        _openingCam = camObj.AddComponent<Camera>();
        _openingCam.fieldOfView = cinematicFov;
        _openingCam.nearClipPlane = 0.08f;
        _openingCam.farClipPlane = 260f;
        _openingCam.depth = 5f;
        _openingCam.enabled = false;
    }

    private void Update()
    {
        ResolvePlayerReferences();

        // 페이드 애니메이션 업데이트 (unscaledDeltaTime 사용)
        if (!Mathf.Approximately(_fadeAlpha, _fadeTarget))
        {
            _fadeAlpha = Mathf.MoveTowards(_fadeAlpha, _fadeTarget, Time.unscaledDeltaTime * _fadeSpeed);
            if (_onFadeBlackAction != null && _fadeAlpha >= 0.99f)
            {
                System.Action act = _onFadeBlackAction;
                _onFadeBlackAction = null;
                act.Invoke();
                _fadeTarget = 0f;
                _fadeSpeed = 2.4f;
            }
        }

        // 오프닝 시네마틱 카메라 부드러운 패닝
        if (_mode == MenuMode.Opening)
        {
            UpdateOpeningCamera();
            EnsureCursorUnlocked();

            if (_showControlsPanel && WasEscapePressed())
            {
                _showControlsPanel = false;
                return;
            }

            if (_onFadeBlackAction == null && !_showControlsPanel && WasStartShortcutPressed())
            {
                StartMission();
            }
            return;
        }

        // 플레이 중 또는 일시정지 중 ESC 키 토글
        if (WasEscapePressed())
        {
            // 작전 보고서(AAR)가 열려 있으면 일시정지 대신 보고서만 닫기
            if (VlmTacticalSystem.TryCloseReport())
            {
                return;
            }

            if (_mode == MenuMode.Playing)
            {
                PauseMission();
            }
            else if (_mode == MenuMode.Paused)
            {
                if (_showControlsPanel)
                {
                    _showControlsPanel = false;
                }
                else
                {
                    ResumeMission();
                }
            }
        }

        if (_mode == MenuMode.Paused)
        {
            EnsureCursorUnlocked();
        }
    }

    private void UpdateOpeningCamera()
    {
        EnsureOpeningCamera();
        if (_openingCam == null) return;
        if (!_openingCam.enabled) _openingCam.enabled = true;
        if (_playerCam != null && _playerCam.enabled) _playerCam.enabled = false;

        _camTimer += Time.unscaledDeltaTime;
        float totalCycle = shotDuration * WarehouseShots.Length;
        float cycleTime = Mathf.Repeat(_camTimer, totalCycle);
        int shotIdx = Mathf.Clamp(Mathf.FloorToInt(cycleTime / shotDuration), 0, WarehouseShots.Length - 1);
        float rawT = Mathf.Clamp01((cycleTime - shotIdx * shotDuration) / shotDuration);
        float smoothT = Mathf.SmoothStep(0f, 1f, rawT);

        CameraShot shot = WarehouseShots[shotIdx];
        Vector3 pos = Vector3.Lerp(shot.startPos, shot.endPos, smoothT);
        Vector3 look = Vector3.Lerp(shot.lookStart, shot.lookEnd, smoothT);

        // 미세한 핸드헬드/CCTV 흔들림
        pos.y += Mathf.Sin(_camTimer * 0.65f) * 0.08f;

        _openingCam.transform.position = pos;
        _openingCam.transform.rotation = Quaternion.LookRotation((look - pos).normalized, Vector3.up);
    }

    public void StartMission()
    {
        if (_onFadeBlackAction != null) return;
        _showControlsPanel = false;
        _fadeTarget = 1f;
        _fadeSpeed = 4.5f;
        _onFadeBlackAction = () =>
        {
            ResolvePlayerReferences();
            if (_openingCam != null) _openingCam.enabled = false;
            if (_playerCam != null) _playerCam.enabled = true;

            if (_playerController != null)
            {
                _playerController.isThirdPerson = _startInThirdPerson;
                if (_playerController.isDead)
                {
                    _playerController.RespawnPlayer();
                }
            }

            Time.timeScale = 1f;
            _mode = MenuMode.Playing;
            _resumeInputUnlockTime = Time.unscaledTime + 0.25f;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        };
    }

    public void PauseMission()
    {
        _mode = MenuMode.Paused;
        _showControlsPanel = false;
        Time.timeScale = 0f;
        EnsureCursorUnlocked();
    }

    public void ResumeMission()
    {
        _mode = MenuMode.Playing;
        _showControlsPanel = false;
        Time.timeScale = 1f;
        _resumeInputUnlockTime = Time.unscaledTime + 0.25f;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    public void RestartMission()
    {
        _showControlsPanel = false;
        Time.timeScale = 1f;

        ResolvePlayerReferences();
        if (_playerController != null)
        {
            _playerController.RespawnPlayer();
        }

        AimLabBootstrap spawner = Object.FindFirstObjectByType<AimLabBootstrap>();
        if (spawner != null)
        {
            spawner.ResetMission();
        }

        ResumeMission();
    }

    public void ReturnToOpening()
    {
        if (_onFadeBlackAction != null) return;
        _showControlsPanel = false;
        Time.timeScale = 1f;
        _fadeTarget = 1f;
        _fadeSpeed = 4.0f;
        _onFadeBlackAction = () => EnterOpeningMode(true);
    }

    private void EnterOpeningMode(bool resetState)
    {
        ResolvePlayerReferences();
        EnsureOpeningCamera();

        if (resetState)
        {
            if (_playerController != null) _playerController.RespawnPlayer();
            AimLabBootstrap spawner = Object.FindFirstObjectByType<AimLabBootstrap>();
            if (spawner != null) spawner.ResetMission();
        }

        if (_playerCam != null) _playerCam.enabled = false;
        if (_openingCam != null) _openingCam.enabled = true;

        _mode = MenuMode.Opening;
        Time.timeScale = 1f;
        EnsureCursorUnlocked();
    }

    public void QuitGame()
    {
#if UNITY_EDITOR
        EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private static void EnsureCursorUnlocked()
    {
        if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
        if (!Cursor.visible) Cursor.visible = true;
    }

    private static bool WasEscapePressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.Escape);
#endif
    }

    private static bool WasStartShortcutPressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null &&
               (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.numpadEnterKey.wasPressedThisFrame);
#else
        return Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
#endif
    }

    // =========================================================================
    // 절차적 전술 오프닝 / 일시정지 UI 렌더링 (OnGUI)
    // =========================================================================

    private static void EnsureUiTextures()
    {
        if (_leftGradientTex == null)
        {
            const int w = 256;
            _leftGradientTex = new Texture2D(w, 1, TextureFormat.RGBA32, false);
            _leftGradientTex.wrapMode = TextureWrapMode.Clamp;
            Color[] cols = new Color[w];
            for (int x = 0; x < w; x++)
            {
                float t = x / (float)(w - 1);
                float alpha = Mathf.Lerp(0.92f, 0.12f, Mathf.SmoothStep(0f, 1f, Mathf.Pow(t, 0.72f)));
                cols[x] = new Color(0.02f, 0.035f, 0.048f, alpha);
            }
            _leftGradientTex.SetPixels(cols);
            _leftGradientTex.Apply();
        }

        if (_scanlineTex == null)
        {
            _scanlineTex = new Texture2D(1, 4, TextureFormat.RGBA32, false);
            _scanlineTex.wrapMode = TextureWrapMode.Repeat;
            _scanlineTex.filterMode = FilterMode.Point;
            _scanlineTex.SetPixels(new Color[]
            {
                new Color(0f, 0f, 0f, 0.10f),
                new Color(0f, 0f, 0f, 0f),
                new Color(0f, 0f, 0f, 0f),
                new Color(0f, 0f, 0f, 0f)
            });
            _scanlineTex.Apply();
        }
    }

    private void OnGUI()
    {
        EnsureUiTextures();
        GUI.depth = -100;

        float sw = Screen.width;
        float sh = Screen.height;

        if (_mode == MenuMode.Opening)
        {
            DrawOpeningScreen(sw, sh);
        }
        else if (_mode == MenuMode.Paused)
        {
            DrawPauseOverlay(sw, sh);
        }

        // 화면 페이드 (검정)
        if (_fadeAlpha > 0.005f)
        {
            GUI.color = new Color(0.01f, 0.015f, 0.02f, _fadeAlpha);
            GUI.DrawTexture(new Rect(0f, 0f, sw, sh), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
    }

    private void DrawOpeningScreen(float sw, float sh)
    {
        float scale = Mathf.Clamp(Mathf.Min(sw / 1280f, sh / 720f), 0.72f, 1.35f);

        // 1. 배경 좌측 다크 그라데이션 + 미세 스캔라인
        GUI.color = Color.white;
        GUI.DrawTexture(new Rect(0f, 0f, sw, sh), _leftGradientTex);
        GUI.DrawTextureWithTexCoords(new Rect(0f, 0f, sw, sh), _scanlineTex, new Rect(0f, 0f, 1f, sh / 4f));

        // 2. 상단/하단 시네마틱 레터박스 라인 및 뷰파인더 코너 브래킷
        Color accentCyan = new Color(0.24f, 0.90f, 0.72f, 0.95f);
        Color accentAmber = new Color(0.98f, 0.72f, 0.22f, 0.95f);
        Color dimText = new Color(0.72f, 0.80f, 0.78f, 0.88f);

        float margin = 36f * scale;
        DrawCornerBracket(margin, margin, 22f * scale, true, true, new Color(1f, 1f, 1f, 0.28f));
        DrawCornerBracket(sw - margin, margin, 22f * scale, false, true, new Color(1f, 1f, 1f, 0.28f));
        DrawCornerBracket(margin, sh - margin, 22f * scale, true, false, new Color(1f, 1f, 1f, 0.28f));
        DrawCornerBracket(sw - margin, sh - margin, 22f * scale, false, false, new Color(1f, 1f, 1f, 0.28f));

        // 우측 상단 라이브 감시 피드 배지
        float blink = Mathf.Repeat(Time.unscaledTime, 1.2f) < 0.65f ? 1f : 0.25f;
        GUIStyle liveStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(12 * scale),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleRight
        };
        liveStyle.normal.textColor = new Color(1f, 0.28f, 0.25f, blink);
        GUI.Label(new Rect(sw - 340f * scale - margin, margin + 2f, 340f * scale, 22f * scale),
            "● LIVE SURVEILLANCE FEED", liveStyle);

        GUIStyle camMetaStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(11 * scale),
            alignment = TextAnchor.MiddleRight
        };
        camMetaStyle.normal.textColor = new Color(0.76f, 0.86f, 0.84f, 0.72f);
        int shotNum = Mathf.Clamp(Mathf.FloorToInt(Mathf.Repeat(_camTimer, shotDuration * WarehouseShots.Length) / shotDuration) + 1, 1, WarehouseShots.Length);
        GUI.Label(new Rect(sw - 360f * scale - margin, margin + 22f * scale, 360f * scale, 20f * scale),
            $"CAM-0{shotNum}  |  SCIFI WAREHOUSE  |  {System.DateTime.Now:HH:mm:ss}", camMetaStyle);

        // VLM 연결 상태 표시 배지
        VlmClient vlm = VlmClient.Instance;
        bool vlmOnline = vlm != null && vlm.IsOnline;
        string vlmLabel = vlmOnline
            ? $"VLM LIVE  ·  {vlm.model}"
            : "VLM OFFLINE  ·  시뮬레이션 모드";
        Color vlmCol = vlmOnline ? TacticalUiSkin.AccentMint : TacticalUiSkin.AccentAmber;
        float vlmW = (vlmOnline ? 210f : 220f) * scale;
        Rect vlmRect = new Rect(sw - vlmW - margin, margin + 48f * scale, vlmW, 24f * scale);
        TacticalUiSkin.DrawGlassPanel(vlmRect, TacticalUiSkin.GlassDark, new Color(vlmCol.r, vlmCol.g, vlmCol.b, 0.35f), false);
        TacticalUiSkin.DrawPill(new Rect(vlmRect.x + 10f * scale, vlmRect.y + 8.5f * scale, 7f * scale, 7f * scale), vlmCol);
        GUIStyle vlmStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(10.5f * scale),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleRight
        };
        TacticalUiSkin.DrawShadowLabel(
            new Rect(vlmRect.x + 18f * scale, vlmRect.y, vlmRect.width - 28f * scale, vlmRect.height),
            vlmLabel, vlmStyle, vlmCol);

        // 3. 좌측 메인 타이틀 + 미션 브리핑 + 버튼 컬럼
        float colX = margin + 24f * scale;
        float colW = Mathf.Min(470f * scale, sw * 0.48f);
        float y = Mathf.Max(margin + 32f * scale, sh * 0.13f);

        // 상단 분류 태그
        GUIStyle tagStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(12 * scale),
            fontStyle = FontStyle.Bold
        };
        tagStyle.normal.textColor = accentCyan;
        GUI.Label(new Rect(colX, y, colW, 20f * scale), gameTagline, tagStyle);
        y += 22f * scale;

        // 메인 게임 타이틀
        GUIStyle titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(52 * scale),
            fontStyle = FontStyle.Bold
        };
        titleStyle.normal.textColor = new Color(0.96f, 0.98f, 0.97f, 1f);
        GUI.Label(new Rect(colX - 2f, y, colW + 80f * scale, 62f * scale), gameTitle, titleStyle);
        y += 62f * scale;

        // 액센트 언더라인
        GUI.color = accentCyan;
        GUI.DrawTexture(new Rect(colX, y, 92f * scale, 3f), Texture2D.whiteTexture);
        GUI.color = new Color(1f, 1f, 1f, 0.18f);
        GUI.DrawTexture(new Rect(colX + 98f * scale, y + 1f, colW - 98f * scale, 1f), Texture2D.whiteTexture);
        GUI.color = Color.white;
        y += 18f * scale;

        // 작전 브리핑 카드 (둥근 글래스)
        float briefH = 98f * scale;
        Rect briefRect = new Rect(colX, y, colW, briefH);
        TacticalUiSkin.DrawGlassPanel(briefRect, TacticalUiSkin.GlassDark, TacticalUiSkin.RimSubtle);
        TacticalUiSkin.DrawPill(new Rect(briefRect.x + 12f * scale, briefRect.y + 12f * scale, 3f * scale, briefRect.height - 24f * scale), accentAmber);

        GUIStyle briefHeader = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(11.5f * scale),
            fontStyle = FontStyle.Bold
        };
        TacticalUiSkin.DrawShadowLabel(
            new Rect(briefRect.x + 24f * scale, briefRect.y + 10f * scale, briefRect.width - 34f * scale, 20f * scale),
            "MISSION BRIEFING", briefHeader, accentAmber);

        GUIStyle briefBody = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(12.5f * scale),
            wordWrap = true
        };
        TacticalUiSkin.DrawShadowLabel(
            new Rect(briefRect.x + 24f * scale, briefRect.y + 32f * scale, briefRect.width - 34f * scale, briefRect.height - 38f * scale),
            $"구역: SciFi Warehouse (창고 본관 · 통로 · 상층 캣워크)\n무장: {weaponSummary}\n목표: 무장 용의자 전원 제압  ·  6발 피격 시 전사",
            briefBody, dimText);
        y += briefH + 22f * scale;

        // 4. 메인 액션 버튼들
        float btnH = 48f * scale;
        float btnGap = 10f * scale;
        float btnW = Mathf.Min(340f * scale, colW);

        if (DrawTacticalButton(new Rect(colX, y, btnW, btnH), "▶   작전 시작   (START MISSION)", accentCyan, true, scale))
        {
            StartMission();
        }
        y += btnH + btnGap;

        string viewModeLabel = _startInThirdPerson
            ? "시점 설정 :  3인칭 배그 스타일 (TPP)   [클릭 전환]"
            : "시점 설정 :  1인칭 전술 시점 (FPP)   [클릭 전환]";
        if (DrawTacticalButton(new Rect(colX, y, btnW, 42f * scale), viewModeLabel, accentAmber, false, scale))
        {
            _startInThirdPerson = !_startInThirdPerson;
        }
        y += 42f * scale + btnGap;

        string ctrlBtnLabel = _showControlsPanel ? "조작법 닫기   (HIDE CONTROLS)" : "조작법 및 VLM 안내   (CONTROLS)";
        if (DrawTacticalButton(new Rect(colX, y, btnW, 42f * scale), ctrlBtnLabel, new Color(0.55f, 0.78f, 1f, 0.95f), false, scale))
        {
            _showControlsPanel = !_showControlsPanel;
        }
        y += 42f * scale + btnGap;

        if (DrawTacticalButton(new Rect(colX, y, btnW, 40f * scale), "작전 종료   (QUIT)", new Color(0.95f, 0.35f, 0.32f, 0.95f), false, scale))
        {
            QuitGame();
        }

        // 5. 우측 조작법 패널 (토글 시 표시)
        if (_showControlsPanel)
        {
            float panelW = Mathf.Min(430f * scale, sw - (colX + btnW + margin + 30f * scale));
            if (panelW >= 240f)
            {
                float panelH = 340f * scale;
                float panelX = sw - panelW - margin - 14f * scale;
                float panelY = Mathf.Max(margin + 60f * scale, (sh - panelH) * 0.52f);
                DrawControlsCard(new Rect(panelX, panelY, panelW, panelH), scale);
            }
        }

        // 6. 하단 단축키 힌트 바
        GUIStyle footerStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(11.5f * scale)
        };
        footerStyle.normal.textColor = new Color(0.65f, 0.75f, 0.74f, 0.75f);
        GUI.Label(new Rect(colX, sh - margin - 20f * scale, sw - margin * 2f, 22f * scale),
            "[ENTER] 즉시 작전 시작   |   플레이 중 [ESC] 일시정지   |   [V] 1/3인칭 전환   |   [T / Tab / P] VLM 전술 시스템",
            footerStyle);
    }

    private void DrawPauseOverlay(float sw, float sh)
    {
        float scale = Mathf.Clamp(Mathf.Min(sw / 1280f, sh / 720f), 0.75f, 1.3f);

        GUI.color = new Color(0.01f, 0.02f, 0.03f, 0.76f);
        GUI.DrawTexture(new Rect(0f, 0f, sw, sh), Texture2D.whiteTexture);
        GUI.color = Color.white;

        float panelW = 380f * scale;
        float panelH = 340f * scale;
        float px = _showControlsPanel ? (sw * 0.5f - panelW - 12f * scale) : ((sw - panelW) * 0.5f);
        float py = (sh - panelH) * 0.5f;

        Rect card = new Rect(px, py, panelW, panelH);
        TacticalUiSkin.DrawGlassPanel(card, TacticalUiSkin.GlassDeep, TacticalUiSkin.RimSubtle);

        GUIStyle hdrStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(20 * scale),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        TacticalUiSkin.DrawShadowLabel(new Rect(card.x, card.y + 18f * scale, card.width, 32f * scale), "PAUSED", hdrStyle, TacticalUiSkin.TextPrimary);

        GUI.color = new Color(1f, 1f, 1f, 0.08f);
        GUI.DrawTexture(new Rect(card.x + 28f * scale, card.y + 56f * scale, card.width - 56f * scale, 1f), Texture2D.whiteTexture);
        GUI.color = Color.white;

        float bx = card.x + 26f * scale;
        float bw = card.width - 52f * scale;
        float by = card.y + 68f * scale;
        float bh = 42f * scale;
        float gap = 10f * scale;

        if (DrawTacticalButton(new Rect(bx, by, bw, bh), "▶   작전 계속   (RESUME)", new Color(0.24f, 0.90f, 0.72f, 0.95f), true, scale))
        {
            ResumeMission();
        }
        by += bh + gap;

        if (DrawTacticalButton(new Rect(bx, by, bw, bh), _showControlsPanel ? "조작법 닫기" : "조작법 보기   (CONTROLS)", new Color(0.55f, 0.78f, 1f, 0.95f), false, scale))
        {
            _showControlsPanel = !_showControlsPanel;
        }
        by += bh + gap;

        if (DrawTacticalButton(new Rect(bx, by, bw, bh), "작전 처음부터 재시작   (RESTART)", new Color(0.98f, 0.72f, 0.22f, 0.95f), false, scale))
        {
            RestartMission();
        }
        by += bh + gap;

        if (DrawTacticalButton(new Rect(bx, by, bw, bh), "오프닝 화면으로   (MAIN MENU)", new Color(0.80f, 0.85f, 0.88f, 0.9f), false, scale))
        {
            ReturnToOpening();
        }
        by += bh + gap;

        if (DrawTacticalButton(new Rect(bx, by, bw, bh), "게임 종료   (QUIT)", new Color(0.95f, 0.35f, 0.32f, 0.95f), false, scale))
        {
            QuitGame();
        }

        if (_showControlsPanel)
        {
            DrawControlsCard(new Rect(card.xMax + 18f * scale, py, 390f * scale, panelH), scale);
        }
    }

    private void DrawControlsCard(Rect rect, float scale)
    {
        TacticalUiSkin.DrawGlassPanel(rect, TacticalUiSkin.GlassDeep, TacticalUiSkin.RimSubtle);

        GUIStyle header = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(14 * scale),
            fontStyle = FontStyle.Bold
        };
        TacticalUiSkin.DrawShadowLabel(new Rect(rect.x + 20f * scale, rect.y + 16f * scale, rect.width - 110f * scale, 22f * scale),
            "CONTROLS", header, TacticalUiSkin.AccentBlue);

        if (TacticalUiSkin.DrawGlassButton(new Rect(rect.xMax - 88f * scale, rect.y + 10f * scale, 72f * scale, 26f * scale),
            "ESC 닫기", TacticalUiSkin.AccentBlue, false, 0.80f * scale))
        {
            _showControlsPanel = false;
        }

        GUI.color = new Color(1f, 1f, 1f, 0.08f);
        GUI.DrawTexture(new Rect(rect.x + 20f * scale, rect.y + 42f * scale, rect.width - 40f * scale, 1f), Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUIStyle body = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(12.5f * scale),
            wordWrap = true
        };

        string text =
            "W A S D   전술 이동\n" +
            "Shift   질주   ·   Ctrl / C   앉기   ·   Space   점프\n" +
            "Q / E   좌·우 코너 피킹\n" +
            "좌클릭   사격   ·   우클릭 + 휠   4x 스코프 배율\n" +
            "R   재장전   ·   F   레이저   ·   V   1/3인칭 전환\n\n" +
            "VLM 지원\n" +
            "T   바디캠 현장 보고   ·   Tab   전방 CCTV   ·   P   작전 보고서";

        TacticalUiSkin.DrawShadowLabel(
            new Rect(rect.x + 20f * scale, rect.y + 52f * scale, rect.width - 40f * scale, rect.height - 62f * scale),
            text, body, TacticalUiSkin.TextPrimary);
    }

    private static bool DrawTacticalButton(Rect rect, string label, Color accent, bool primary, float scale)
    {
        return TacticalUiSkin.DrawGlassButton(rect, label, accent, primary, scale);
    }

    private static void DrawCornerBracket(float x, float y, float len, bool left, bool top, Color col)
    {
        GUI.color = col;
        float t = 2f;
        float hx = left ? x : (x - len);
        float vy = top ? y : (y - len);
        GUI.DrawTexture(new Rect(hx, y, len, t), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(left ? x : x - t, vy, t, len), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }
}
