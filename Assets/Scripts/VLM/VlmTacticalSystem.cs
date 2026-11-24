using System.Collections.Generic;
using System.Text;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// 플레이어용 VLM 전술 시스템 (Gemini Vision 기반)
///   [T]   기능 1 - 바디캠 현장 보고: 현재 1인칭 화면을 지휘본부(TOC) AI가 분석해 무전으로 응답
///   [Tab] 기능 4 - CCTV 오퍼레이터: 전방 공간을 비추는 CCTV 화면을 오퍼레이터 AI가 브리핑 (우측 상단 CCTV 미리보기)
///   [P]   기능 3 - 작전 결과 보고서(AAR): 교전 장면 스냅샷 + 전투 통계로 작전 평가서 생성 (사망 시 자동 생성)
/// API 키가 없으면 게임 상태를 읽는 로컬 시뮬레이션 응답으로 동작합니다.
/// </summary>
[RequireComponent(typeof(PlayerControllers.FPP_PlayerController))]
public class VlmTacticalSystem : MonoBehaviour
{
    [Header("--- [VLM 전술 시스템] ---")]
    public bool enableBodycamReport = true;
    public bool enableCctvOperator = true;
    public bool enableAfterActionReport = true;
    [Tooltip("같은 기능을 다시 요청하기까지의 최소 대기(초)")]
    public float requestCooldown = 3f;
    [Tooltip("AAR에 첨부할 최대 교전 스냅샷 수")]
    public int maxSnapshots = 4;

    private PlayerControllers.FPP_PlayerController _pc;
    private VlmClient _vlm;

    // 무전 로그
    private struct RadioLine { public string speaker; public string text; public float time; public Color color; }
    private readonly List<RadioLine> _radio = new List<RadioLine>();
    private bool _bodycamPending;
    private float _nextBodycamTime;

    // CCTV
    private bool _cctvPending;
    private float _nextCctvTime;
    private Texture2D _cctvPreview;
    private float _cctvShowUntil;

    // AAR
    private struct Snapshot { public byte[] jpg; public string caption; public float time; }
    private readonly List<Snapshot> _snapshots = new List<Snapshot>();
    private int _kills;
    private int _headshotKills;
    private float _missionStartTime;
    private bool _aarPending;
    private bool _aarVisible;
    private string _aarText = "";
    private Vector2 _aarScroll;
    private bool _lowHpSnapTaken;

    private void Start()
    {
        _pc = GetComponent<PlayerControllers.FPP_PlayerController>();
        _vlm = VlmClient.GetOrCreate();
        _missionStartTime = Time.time;

        TargetDummy.Neutralized += OnSuspectNeutralized;
        _pc.Damaged += OnPlayerDamaged;
        _pc.Died += OnPlayerDied;

        AddRadio("시스템", _vlm.IsOnline
            ? $"VLM 전술 링크 연결됨 ({_vlm.model}).  [T] 현장보고  [Tab] CCTV  [P] 작전보고서"
            : "VLM 오프라인(API 키 없음) - 시뮬레이션 모드.  [T] 현장보고  [Tab] CCTV  [P] 작전보고서",
            new Color(0.6f, 0.85f, 1f));
    }

    private void OnDestroy()
    {
        TargetDummy.Neutralized -= OnSuspectNeutralized;
        if (_pc != null)
        {
            _pc.Damaged -= OnPlayerDamaged;
            _pc.Died -= OnPlayerDied;
        }
    }

    private void Update()
    {
        bool tPressed = false, tabPressed = false, pPressed = false;
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null)
        {
            tPressed = Keyboard.current.tKey.wasPressedThisFrame;
            tabPressed = Keyboard.current.tabKey.wasPressedThisFrame;
            pPressed = Keyboard.current.pKey.wasPressedThisFrame;
        }
#else
        tPressed = Input.GetKeyDown(KeyCode.T);
        tabPressed = Input.GetKeyDown(KeyCode.Tab);
        pPressed = Input.GetKeyDown(KeyCode.P);
#endif

        if (tPressed && enableBodycamReport && !_pc.isDead) RequestBodycamReport();
        if (tabPressed && enableCctvOperator && !_pc.isDead) RequestCctvBriefing();
        if (pPressed && enableAfterActionReport)
        {
            if (_aarVisible) _aarVisible = false;
            else RequestAfterActionReport();
        }

        // 오래된 무전 정리
        for (int i = _radio.Count - 1; i >= 0; i--)
        {
            if (Time.time - _radio[i].time > 14f) _radio.RemoveAt(i);
        }
    }

    // ==================================================================
    // 기능 1: 바디캠 현장 보고 → 지휘본부(TOC)
    // ==================================================================
    private const string BodycamPrompt =
        "너는 SWAT 작전의 지휘본부(TOC) 통제관이다. 첨부 이미지는 지하철 터널/실내를 수색 중인 현장 요원의 바디캠 1인칭 화면이다. " +
        "화면 아래쪽 총(SCAR-L)은 요원 자신의 무기다. 다른 사람 형태의 마네킹(빨강/노랑 등 색상)은 무장 용의자이며, 쓰러져 있으면 제압된 것이다.\n" +
        "화면에서 보이는 위협(용의자 수, 위치, 무장 여부, 제압 여부), 지형(문, 코너, 복도, 계단 등)을 분석해서 " +
        "실제 경찰 무전처럼 짧고 단호한 한국어 무전 지시를 2문장 이내로 출력해라. 보이지 않는 것을 지어내지 마라. " +
        "형식: \"TOC, 수신. ...\"";

    private void RequestBodycamReport()
    {
        if (_bodycamPending || Time.time < _nextBodycamTime) return;
        _nextBodycamTime = Time.time + requestCooldown;

        AddRadio("요원", "TOC, 현장 영상 송신합니다. 상황 판단 바람.", new Color(0.85f, 0.95f, 0.85f));

        Camera cam = _pc.PlayerCamera;
        if (!_vlm.IsOnline || cam == null)
        {
            AddRadio("TOC(시뮬)", SimulateBodycamReport(cam), new Color(1f, 0.85f, 0.35f));
            return;
        }

        byte[] img = _vlm.CaptureFromCamera(cam);
        _bodycamPending = _vlm.Ask(BodycamPrompt, img, result =>
        {
            _bodycamPending = false;
            if (string.IsNullOrEmpty(result))
                AddRadio("TOC", $"영상 수신 불량. 재송신 바람. ({_vlm.LastError})", new Color(1f, 0.5f, 0.4f));
            else
                AddRadio("TOC", result, new Color(1f, 0.85f, 0.35f));
        }, false, 200);

        if (!_bodycamPending) AddRadio("TOC", "통신 채널 혼잡. 잠시 후 재송신.", new Color(1f, 0.5f, 0.4f));
    }

    private string SimulateBodycamReport(Camera cam)
    {
        if (cam == null) return "TOC, 수신. 영상이 없다. 육안 보고하라.";
        int visible = 0;
        float nearest = float.MaxValue;
        foreach (TargetDummy d in FindObjectsByType<TargetDummy>(FindObjectsSortMode.None))
        {
            if (d == null || d.IsDefeated) continue;
            if (IsVisibleFrom(cam.transform.position, cam, d.AimPoint, d.transform))
            {
                visible++;
                nearest = Mathf.Min(nearest, Vector3.Distance(cam.transform.position, d.AimPoint));
            }
        }
        if (visible == 0) return "TOC, 수신. 화면상 위협 식별 안 됨. 코너 확인하며 전진하라.";
        return $"TOC, 수신. 전방 무장 용의자 {visible}명 식별, 최근접 약 {nearest:F0}m. 엄폐 후 교전하라.";
    }

    // ==================================================================
    // 기능 4: CCTV 오퍼레이터
    // ==================================================================
    private const string CctvPrompt =
        "너는 작전 지원 오퍼레이터다. 첨부 이미지는 지하철 시설 천장 CCTV 화면으로, 현장 요원(흰색 마네킹, 총 소지) 앞쪽 공간을 비추고 있다. " +
        "다른 색상의 마네킹은 무장 용의자이고 쓰러져 있으면 제압된 것이다.\n" +
        "요원에게 무전으로 브리핑해라: 용의자 유무/수/대략 위치(왼쪽, 오른쪽, 안쪽, 문 근처 등), 매복 가능 지점, 진입 권고. " +
        "한국어 2~3문장, 간결하게. 보이지 않는 것을 지어내지 말고, 화면이 어두워 판단이 어려우면 그렇게 말해라.";

    private void RequestCctvBriefing()
    {
        if (_cctvPending || Time.time < _nextCctvTime) return;
        _nextCctvTime = Time.time + requestCooldown;

        if (_cctvPreview == null) _cctvPreview = _vlm.CreatePreviewTexture();

        GetCctvPose(out Vector3 camPos, out Quaternion camRot);
        byte[] img = _vlm.CaptureFromPose(camPos, camRot, 75f, _cctvPreview);
        _cctvShowUntil = Time.time + 10f;

        AddRadio("요원", "오퍼레이터, 전방 CCTV 확인 바람.", new Color(0.85f, 0.95f, 0.85f));

        if (!_vlm.IsOnline)
        {
            AddRadio("오퍼레이터(시뮬)", SimulateCctvBriefing(camPos, camRot), new Color(0.55f, 0.9f, 1f));
            return;
        }

        _cctvPending = _vlm.Ask(CctvPrompt, img, result =>
        {
            _cctvPending = false;
            if (string.IsNullOrEmpty(result))
                AddRadio("오퍼레이터", $"CCTV 판독 실패. ({_vlm.LastError})", new Color(1f, 0.5f, 0.4f));
            else
                AddRadio("오퍼레이터", result, new Color(0.55f, 0.9f, 1f));
        }, false, 220);

        if (!_cctvPending) AddRadio("오퍼레이터", "채널 혼잡. 잠시 후 다시 요청.", new Color(1f, 0.5f, 0.4f));
    }

    /// <summary>
    /// 플레이어 전방 공간의 끝(벽 또는 최대 22m) 천장 근처에 가상의 CCTV를 두고, 플레이어 쪽 공간을 내려다보게 합니다.
    /// </summary>
    private void GetCctvPose(out Vector3 camPos, out Quaternion camRot)
    {
        Vector3 fwd = new Vector3(transform.forward.x, 0f, transform.forward.z).normalized;
        Vector3 origin = transform.position + Vector3.up * 1.4f;

        float reach = 22f;
        if (Physics.Raycast(origin, fwd, out RaycastHit hit, 22f, ~0, QueryTriggerInteraction.Ignore))
            reach = Mathf.Max(3f, hit.distance - 0.6f);

        Vector3 end = origin + fwd * reach;

        // 천장 높이를 넘지 않게 위쪽으로 검사
        float height = 1.6f;
        if (Physics.Raycast(end, Vector3.up, out RaycastHit ceil, 3f, ~0, QueryTriggerInteraction.Ignore))
            height = Mathf.Max(0.3f, ceil.distance - 0.25f);
        camPos = end + Vector3.up * height;

        Vector3 lookTarget = transform.position + fwd * (reach * 0.4f) + Vector3.up * 0.8f;
        camRot = Quaternion.LookRotation(lookTarget - camPos, Vector3.up);
    }

    private string SimulateCctvBriefing(Vector3 camPos, Quaternion camRot)
    {
        int alive = 0, down = 0;
        Vector3 camRight = camRot * Vector3.right;
        string side = "";
        foreach (TargetDummy d in FindObjectsByType<TargetDummy>(FindObjectsSortMode.None))
        {
            if (d == null) continue;
            Vector3 toD = d.AimPoint - camPos;
            if (Vector3.Dot(toD.normalized, camRot * Vector3.forward) < 0.5f || toD.magnitude > 30f) continue;
            if (d.IsDefeated) { down++; continue; }
            alive++;
            // CCTV는 요원을 마주보므로 요원 기준 좌우는 반대
            side = Vector3.Dot(toD, camRight) > 0f ? "왼쪽" : "오른쪽";
        }
        if (alive == 0 && down == 0) return "CCTV상 전방 구역 이상 없음. 클리어링 진행하라.";
        if (alive == 0) return $"전방에 제압된 용의자 {down}명 확인. 추가 위협 없음.";
        return $"전방 {side} 쪽에 무장 용의자 {alive}명 식별. 정면 노출 피하고 코너 활용해 진입하라.";
    }

    // ==================================================================
    // 기능 3: 작전 결과 보고서(AAR)
    // ==================================================================
    private void OnSuspectNeutralized(TargetDummy suspect, bool headshot)
    {
        _kills++;
        if (headshot) _headshotKills++;
        TakeSnapshot(headshot ? "용의자 헤드샷 제압 직후" : "용의자 제압 직후 (몸통 사격)");
        AddRadio("TOC", headshot ? "용의자 제압 확인, 깔끔한 처리다." : "용의자 제압 확인. 계속 수색하라.", new Color(1f, 0.85f, 0.35f));
    }

    private void OnPlayerDamaged(int amount)
    {
        if (!_lowHpSnapTaken && _pc.currentHealth <= 2 && _pc.currentHealth > 0)
        {
            _lowHpSnapTaken = true;
            TakeSnapshot($"요원 중상 (남은 체력 {_pc.currentHealth}/{_pc.maxHealth})");
        }
        if (_pc.currentHealth > 2) _lowHpSnapTaken = false;
    }

    private void OnPlayerDied()
    {
        TakeSnapshot("요원 사망 순간");
        AddRadio("TOC", "요원 응답 없음! 요원 다운!", new Color(1f, 0.4f, 0.35f));
        if (enableAfterActionReport) RequestAfterActionReport();
    }

    private void TakeSnapshot(string caption)
    {
        Camera cam = _pc != null ? _pc.PlayerCamera : null;
        if (cam == null || _vlm == null) return;
        byte[] jpg = _vlm.CaptureFromCamera(cam);
        if (jpg == null) return;

        if (_snapshots.Count >= maxSnapshots) _snapshots.RemoveAt(0);
        _snapshots.Add(new Snapshot { jpg = jpg, caption = caption, time = Time.time - _missionStartTime });
    }

    private string BuildStatsText()
    {
        float acc = _pc.statShotsFired > 0 ? (float)_pc.statHits / _pc.statShotsFired * 100f : 0f;
        float elapsed = Time.time - _missionStartTime;
        StringBuilder sb = new StringBuilder();
        sb.AppendLine($"작전 경과 시간: {Mathf.FloorToInt(elapsed / 60f)}분 {Mathf.FloorToInt(elapsed % 60f)}초");
        sb.AppendLine($"제압한 용의자: {_kills}명 (헤드샷 제압 {_headshotKills}명)");
        sb.AppendLine($"발사 탄수: {_pc.statShotsFired}발, 명중: {_pc.statHits}발, 명중률: {acc:F1}%, 헤드샷 명중: {_pc.statHeadshots}발");
        sb.AppendLine($"요원 피격: {_pc.statDamageTaken}회, 사망: {_pc.statDeaths}회, 현재 상태: {(_pc.isDead ? "사망" : $"생존 (체력 {_pc.currentHealth}/{_pc.maxHealth})")}");
        return sb.ToString();
    }

    private void RequestAfterActionReport()
    {
        if (_aarPending) return;
        _aarVisible = true;
        _aarScroll = Vector2.zero;
        string stats = BuildStatsText();

        if (!_vlm.IsOnline)
        {
            _aarText = "[오프라인 시뮬레이션 보고서]\n\n" + stats + "\n" + SimulateAar();
            return;
        }

        StringBuilder prompt = new StringBuilder();
        prompt.AppendLine("너는 SWAT 전술 교관이다. 지하철 시설 CQB(근접전투) 작전을 마친 요원의 작전 결과 보고서(After Action Report)를 작성해라.");
        prompt.AppendLine("첨부 이미지는 작전 중 주요 순간의 요원 바디캠 스냅샷이며, 순서대로 다음 상황이다:");
        if (_snapshots.Count == 0) prompt.AppendLine("(스냅샷 없음)");
        for (int i = 0; i < _snapshots.Count; i++)
            prompt.AppendLine($"  이미지{i + 1}: {_snapshots[i].caption} (작전 {Mathf.FloorToInt(_snapshots[i].time)}초 시점)");
        prompt.AppendLine("전투 통계:");
        prompt.AppendLine(stats);
        prompt.AppendLine("다음 형식의 한국어 보고서를 작성 (총 12줄 이내):");
        prompt.AppendLine("1. 작전 요약  2. 잘한 점  3. 개선할 점 (이미지에서 보이는 위치 선정/엄폐/노출 등 근거 포함)  4. 종합 등급 (S/A/B/C/D 중 하나와 한 줄 사유)");

        List<byte[]> imgs = new List<byte[]>();
        foreach (Snapshot s in _snapshots) imgs.Add(s.jpg);

        _aarText = "작전 데이터를 분석 중입니다...\n\n" + stats;
        _aarPending = _vlm.Ask(prompt.ToString(), imgs, result =>
        {
            _aarPending = false;
            _aarText = string.IsNullOrEmpty(result)
                ? $"보고서 생성 실패 ({_vlm.LastError})\n\n" + stats + "\n" + SimulateAar()
                : result + "\n\n--- 원본 통계 ---\n" + stats;
        }, false, 700);

        if (!_aarPending) _aarText = "통신 채널 혼잡. 잠시 후 [P]로 다시 요청하세요.\n\n" + stats;
    }

    private string SimulateAar()
    {
        float acc = _pc.statShotsFired > 0 ? (float)_pc.statHits / _pc.statShotsFired : 0f;
        string grade;
        if (_pc.statDeaths == 0 && _kills >= 3 && acc >= 0.4f) grade = "S";
        else if (_pc.statDeaths == 0 && _kills >= 1) grade = "A";
        else if (_kills >= 1) grade = "B";
        else if (_pc.statShotsFired > 0) grade = "C";
        else grade = "D";

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("1. 작전 요약: " + (_kills > 0 ? $"용의자 {_kills}명 제압." : "용의자 제압 실적 없음.") + (_pc.statDeaths > 0 ? " 요원 사망 발생." : ""));
        sb.AppendLine("2. 잘한 점: " + (_headshotKills > 0 ? "정밀 사격(헤드샷)으로 위협을 신속히 제거함." : acc >= 0.4f ? "탄 낭비가 적은 통제된 사격." : "작전 지속 수행."));
        sb.AppendLine("3. 개선할 점: " + (_pc.statDamageTaken >= 4 ? "피격이 많음. 코너 피킹(Q/E)과 엄폐 활용 필요." : acc < 0.3f ? "명중률이 낮음. 정조준(우클릭) 후 점사 권장." : "현 수준 유지."));
        sb.AppendLine($"4. 종합 등급: {grade}");
        return sb.ToString();
    }

    // ==================================================================
    // 공통 유틸 / HUD
    // ==================================================================
    private void AddRadio(string speaker, string text, Color color)
    {
        _radio.Add(new RadioLine { speaker = speaker, text = text, time = Time.time, color = color });
        while (_radio.Count > 6) _radio.RemoveAt(0);
        Debug.Log($"[무전] {speaker}: {text}");
    }

    private static bool IsVisibleFrom(Vector3 eye, Camera cam, Vector3 target, Transform targetRoot)
    {
        Vector3 vp = cam.WorldToViewportPoint(target);
        if (vp.z <= 0f || vp.x < 0f || vp.x > 1f || vp.y < 0f || vp.y > 1f) return false;
        Vector3 dir = target - eye;
        RaycastHit[] hits = Physics.RaycastAll(eye, dir.normalized, dir.magnitude, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit h in hits)
        {
            if (h.collider == null) continue;
            if (h.collider.transform.IsChildOf(targetRoot)) return true;
            if (h.collider.GetComponentInParent<PlayerControllers.FPP_PlayerController>() != null) continue;
            return false;
        }
        return true;
    }

    private void OnGUI()
    {
        float sw = Screen.width;
        float sh = Screen.height;

        // --- 무전 로그 (좌측 상단) ---
        GUIStyle radioStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true, richText = false };
        float boxW = Mathf.Min(520f, sw * 0.42f);
        float y = 14f;
        for (int i = 0; i < _radio.Count; i++)
        {
            RadioLine line = _radio[i];
            float age = Time.time - line.time;
            float alpha = Mathf.Clamp01((14f - age) / 2f);
            string msg = $"[{line.speaker}] {line.text}";
            float h = radioStyle.CalcHeight(new GUIContent(msg), boxW - 16f) + 6f;

            GUI.color = new Color(0f, 0f, 0f, 0.55f * alpha);
            GUI.DrawTexture(new Rect(12f, y, boxW, h), Texture2D.whiteTexture);
            GUI.color = new Color(line.color.r, line.color.g, line.color.b, alpha);
            GUI.DrawTexture(new Rect(12f, y, 3f, h), Texture2D.whiteTexture);
            radioStyle.normal.textColor = new Color(line.color.r, line.color.g, line.color.b, alpha);
            GUI.color = Color.white;
            GUI.Label(new Rect(20f, y + 3f, boxW - 16f, h), msg, radioStyle);
            y += h + 4f;
        }

        if (_bodycamPending || _cctvPending)
        {
            GUI.color = new Color(1f, 1f, 1f, 0.6f + Mathf.Sin(Time.time * 8f) * 0.3f);
            GUI.Label(new Rect(16f, y, 300f, 20f), "■ 무전 수신 대기 중...");
        }

        // --- CCTV 미리보기 (우측 상단) ---
        if (_cctvPreview != null && Time.time < _cctvShowUntil)
        {
            float pw = Mathf.Min(384f, sw * 0.3f);
            float ph = pw * _cctvPreview.height / _cctvPreview.width;
            Rect pr = new Rect(sw - pw - 16f, 16f, pw, ph);
            GUI.color = new Color(0f, 0f, 0f, 0.8f);
            GUI.DrawTexture(new Rect(pr.x - 3f, pr.y - 3f, pr.width + 6f, pr.height + 24f), Texture2D.whiteTexture);
            GUI.color = new Color(0.75f, 1f, 0.8f, 1f); // 감시카메라 느낌의 녹색 톤
            GUI.DrawTexture(pr, _cctvPreview);
            GUI.color = new Color(1f, 0.25f, 0.25f, Mathf.Repeat(Time.time, 1f) < 0.5f ? 1f : 0.2f);
            GUI.Label(new Rect(pr.x + 6f, pr.y + 4f, 80f, 18f), "● REC");
            GUI.color = Color.white;
            GUI.Label(new Rect(pr.x, pr.yMax + 2f, pr.width, 18f), $"CCTV-{Mathf.Abs(Mathf.RoundToInt(transform.position.z)):000}  {System.DateTime.Now:HH:mm:ss}");
        }

        // --- 작전 결과 보고서 패널 (중앙) ---
        if (_aarVisible)
        {
            float w = Mathf.Min(720f, sw * 0.8f);
            float h = Mathf.Min(520f, sh * 0.78f);
            Rect r = new Rect((sw - w) * 0.5f, (sh - h) * 0.5f, w, h);
            GUI.color = new Color(0.02f, 0.03f, 0.04f, 0.93f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = new Color(1f, 0.8f, 0.3f, 1f);
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, 3f), Texture2D.whiteTexture);

            GUIStyle title = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
            title.normal.textColor = new Color(1f, 0.85f, 0.4f);
            GUI.color = Color.white;
            GUI.Label(new Rect(r.x + 18f, r.y + 12f, r.width - 36f, 30f),
                "AFTER ACTION REPORT  /  작전 결과 보고서" + (_aarPending ? "  (분석 중...)" : ""), title);

            GUIStyle body = new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true };
            body.normal.textColor = new Color(0.92f, 0.94f, 0.92f);
            Rect view = new Rect(r.x + 18f, r.y + 50f, r.width - 36f, r.height - 90f);
            float contentH = body.CalcHeight(new GUIContent(_aarText), view.width - 20f) + 10f;
            _aarScroll = GUI.BeginScrollView(view, _aarScroll, new Rect(0f, 0f, view.width - 20f, contentH));
            GUI.Label(new Rect(0f, 0f, view.width - 20f, contentH), _aarText, body);
            GUI.EndScrollView();

            GUIStyle hint = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleRight };
            hint.normal.textColor = new Color(0.7f, 0.75f, 0.75f);
            GUI.Label(new Rect(r.x + 18f, r.yMax - 32f, r.width - 36f, 22f),
                $"스냅샷 {_snapshots.Count}장 분석  |  [P] 닫기" + (_pc != null && _pc.isDead ? "  |  [R]/[Enter] 재시작" : ""), hint);
        }

        GUI.color = Color.white;
    }
}

