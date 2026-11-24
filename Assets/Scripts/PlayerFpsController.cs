// ==============================================================================================
// [3D 게임프로그래밍 과제] 에임랩(Aim Lab) FPS 게임 구현
// 
// 주요 구현 내용:
// 1. [과제 1] 1인칭/3인칭 부드러운 전환(Lerp) 및 외적(Cross Product) 기반 LookAt 구현
// 2. [과제 2] 벡터 내적(Dot Product)을 활용한 사야각 계산 및 조건부 사격 판정 구현
// 3. [이동/물리] 오버워치 / 배그 스타일의 부드러운 가속/감속 및 점프 물리 처리
// 4. [사격 시스템] 단발 클릭 및 홀드 연사 지원, 머리 1발 즉사 및 몸통 4발 피격 규칙
// ==============================================================================================

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
public class PlayerFpsController : MonoBehaviour
{
    [Header("--- [과제 설정] 시점 및 조준 파라미터 ---")]
    [Tooltip("마우스 회전 감도")]
    [SerializeField] private float mouseSensitivity = 0.12f;

    [Tooltip("[과제 2] 내적 사야각 기준값: 약 23도 반각 (cos(23도) ≈ 0.92)")]
    [SerializeField] private float dotThreshold = 0.92f;

    [Tooltip("총기 연사 간격 (초당 약 9발의 AK-47 연사 속도)")]
    [SerializeField] private float fireInterval = 0.11f;

    // 컴포넌트 및 참조 객체
    private Camera cam;
    private CharacterController controller;
    private GameObject visualModel;
    private Renderer[] visualRenderers;

    // 1인칭/3인칭 무기 오브젝트
    private GameObject weapon1st;
    private GameObject weapon3rd;
    private Vector3 weaponBasePos;
    private float recoilOffset = 0f;

    // 회전 및 물리 이동 변수
    private float yaw;
    private float pitch;
    private float verticalVelocity;
    private Vector3 currentVelocity;
    private float nextFireTime;
    private bool isThirdPerson = false; // 기본 1인칭 모드로 시작

    // 총알 궤적 렌더러
    private LineRenderer bulletTracer;

    // 외부(UI/부트스트랩)에서 조회할 수 있는 프로퍼티
    public bool TargetInSight { get; private set; }
    public float CurrentDot { get; private set; }

    private void Awake()
    {
        // 하이라키에 미리 배치된 오브젝트 자동 감지
        if (cam == null)
        {
            Camera childCam = GetComponentInChildren<Camera>();
            Transform visual = transform.Find("Black Player Visual");
            Configure(childCam, null, visual != null ? visual.gameObject : null);
        }
    }

    public void Configure(Camera cameraToUse, GameObject weaponPrefab, GameObject visual)
    {
        cam = cameraToUse != null ? cameraToUse : GetComponentInChildren<Camera>();
        controller = GetComponent<CharacterController>();
        if (visualModel == null && visual != null) visualModel = visual;
        if (visualModel == null)
        {
            Transform v = transform.Find("Black Player Visual");
            if (v != null) visualModel = v.gameObject;
        }

        if (visualModel != null)
        {
            visualRenderers = visualModel.GetComponentsInChildren<Renderer>(true);
        }

        // 1. 1인칭 무기 (카메라 자식)
        if (cam != null && weapon1st == null)
        {
            Transform existingW1 = cam.transform.Find("AK-47 (1st Person Viewmodel)");
            if (existingW1 != null) weapon1st = existingW1.gameObject;
            else if (weaponPrefab != null) weapon1st = SafeInstantiateWeapon(weaponPrefab, cam.transform);

            if (weapon1st != null)
            {
                weapon1st.name = "AK-47 (1st Person Viewmodel)";
                weaponBasePos = new Vector3(0.38f, -0.32f, 0.65f);
                weapon1st.transform.localPosition = weaponBasePos;
                weapon1st.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                weapon1st.transform.localScale = Vector3.one * 0.38f;
                SetLayerRecursive(weapon1st, 2); // Ignore Raycast
            }
        }

        // 2. 3인칭 무기 (플레이어 캐릭터 오른손)
        if (visualModel != null && weapon3rd == null)
        {
            Transform hand = FindDeepChild(visualModel.transform, "B-handProp.R");
            if (hand == null) hand = FindDeepChild(visualModel.transform, "B-hand.R");
            if (hand == null) hand = visualModel.transform;

            Transform existingW3 = hand.Find("AK-47 (3rd Person Handheld)");
            if (existingW3 != null) weapon3rd = existingW3.gameObject;
            else if (weaponPrefab != null) weapon3rd = SafeInstantiateWeapon(weaponPrefab, hand);

            if (weapon3rd != null)
            {
                weapon3rd.name = "AK-47 (3rd Person Handheld)";
                weapon3rd.transform.localPosition = new Vector3(0.05f, 0.05f, 0f);
                weapon3rd.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                weapon3rd.transform.localScale = Vector3.one * 0.38f;
                SetLayerRecursive(weapon3rd, 2);
                weapon3rd.SetActive(false);
            }
        }

        // 총알 궤적 렌더러
        SetupBulletTracer();

        // 초기 카메라 위치를 플레이어 눈높이로 즉시 초기화
        if (cam != null)
        {
            cam.transform.localPosition = Vector3.up * 1.6f;
            cam.transform.localRotation = Quaternion.identity;
        }

        UpdateMeshVisibility();
    }

    private void SetupBulletTracer()
    {
        GameObject tracerObj = new GameObject("Bullet Tracer");
        tracerObj.transform.SetParent(transform, false);
        bulletTracer = tracerObj.AddComponent<LineRenderer>();
        bulletTracer.positionCount = 2;
        bulletTracer.startWidth = 0.035f;
        bulletTracer.endWidth = 0.015f;
        bulletTracer.material = new Material(Shader.Find("Sprites/Default"));
        bulletTracer.startColor = new Color(1f, 0.95f, 0.4f, 0.9f);
        bulletTracer.endColor = new Color(1f, 0.5f, 0.1f, 0.0f);
        bulletTracer.enabled = false;
    }

    private void Update()
    {
        if (cam == null) return;

        // 1. 마우스 회전 및 오버워치/배그 스타일 이동
        HandleLook();
        HandleMovement();

        // 2. [과제 1] V 키로 1인칭/3인칭 시점 전환 토글
        bool toggleView = Keyboard.current != null && Keyboard.current.vKey.wasPressedThisFrame;
        if (toggleView)
        {
            isThirdPerson = !isThirdPerson;
            UpdateMeshVisibility();
        }

        // 3. [과제 1] 부드러운 시점 전환 및 외적(Cross Product) LookAt 회전
        UpdateCameraView();

        // 4. [과제 2] 내적 사야각 판정 (Dot Product)
        CheckTargetInSightAngle();

        // 5. 사격 처리 (단발 클릭 & 연사 누르고 있기 지원)
        HandleShooting();

        // ESC 키로 마우스 커서 해제
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private void HandleLook()
    {
        Vector2 delta = Vector2.zero;
        if (Mouse.current != null)
        {
            delta = Mouse.current.delta.ReadValue() * mouseSensitivity;
        }

        yaw += delta.x;
        pitch = Mathf.Clamp(pitch - delta.y, -75f, 75f);

        // 플레이어 본체는 좌우(Yaw)로만 회전
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
    }

    private void HandleMovement()
    {
        Vector2 input = Vector2.zero;
        if (Keyboard.current != null)
        {
            if (Keyboard.current.wKey.isPressed) input.y += 1f;
            if (Keyboard.current.sKey.isPressed) input.y -= 1f;
            if (Keyboard.current.dKey.isPressed) input.x += 1f;
            if (Keyboard.current.aKey.isPressed) input.x -= 1f;
        }

        input = Vector2.ClampMagnitude(input, 1f);

        // 배그/오버워치 스타일 질주 (Shift 키)
        bool isSprinting = Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed;
        float targetSpeed = isSprinting ? 8.5f : 5.2f;

        Vector3 targetMoveDir = (transform.forward * input.y + transform.right * input.x) * targetSpeed;

        // 관성 및 물리적 가속/감속 처리
        currentVelocity = Vector3.Lerp(currentVelocity, targetMoveDir, 1f - Mathf.Exp(-12f * Time.deltaTime));

        // 점프 및 중력 물리 처리
        if (controller.isGrounded)
        {
            verticalVelocity = -2f; // 바닥 밀착
            bool jumpPressed = Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame;
            if (jumpPressed)
            {
                verticalVelocity = 5.5f; // 점프 초속
            }
        }
        else
        {
            verticalVelocity += Physics.gravity.y * 1.6f * Time.deltaTime;
        }

        Vector3 motion = currentVelocity;
        motion.y = verticalVelocity;
        controller.Move(motion * Time.deltaTime);
    }

    /// <summary>
    /// [과제 1 구현]
    /// 1인칭과 3인칭 전환 시 카메라가 순간이동하지 않고 부드럽게(Lerp/Slerp) 이동.
    /// 3인칭 시점에서는 카메라가 플레이어를 아래쪽으로 내려다보도록 외적(Cross Product) 등을 활용해 회전 처리(LookAt).
    /// </summary>
    private void UpdateCameraView()
    {
        Transform ct = cam.transform;
        Vector3 playerHeadPos = transform.position + Vector3.up * 1.6f;
        Vector3 flatForward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;

        // 1. 1인칭 목표 위치 & 회전
        Vector3 firstPersonPos = playerHeadPos;
        Quaternion firstPersonRot = Quaternion.Euler(pitch, yaw, 0f);

        // 2. 3인칭 목표 위치: 플레이어 뒤쪽 및 위쪽에 위치하여 아래쪽을 내려다보는 구도
        Vector3 thirdPersonPos = playerHeadPos - (flatForward * 3.8f) + (Vector3.up * 1.8f);
        Vector3 lookTarget = transform.position + Vector3.up * 0.9f; // 플레이어 허리/가슴을 내려다봄

        // [과제 1 핵심 - 외적을 활용한 LookAt 계산]
        // 1) 시선 방향 벡터 F (카메라 -> 플레이어 목표점)
        Vector3 forward = (lookTarget - thirdPersonPos).normalized;
        // 2) 외적으로 수평 오른쪽 직교 벡터 R 계산 (Up x Forward)
        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
        // 3) 외적으로 완전 직교하는 Up 벡터 U 계산 (Forward x Right)
        Vector3 correctedUp = Vector3.Cross(forward, right).normalized;
        // 4) 외적으로 구축된 기저 벡터들로 3인칭 LookAt 회전 Quaternion 생성
        Quaternion thirdPersonRot = Quaternion.LookRotation(forward, correctedUp);

        // 목표 위치와 회전 결정
        Vector3 targetPos = isThirdPerson ? thirdPersonPos : firstPersonPos;
        Quaternion targetRot = isThirdPerson ? thirdPersonRot : firstPersonRot;

        // Lerp 및 Slerp를 활용한 부드러운 카메라 전환 (순간이동 방지)
        float blend = 1f - Mathf.Exp(-10f * Time.deltaTime);
        ct.position = Vector3.Lerp(ct.position, targetPos, blend);
        ct.rotation = Quaternion.Slerp(ct.rotation, targetRot, blend);

        // 1인칭 무기 반동 복원 애니메이션
        if (weapon1st != null)
        {
            recoilOffset = Mathf.Lerp(recoilOffset, 0f, Time.deltaTime * 15f);
            weapon1st.transform.localPosition = weaponBasePos - new Vector3(0f, 0f, recoilOffset);
        }
    }

    /// <summary>
    /// [과제 2 구현]
    /// 카메라 조준선과 적 타겟들 간의 내적(Dot Product)을 계산하여,
    /// 사야각(Cone) 내에 들어왔을 때만 총알 발사를 허용.
    /// </summary>
    private void CheckTargetInSightAngle()
    {
        Vector3 aimOrigin = cam.transform.position;
        Vector3 aimDir = cam.transform.forward;

        float maxDot = -1f;
        TargetDummy[] targets = FindObjectsByType<TargetDummy>(FindObjectsSortMode.None);

        foreach (TargetDummy dummy in targets)
        {
            if (dummy == null) continue;

            Vector3 toTarget = (dummy.AimPoint - aimOrigin).normalized;
            // [과제 2 핵심 - 내적 계산] Dot = cos(theta)
            float dot = Vector3.Dot(aimDir, toTarget);
            if (dot > maxDot)
            {
                maxDot = dot;
            }
        }

        CurrentDot = maxDot;
        // 기준 내적 값(dotThreshold) 이상인 경우에만 사야각 내 진입으로 판정
        TargetInSight = (maxDot >= dotThreshold);
    }

    /// <summary>
    /// 총기 사격:
    /// - 마우스 한 번 클릭: 1발 발사
    /// - 마우스 계속 누르고 있기: 연사 속도(fireInterval)에 맞추어 자동 연사
    /// - [과제 2 조건]: 사야각(내적) 내에 들어왔을 때만 총알 발사
    /// </summary>
    private void HandleShooting()
    {
        bool isFireInput = Mouse.current != null && Mouse.current.leftButton.isPressed;

        if (isFireInput && TargetInSight && Time.time >= nextFireTime)
        {
            nextFireTime = Time.time + fireInterval;
            FireWeapon();
        }
    }

    private void FireWeapon()
    {
        // 1. 총기 반동 연출
        recoilOffset = 0.08f;
        pitch = Mathf.Clamp(pitch - 0.45f, -75f, 75f); // 미세한 수직 반동

        // 2. 사격 Raycast 판정
        Ray ray = new Ray(cam.transform.position, cam.transform.forward);
        int layerMask = ~(1 << 2); // 2번 레이어(플레이어 본인) 무시

        Vector3 hitPoint = cam.transform.position + cam.transform.forward * 100f;

        if (Physics.Raycast(ray, out RaycastHit hit, 150f, layerMask, QueryTriggerInteraction.Collide))
        {
            hitPoint = hit.point;

            // 피격 부위 확인 (머리 / 몸통)
            HitZone zone = hit.collider.GetComponent<HitZone>();
            if (zone != null && zone.Owner != null)
            {
                zone.Owner.TakeHit(zone.IsHead, ray.direction);
            }
            else
            {
                TargetDummy fallbackTarget = hit.collider.GetComponentInParent<TargetDummy>();
                if (fallbackTarget != null)
                {
                    fallbackTarget.TakeHit(false, ray.direction);
                }
            }
        }

        // 3. 총알 궤적(Tracer) 시각 효과
        Vector3 muzzlePos = cam.transform.position + cam.transform.forward * 0.5f + cam.transform.right * 0.15f - cam.transform.up * 0.1f;
        StartCoroutine(ShowTracer(muzzlePos, hitPoint));
    }

    private IEnumerator ShowTracer(Vector3 from, Vector3 to)
    {
        if (bulletTracer != null)
        {
            bulletTracer.enabled = true;
            bulletTracer.SetPosition(0, from);
            bulletTracer.SetPosition(1, to);
            yield return new WaitForSeconds(0.04f);
            bulletTracer.enabled = false;
        }
    }

    private void UpdateMeshVisibility()
    {
        // 1인칭: 화면 가림 방지를 위해 플레이어 메시 숨김, 1인칭 무기 활성화
        // 3인칭: 검정색 플레이어 캐릭터 및 오른손 무기 활성화
        if (visualRenderers != null)
        {
            foreach (Renderer r in visualRenderers)
            {
                if (r != null) r.enabled = isThirdPerson;
            }
        }

        if (weapon1st != null) weapon1st.SetActive(!isThirdPerson);
        if (weapon3rd != null) weapon3rd.SetActive(isThirdPerson);
    }

    private void SetLayerRecursive(GameObject obj, int layer)
    {
        if (obj == null) return;
        obj.layer = layer;
        foreach (Transform t in obj.GetComponentsInChildren<Transform>(true))
        {
            t.gameObject.layer = layer;
        }
    }

    private Transform FindDeepChild(Transform parent, string name)
    {
        if (parent == null) return null;
        foreach (Transform child in parent.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == name) return child;
        }
        return null;
    }

    private GameObject SafeInstantiateWeapon(GameObject weaponPrefab, Transform parent)
    {
        if (weaponPrefab != null)
        {
            try
            {
                GameObject obj = Instantiate(weaponPrefab, parent);
                if (obj != null) return obj;
            }
            catch (System.Exception) {}
        }

#if UNITY_EDITOR
        try
        {
            GameObject asset = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Low Poly Weapons VOL.1/Prefabs/AK74.prefab");
            if (asset != null)
            {
                GameObject obj = Instantiate(asset, parent);
                if (obj != null) return obj;
            }
        }
        catch (System.Exception) {}

        try
        {
            UnityEngine.Object main = UnityEditor.AssetDatabase.LoadMainAssetAtPath("Assets/Low Poly Weapons VOL.1/Prefabs/AK74.prefab");
            if (main != null)
            {
                GameObject obj = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(main, parent);
                if (obj != null) return obj;
            }
        }
        catch (System.Exception) {}
#endif

        return null;
    }

    private void OnGUI()
    {
        // 1. 크로스헤어 (조준각 진입 시 초록색, 밖이면 흰색)
        int size = 26;
        float cx = Screen.width * 0.5f;
        float cy = Screen.height * 0.5f;

        GUIStyle crossStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 24,
            fontStyle = FontStyle.Bold
        };
        crossStyle.normal.textColor = TargetInSight ? new Color(0.2f, 1f, 0.4f, 1f) : new Color(1f, 1f, 1f, 0.85f);
        GUI.Label(new Rect(cx - size, cy - size, size * 2, size * 2), "+", crossStyle);

        // 2. 상단 HUD 인터페이스
        GUIStyle panelStyle = new GUIStyle(GUI.skin.box);
        GUI.Box(new Rect(18, 16, 520, 155), GUIContent.none, panelStyle);

        GUIStyle titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold };
        titleStyle.normal.textColor = Color.yellow;
        GUI.Label(new Rect(28, 22, 500, 24), "🎯 AIM LAB - 과제 시연 컨트롤러", titleStyle);

        GUIStyle textStyle = new GUIStyle(GUI.skin.label) { fontSize = 13 };
        textStyle.normal.textColor = Color.white;

        // 과제 1 시점 상태
        string viewStr = isThirdPerson ? "3인칭 시점 [외적(Cross Product) LookAt 적용]" : "1인칭 FPS 시점";
        GUI.Label(new Rect(28, 48, 500, 20), $"• 과제 1 (시점 전환): {viewStr} (V키로 부드럽게 전환)", textStyle);

        // 과제 2 내적 상태
        GUIStyle dotStyle = new GUIStyle(textStyle);
        dotStyle.normal.textColor = TargetInSight ? new Color(0.2f, 1f, 0.4f) : new Color(1f, 0.4f, 0.4f);
        string statusStr = TargetInSight ? "🟢 사격 가능 (사야각 내)" : "🔴 사격 차단 (사야각 밖)";
        GUI.Label(new Rect(28, 72, 500, 20), $"• 과제 2 (내적 판정): 현재 내적 {CurrentDot:F3} / 기준 {dotThreshold:F2}  -> {statusStr}", dotStyle);

        // 피격 룰 & 조작법
        GUI.Label(new Rect(28, 96, 500, 20), "• 피격 판정: 머리 맞으면 1발 즉시 제거 & 리스폰 / 몸통은 4발 피격 시 물리 낙하", textStyle);
        GUI.Label(new Rect(28, 120, 500, 20), "• 조작: WASD 이동 | Left Shift 달리기 | Space 점프 | 마우스 좌클릭(단발/연사)", textStyle);
        GUI.Label(new Rect(28, 142, 500, 20), "• 안내: 초록색 크로스헤어 상태에서만 사격이 동작합니다.", textStyle);
    }
}
