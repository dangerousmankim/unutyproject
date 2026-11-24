using UnityEngine;

/// <summary>
/// [VLM 기능 2] 적 NPC의 시야(Vision) 기반 전술 판단.
/// - NPC 눈 위치에서 플레이어 쪽 화면을 주기적으로 캡처해 Gemini VLM에 전달
/// - VLM이 플레이어 상태(재장전/조준/도주/노출 등)를 판단하고 전술(rush/retreat/hold/flank)과 외침 대사를 JSON으로 반환
/// - TargetDummy.ApplyVisionTactic()으로 이동/사격 패턴에 반영, NPC 머리 위에 외침 대사 표시
/// - API 키가 없으면 플레이어 상태를 직접 읽는 로컬 시뮬레이션으로 동작
/// 무료 API 요청 한도를 고려해 전체 NPC가 공유하는 전역 요청 간격(globalMinInterval)을 둡니다.
/// </summary>
[RequireComponent(typeof(TargetDummy))]
public class NpcVlmVision : MonoBehaviour
{
    public static bool enableNpcVision = true;
    /// <summary>모든 NPC가 공유하는 VLM 요청 최소 간격(초) - API 요청 한도 보호</summary>
    public static float globalMinInterval = 6f;
    private static float _nextGlobalRequestTime;

    [Tooltip("이 NPC의 판단 주기(초)")]
    public float thinkInterval = 7f;
    [Tooltip("이 거리 안에서 플레이어가 보일 때만 판단")]
    public float visionRange = 28f;

    private TargetDummy _dummy;
    private float _nextThinkTime;
    private bool _waiting;
    private string _calloutText = "";
    private float _calloutHideTime;

    [System.Serializable]
    private class VisionDecision
    {
        public string player_state;
        public string tactic;
        public string callout;
    }

    private const string VisionPrompt =
        "너는 FPS 게임 속 무장 용의자(적 NPC)의 눈이다. 첨부 이미지는 지금 네 눈에 보이는 장면이다. " +
        "흰색 마네킹 캐릭터가 적(플레이어 경찰 요원)이다. 플레이어의 상태를 판단하고 가장 유리한 전술을 골라라.\n" +
        "player_state 값: reloading(재장전 중), aiming(나를 조준 중), fleeing(등을 보이거나 물러남), exposed(엄폐 없이 노출), covered(엄폐 중), not_visible(안 보임)\n" +
        "tactic 값: rush(빈틈 공략 돌격), retreat(엄폐물로 후퇴), hold(각 잡고 대기 사격), flank(좌우로 크게 기동)\n" +
        "callout: 상황에 맞는 짧은 한국어 외침 (15자 이내, 예: \"재장전한다! 밀어!\")\n" +
        "반드시 {\"player_state\":\"...\",\"tactic\":\"...\",\"callout\":\"...\"} 형식의 JSON만 출력.";

    private void Awake()
    {
        _dummy = GetComponent<TargetDummy>();
        _nextThinkTime = Time.time + Random.Range(2.0f, 4.0f);
    }

    private void Update()
    {
        if (!enableNpcVision || _dummy == null || _dummy.IsDefeated || _waiting) return;
        if (Time.time < _nextThinkTime || Time.time < _nextGlobalRequestTime) return;

        Transform player = _dummy.PlayerTarget;
        if (player == null) return;

        Vector3 eyePos = transform.position + Vector3.up * 1.62f + transform.forward * 0.3f;
        Vector3 playerChest = player.position + Vector3.up * 1.2f;
        float dist = Vector3.Distance(eyePos, playerChest);
        if (dist > visionRange || !HasLineOfSight(eyePos, playerChest, player)) return;

        _nextThinkTime = Time.time + thinkInterval + Random.Range(-1f, 1f);
        _nextGlobalRequestTime = Time.time + globalMinInterval;

        PlayerControllers.FPP_PlayerController pc = player.GetComponent<PlayerControllers.FPP_PlayerController>();
        if (pc != null && pc.isDead) return;

        VlmClient vlm = VlmClient.GetOrCreate();
        if (!vlm.IsOnline)
        {
            ApplyDecision(SimulateDecision(pc, dist), true);
            return;
        }

        Quaternion lookRot = Quaternion.LookRotation(playerChest - eyePos, Vector3.up);
        byte[] img = vlm.CaptureFromPose(eyePos, lookRot, 70f);
        _waiting = vlm.Ask(VisionPrompt, img, OnVisionResult, true, 120);
        if (!_waiting)
        {
            // 요청 슬롯이 꽉 찬 경우 잠시 후 재시도
            _nextThinkTime = Time.time + 1.5f;
        }
    }

    private void OnVisionResult(string json)
    {
        _waiting = false;
        if (this == null || _dummy == null || _dummy.IsDefeated) return;

        VisionDecision d = ParseDecision(json);
        if (d == null)
        {
            Transform player = _dummy.PlayerTarget;
            PlayerControllers.FPP_PlayerController pc = player != null ? player.GetComponent<PlayerControllers.FPP_PlayerController>() : null;
            d = SimulateDecision(pc, player != null ? Vector3.Distance(transform.position, player.position) : 10f);
            ApplyDecision(d, true);
            return;
        }
        ApplyDecision(d, false);
    }

    private void ApplyDecision(VisionDecision d, bool simulated)
    {
        if (d == null) return;
        string tactic = string.IsNullOrEmpty(d.tactic) ? "hold" : d.tactic.Trim().ToLowerInvariant();
        _dummy.ApplyVisionTactic(tactic, thinkInterval * 0.85f);

        if (!string.IsNullOrEmpty(d.callout))
        {
            _calloutText = d.callout;
            _calloutHideTime = Time.time + 3.0f;
        }

        Debug.Log($"[VLM-NPC{(simulated ? " 시뮬" : "")}] {name}: 플레이어={d.player_state}, 전술={tactic}, 외침=\"{d.callout}\"");
    }

    private static VisionDecision ParseDecision(string text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        int s = text.IndexOf('{');
        int e = text.LastIndexOf('}');
        if (s < 0 || e <= s) return null;
        try
        {
            VisionDecision d = JsonUtility.FromJson<VisionDecision>(text.Substring(s, e - s + 1));
            if (d == null || string.IsNullOrEmpty(d.tactic)) return null;
            return d;
        }
        catch (System.Exception)
        {
            return null;
        }
    }

    /// <summary>API 키가 없을 때 사용하는 로컬 규칙 기반 판단 (VLM과 같은 출력 형식)</summary>
    private static VisionDecision SimulateDecision(PlayerControllers.FPP_PlayerController pc, float dist)
    {
        VisionDecision d = new VisionDecision();
        if (pc == null)
        {
            d.player_state = "exposed"; d.tactic = "hold"; d.callout = "거기 누구야!";
            return d;
        }
        if (pc.IsReloading)
        {
            d.player_state = "reloading"; d.tactic = "rush"; d.callout = "재장전한다! 밀어!";
        }
        else if (pc.AdsBlend > 0.4f)
        {
            d.player_state = "aiming"; d.tactic = dist < 8f ? "flank" : "retreat"; d.callout = "조준당했다! 피해!";
        }
        else if (pc.IsSprinting)
        {
            d.player_state = "fleeing"; d.tactic = "rush"; d.callout = "도망간다! 쫓아!";
        }
        else if (pc.IsCrouching)
        {
            d.player_state = "covered"; d.tactic = "flank"; d.callout = "돌아서 쳐!";
        }
        else
        {
            d.player_state = "exposed"; d.tactic = "hold"; d.callout = "보인다, 쏴!";
        }
        return d;
    }

    private bool HasLineOfSight(Vector3 from, Vector3 to, Transform player)
    {
        Vector3 dir = to - from;
        RaycastHit[] hits = Physics.RaycastAll(from, dir.normalized, dir.magnitude, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit h in hits)
        {
            if (h.collider == null || h.collider.transform.IsChildOf(transform)) continue;
            return h.collider.transform.IsChildOf(player);
        }
        return true;
    }

    private void OnGUI()
    {
        if (string.IsNullOrEmpty(_calloutText) || Time.time > _calloutHideTime) return;
        Camera cam = Camera.main;
        if (cam == null || _dummy == null) return;

        Vector3 head = transform.position + Vector3.up * 2.05f;
        Vector3 sp = cam.WorldToScreenPoint(head);
        if (sp.z <= 0f) return;

        float y = Screen.height - sp.y;
        GUIStyle st = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        string label = $"\"{_calloutText}\"  [{_dummy.CurrentTactic}]";
        Vector2 size = st.CalcSize(new GUIContent(label));
        Rect r = new Rect(sp.x - size.x * 0.5f - 6f, y - size.y - 4f, size.x + 12f, size.y + 4f);

        GUI.color = new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = Color.white;
        st.normal.textColor = new Color(1f, 0.45f, 0.35f, 1f);
        GUI.Label(r, label, st);
    }
}
