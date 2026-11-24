using UnityEngine;
using Kinemation.SightsAligner;

/// <summary>
/// Ready or Not 스타일 CQB 상대 용의자(Suspect) AI + Kinemation 전신/양손 IK 애니메이션:
/// - 무작정 돌진하지 않고 사거리(6.5~11m)를 유지하며 각도 대기(Hold Angle), 좌우 피킹(Strafe Peek), 전술적 완속 전진 수행
/// - Kinemation CoreAnimComponent를 통해 양손으로 SCAR-L(권총손잡이 & 수직그립)을 실제 파지하고 보행/피격 애니메이션 수행
/// </summary>
public class TargetDummy : MonoBehaviour
{
    [Header("--- [CQB 전술 AI 설정 (Ready or Not 스타일)] ---")]
    [Tooltip("AI가 플레이어를 감지하고 전술 기동을 수행하는지 여부")]
    public bool enableChaseAI = true;

    [Tooltip("CQB 전술 이동 속도 (느리고 신중한 보행)")]
    public float moveSpeed = 1.45f;

    [Tooltip("AI 조준 회전 속도")]
    public float turnSpeed = 6.5f;

    [Tooltip("소총 교전 유지 거리 (가까이 붙지 않고 거리를 유지하며 조준)")]
    public float stoppingDistance = 7.5f;

    [Tooltip("플레이어 경계/교전 감지 거리")]
    public float detectRange = 24f;

    [Tooltip("체크 시 자리를 지키며 좌우 피킹 위주로 교전 (Ambush / Hold Angle)")]
    public bool holdAngleTactic = false;

    [Tooltip("담당 경계 구역 이름 (마지막 용의자 위치 브리핑용)")]
    public string assignedSectorName = "창고 구역";

    [Tooltip("담당 초소에서 최대 이탈 가능 반경 (m) — 맵 전체로 몰려오는 현상 방지")]
    public float maxRoamRadius = 12f;

    [Tooltip("플레이어를 시야/청각으로 포착해 교전 상태에 들어갔는지 여부")]
    public bool isAlerted = false;

    [Header("--- [적 NPC 사격 설정] ---")]
    [Tooltip("적 NPC 사격 발사 간격 (초)")]
    public float fireInterval = 1.35f;

    [Header("--- [장착 무기 (SCAR-L & 부착물)] ---")]
    public GameObject equippedWeapon;
    public CoreAnimComponent kinemationAnim;

    [Header("--- [피격 및 물리 상태] ---")]
    private AimLabBootstrap spawner;
    private Transform playerTarget;
    private PlayerControllers.FPP_PlayerController playerController;
    private int bodyHits = 0;
    private bool isDefeated = false;
    private float floorY = 0f;
    private float strafeSeed;
    private float hitFlinchTimer = 0f;
    private float nextEnemyFireTime = 0f;
    private float nextLosCheckTime = 0f;
    private float tracerHideTime = -1f;
    private Vector3 guardPostPos;
    private LineRenderer bulletTracer;

    // --- VLM 시야 기반 전술(NpcVlmVision이 설정) ---
    /// <summary>용의자 제압 시 발생 (제압된 용의자, 헤드샷 여부)</summary>
    public static event System.Action<TargetDummy, bool> Neutralized;
    public string CurrentTactic { get; private set; } = "기본";
    public bool IsDefeated => isDefeated;
    public Transform PlayerTarget => playerTarget;
    private float baseStoppingDistance;
    private float baseMoveSpeed;
    private float baseFireInterval;
    private bool baseHoldAngle;
    private float strafeScale = 1f;
    private float tacticExpireTime = -1f;

    public Vector3 AimPoint => transform.position + Vector3.up * 1.4f;

    /// <summary>
    /// 용의자 AI의 콜라이더(머리/몸통), Rigidbody 물리, 플레이어 타겟, 캐릭터 머티리얼, SCAR-L 무기 및 Kinemation IK를 초기화합니다.
    /// </summary>
    public void Configure(
        AimLabBootstrap owner,
        Transform player = null,
        Material enemyMaterial = null,
        GameObject weaponPrefab = null,
        Material weaponMaterial = null,
        GameObject scopePrefab = null,
        GameObject magPrefab = null,
        GameObject gripPrefab = null,
        GameObject laserPrefab = null)
    {
        spawner = owner;
        playerTarget = player;
        if (playerTarget != null)
        {
            playerController = playerTarget.GetComponent<PlayerControllers.FPP_PlayerController>();
        }

        floorY = transform.position.y;
        if (TrySampleFloor(transform.position, out float initFloorY))
        {
            floorY = initFloorY;
        }
        else if (player != null)
        {
            floorY = player.position.y;
        }

        strafeSeed = Random.Range(0f, 100f);
        holdAngleTactic = Random.value < 0.55f;
        moveSpeed = Random.Range(1.25f, 1.65f);
        stoppingDistance = holdAngleTactic ? Random.Range(8.0f, 12.5f) : Random.Range(6.0f, 9.0f);
        fireInterval = Random.Range(1.20f, 1.60f);
        nextEnemyFireTime = Time.time + Random.Range(0.75f, 1.25f);
        isAlerted = false;
        nextLosCheckTime = Time.time + Random.Range(0.1f, 0.35f);

        Vector3 startPos = transform.position;
        startPos.y = floorY;
        transform.position = startPos;
        guardPostPos = startPos;

        Transform oldWeapon = transform.Find("Enemy_SCAR_L");
        if (oldWeapon != null)
        {
            Destroy(oldWeapon.gameObject);
        }

        // 1. 플레이어(흰색)와 다른 색상의 캐릭터 머티리얼 적용 및 가시성 보장
        foreach (SkinnedMeshRenderer smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            smr.enabled = true;
            smr.updateWhenOffscreen = true;
            if (enemyMaterial != null)
            {
                smr.sharedMaterial = enemyMaterial;
            }
        }
        if (enemyMaterial != null)
        {
            foreach (MeshRenderer mr in GetComponentsInChildren<MeshRenderer>(true))
            {
                mr.enabled = true;
                mr.sharedMaterial = enemyMaterial;
            }
        }

        foreach (Collider col in GetComponentsInChildren<Collider>())
        {
            if (col.gameObject != gameObject)
            {
                Destroy(col);
            }
        }

        // 2. 몸통 피격 및 물리 충돌 콜라이더 (CapsuleCollider)
        CapsuleCollider bodyCol = GetComponent<CapsuleCollider>();
        if (bodyCol == null) bodyCol = gameObject.AddComponent<CapsuleCollider>();
        bodyCol.center = new Vector3(0f, 0.70f, 0f);
        bodyCol.height = 1.35f;
        bodyCol.radius = 0.32f;

        HitZone bodyZone = GetComponent<HitZone>();
        if (bodyZone == null) bodyZone = gameObject.AddComponent<HitZone>();
        bodyZone.Owner = this;
        bodyZone.IsHead = false;

        // 3. 머리 피격 콜라이더 (SphereCollider)
        Transform existingHead = transform.Find("Head_Hitbox");
        GameObject headObj = existingHead != null ? existingHead.gameObject : new GameObject("Head_Hitbox");
        headObj.transform.SetParent(transform, false);
        headObj.transform.localPosition = new Vector3(0f, 1.62f, 0f);

        SphereCollider headCol = headObj.GetComponent<SphereCollider>();
        if (headCol == null) headCol = headObj.AddComponent<SphereCollider>();
        headCol.radius = 0.22f;

        HitZone headZone = headObj.GetComponent<HitZone>();
        if (headZone == null) headZone = headObj.AddComponent<HitZone>();
        headZone.Owner = this;
        headZone.IsHead = true;

        // 4. 물리 처리용 Rigidbody 설정
        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb == null) rb = gameObject.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.mass = 65f;

        // 5. 상대방 AI에게도 SCAR-L 장착, 4종 부착물 장착 및 M_AR_FNSCARL_RAR3.mat 적용
        if (weaponPrefab != null)
        {
            equippedWeapon = Instantiate(weaponPrefab, transform);
            equippedWeapon.name = "Enemy_SCAR_L";
            equippedWeapon.transform.localPosition = new Vector3(0.14f, 1.24f, 0.30f);
            equippedWeapon.transform.localRotation = Quaternion.identity;
            equippedWeapon.transform.localScale = Vector3.one;

            AttachWeaponAttachments(equippedWeapon, scopePrefab, magPrefab, gripPrefab, laserPrefab);

            foreach (Collider wCol in equippedWeapon.GetComponentsInChildren<Collider>(true))
            {
                Destroy(wCol);
            }

            if (weaponMaterial != null)
            {
                ApplyUnifiedWeaponMaterial(equippedWeapon, weaponMaterial);
            }
        }

        // 6. Kinemation CoreAnimComponent 연동 (양손 총기 파지 IK 및 보행 모션)
        kinemationAnim = GetComponent<CoreAnimComponent>();
        if (kinemationAnim == null) kinemationAnim = gameObject.AddComponent<CoreAnimComponent>();
        kinemationAnim.hideHeadInFPP = false;
        kinemationAnim.isThirdPerson = true;
        kinemationAnim.SetupBones();
        if (equippedWeapon != null)
        {
            kinemationAnim.weaponRootTransform = equippedWeapon.transform;
            Transform gripPt = equippedWeapon.transform.Find("RVG_point");
            if (gripPt != null) kinemationAnim.leftHandGripTarget = gripPt;
        }

        SetupBulletTracer();

        baseStoppingDistance = stoppingDistance;
        baseMoveSpeed = moveSpeed;
        baseFireInterval = fireInterval;
        baseHoldAngle = holdAngleTactic;

        // VLM 시야 기반 전술 판단 컴포넌트 장착
        if (GetComponent<NpcVlmVision>() == null) gameObject.AddComponent<NpcVlmVision>();
    }

    /// <summary>
    /// VLM이 NPC 시야 화면을 보고 판단한 전술을 일정 시간 적용합니다.
    /// rush: 빈틈 공략 돌격 / retreat: 엄폐 후퇴 / hold: 각 잡고 대기 / flank: 크게 좌우 기동
    /// </summary>
    public void ApplyVisionTactic(string tactic, float duration = 5f)
    {
        if (isDefeated) return;

        stoppingDistance = baseStoppingDistance;
        moveSpeed = baseMoveSpeed;
        fireInterval = baseFireInterval;
        holdAngleTactic = baseHoldAngle;
        strafeScale = 1f;

        switch (tactic)
        {
            case "rush":
                stoppingDistance = 3.0f;
                moveSpeed = baseMoveSpeed * 1.6f;
                fireInterval = baseFireInterval * 0.8f;
                holdAngleTactic = false;
                CurrentTactic = "돌격";
                break;
            case "retreat":
                stoppingDistance = baseStoppingDistance + 5f;
                moveSpeed = baseMoveSpeed * 1.3f;
                fireInterval = baseFireInterval * 1.3f;
                CurrentTactic = "후퇴";
                break;
            case "hold":
                holdAngleTactic = true;
                fireInterval = baseFireInterval * 0.9f;
                CurrentTactic = "대기";
                break;
            case "flank":
                strafeScale = 2.6f;
                moveSpeed = baseMoveSpeed * 1.2f;
                CurrentTactic = "측면";
                break;
            default:
                CurrentTactic = "기본";
                tacticExpireTime = -1f;
                return;
        }
        tacticExpireTime = Time.time + duration;
    }

    private void SetupBulletTracer()
    {
        GameObject tracerObj = new GameObject("Enemy_BulletTracer");
        tracerObj.transform.SetParent(transform, false);
        bulletTracer = tracerObj.AddComponent<LineRenderer>();
        bulletTracer.useWorldSpace = true;
        bulletTracer.positionCount = 2;
        bulletTracer.startWidth = 0.018f;
        bulletTracer.endWidth = 0.006f;
        bulletTracer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        bulletTracer.receiveShadows = false;
        bulletTracer.enabled = false;

        Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        if (sh != null)
        {
            Material tracerMat = new Material(sh);
            Color c = new Color(1.0f, 0.72f, 0.18f, 0.95f);
            tracerMat.color = c;
            if (tracerMat.HasProperty("_BaseColor")) tracerMat.SetColor("_BaseColor", c);
            bulletTracer.sharedMaterial = tracerMat;
        }
    }

    public static void AttachWeaponAttachments(
        GameObject weaponRoot,
        GameObject scopePrefab,
        GameObject magPrefab,
        GameObject gripPrefab,
        GameObject laserPrefab)
    {
        if (weaponRoot == null) return;

        Transform scopePoint = weaponRoot.transform.Find("SCOPE1_Point");
        if (scopePoint == null)
        {
            GameObject sp = new GameObject("SCOPE1_Point");
            sp.transform.SetParent(weaponRoot.transform, false);
            scopePoint = sp.transform;
        }
        scopePoint.localPosition = new Vector3(0f, 0.11857286f, 0.0545f);
        scopePoint.localRotation = Quaternion.identity;
        scopePoint.localScale = Vector3.one;
        if (scopePrefab != null && scopePoint.Find("SCOPE_ARMGDMRSMGSG_BRAVO4_Simple") == null)
        {
            GameObject scopeObj = Instantiate(scopePrefab, scopePoint);
            scopeObj.name = "SCOPE_ARMGDMRSMGSG_BRAVO4_Simple";
            scopeObj.transform.localPosition = Vector3.zero;
            scopeObj.transform.localRotation = Quaternion.identity;
            scopeObj.transform.localScale = Vector3.one;
        }

        Transform magPoint = weaponRoot.transform.Find("MAGAZINE_point");
        if (magPoint == null)
        {
            GameObject mp = new GameObject("MAGAZINE_point");
            mp.transform.SetParent(weaponRoot.transform, false);
            magPoint = mp.transform;
        }
        magPoint.localPosition = new Vector3(0f, 0.028309405f, 0.11340042f);
        magPoint.localRotation = Quaternion.identity;
        magPoint.localScale = Vector3.one;
        if (magPrefab != null && magPoint.Find("MAG_ARSMG_2") == null)
        {
            GameObject magObj = Instantiate(magPrefab, magPoint);
            magObj.name = "MAG_ARSMG_2";
            magObj.transform.localPosition = Vector3.zero;
            magObj.transform.localRotation = Quaternion.identity;
            magObj.transform.localScale = Vector3.one;
        }

        Transform gripPoint = weaponRoot.transform.Find("RVG_point");
        if (gripPoint == null)
        {
            GameObject gp = new GameObject("RVG_point");
            gp.transform.SetParent(weaponRoot.transform, false);
            gripPoint = gp.transform;
        }
        gripPoint.localPosition = new Vector3(0f, 0.04176285f, 0.3271f);
        gripPoint.localRotation = Quaternion.identity;
        gripPoint.localScale = Vector3.one;
        if (gripPrefab != null && gripPoint.Find("GRIP_2") == null)
        {
            GameObject gripObj = Instantiate(gripPrefab, gripPoint);
            gripObj.name = "GRIP_2";
            gripObj.transform.localPosition = Vector3.zero;
            gripObj.transform.localRotation = Quaternion.identity;
            gripObj.transform.localScale = Vector3.one;
        }

        Transform laserPoint = weaponRoot.transform.Find("LASERDESIGNATOR_point");
        if (laserPoint == null)
        {
            GameObject lp = new GameObject("LASERDESIGNATOR_point");
            lp.transform.SetParent(weaponRoot.transform, false);
            laserPoint = lp.transform;
        }
        laserPoint.localPosition = new Vector3(-0.030600144f, 0.070162885f, 0.29741678f);
        laserPoint.localRotation = new Quaternion(0f, 0f, -0.7071066f, 0.70710695f);
        laserPoint.localScale = Vector3.one;
        if (laserPrefab != null && laserPoint.Find("LASER_ARMGSMGSG_1") == null)
        {
            GameObject laserObj = Instantiate(laserPrefab, laserPoint);
            laserObj.name = "LASER_ARMGSMGSG_1";
            laserObj.transform.localPosition = Vector3.zero;
            laserObj.transform.localRotation = Quaternion.identity;
            laserObj.transform.localScale = Vector3.one;
        }
    }

    public static void ApplyUnifiedWeaponMaterial(GameObject weaponRoot, Material unifiedMat)
    {
        if (weaponRoot == null || unifiedMat == null) return;

        foreach (Renderer r in weaponRoot.GetComponentsInChildren<Renderer>(true))
        {
            if (r.name.StartsWith("WEAPON_PRIMARY_AR_SCARL"))
            {
                r.sharedMaterial = unifiedMat;
            }
        }
    }

    private void Update()
    {
        if (GameOpeningMenu.IsMenuOpen) return;

        if (bulletTracer != null && bulletTracer.enabled && Time.time >= tracerHideTime)
        {
            bulletTracer.enabled = false;
        }

        if (isDefeated || !enableChaseAI) return;

        if (tacticExpireTime > 0f && Time.time >= tacticExpireTime)
        {
            ApplyVisionTactic("none");
        }

        if (hitFlinchTimer > 0f)
        {
            hitFlinchTimer -= Time.deltaTime;
        }

        if (playerTarget == null)
        {
            GameObject pObj = GameObject.Find("Player_HumanDummy");
            if (pObj == null) pObj = GameObject.FindWithTag("Player");
            if (pObj != null)
            {
                playerTarget = pObj.transform;
                playerController = playerTarget.GetComponent<PlayerControllers.FPP_PlayerController>();
            }
        }

        if (playerTarget == null) return;
        if (playerController == null)
        {
            playerController = playerTarget.GetComponent<PlayerControllers.FPP_PlayerController>();
        }

        Vector3 prevPos = transform.position;
        Vector3 toPlayer = playerTarget.position - transform.position;
        Vector3 flatDir = new Vector3(toPlayer.x, 0f, toPlayer.z);
        float dist = flatDir.magnitude;

        // 경계 대기 상태: 시야(LOS) 포착 또는 같은 층 근거리 발소리(< 7.5m) 감지 전까지 초소에서 각 잡고 대기
        if (!isAlerted)
        {
            if (Time.time >= nextLosCheckTime)
            {
                nextLosCheckTime = Time.time + 0.22f;
                bool closeFootsteps = dist < 7.5f && Mathf.Abs(toPlayer.y) < 2.6f;
                bool spottedBySight = dist <= detectRange && HasDirectLineOfSightToPlayer();
                if (closeFootsteps || spottedBySight)
                {
                    SetAlerted();
                }
            }

            if (kinemationAnim != null)
            {
                kinemationAnim.SetSituationalState(false, false, false, true, false, true, true, 0f, Vector2.zero, 0f, 0f, 0f, 0f, 0f);
            }
            return;
        }

        if (dist <= detectRange + 8f && dist > 0.01f)
        {
            Quaternion targetRot = Quaternion.LookRotation(flatDir.normalized, Vector3.up);
            if (hitFlinchTimer > 0f)
            {
                targetRot *= Quaternion.Euler(-10f * (hitFlinchTimer / 0.22f), 8f, 0f);
            }
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * turnSpeed);

            Vector3 nextPos = transform.position;

            if (hitFlinchTimer <= 0f)
            {
                Vector3 desiredMove = Vector3.zero;
                if (dist > stoppingDistance)
                {
                    float advanceFactor = holdAngleTactic ? 0.50f : 0.95f;
                    desiredMove += flatDir.normalized * (moveSpeed * advanceFactor * Time.deltaTime);
                }
                else if (dist < stoppingDistance - 2.2f)
                {
                    desiredMove -= flatDir.normalized * (moveSpeed * 0.65f * Time.deltaTime);
                }

                // 창고 통로/복도/엄폐물 사이에서 좌우 피킹 기동 합성
                float strafeVel = Mathf.Cos((Time.time + strafeSeed) * 1.35f) * 0.55f * strafeScale * Time.deltaTime;
                desiredMove += transform.right * strafeVel;

                // 벽·선반·상자·기둥 장애물을 SphereCast로 검사하고 막히면 벽면을 따라 자연스럽게 슬라이드
                if (desiredMove.sqrMagnitude > 0.000001f)
                {
                    Vector3 moveDir = desiredMove.normalized;
                    float moveDist = desiredMove.magnitude;
                    Vector3 waistOrigin = transform.position + Vector3.up * 0.92f;
                    bool blocked = false;
                    Vector3 blockNormal = Vector3.zero;

                    RaycastHit[] obsHits = Physics.SphereCastAll(waistOrigin, 0.28f, moveDir, moveDist + 0.35f, ~0, QueryTriggerInteraction.Ignore);
                    float closestHit = float.MaxValue;
                    for (int i = 0; i < obsHits.Length; i++)
                    {
                        Collider c = obsHits[i].collider;
                        if (c == null || c.transform.IsChildOf(transform) || c.transform.IsChildOf(playerTarget)) continue;
                        if (obsHits[i].distance < closestHit)
                        {
                            closestHit = obsHits[i].distance;
                            blockNormal = obsHits[i].normal;
                            blocked = true;
                        }
                    }

                    Vector3 candidateStep = desiredMove;
                    if (blocked)
                    {
                        Vector3 slideDir = Vector3.ProjectOnPlane(desiredMove, new Vector3(blockNormal.x, 0f, blockNormal.z));
                        if (slideDir.sqrMagnitude > 0.000001f &&
                            !Physics.SphereCast(waistOrigin, 0.26f, slideDir.normalized, out _, slideDir.magnitude + 0.3f, ~0, QueryTriggerInteraction.Ignore))
                        {
                            candidateStep = slideDir;
                        }
                        else
                        {
                            candidateStep = Vector3.zero;
                        }
                    }

                    // 이동하려는 발밑에 실제 바닥이 있고, 담당 구역(maxRoamRadius) 안이며 플레이어 몸과 겹치지 않을 때만 전진
                    if (candidateStep.sqrMagnitude > 0.000001f)
                    {
                        Vector3 steppedPos = nextPos + candidateStep;
                        Vector3 diffToPlayer = new Vector3(steppedPos.x - playerTarget.position.x, 0f, steppedPos.z - playerTarget.position.z);
                        Vector3 diffToPost = new Vector3(steppedPos.x - guardPostPos.x, 0f, steppedPos.z - guardPostPos.z);
                        bool withinSector = diffToPost.magnitude <= maxRoamRadius || diffToPost.magnitude < Vector3.Distance(transform.position, guardPostPos);
                        if (withinSector && diffToPlayer.magnitude >= 1.25f && TrySampleFloor(steppedPos, out float steppedFloorY))
                        {
                            nextPos = steppedPos;
                            floorY = Mathf.Lerp(floorY, steppedFloorY, Time.deltaTime * 12f);
                        }
                    }
                }
            }
            else if (TrySampleFloor(nextPos, out float idleFloorY))
            {
                floorY = Mathf.Lerp(floorY, idleFloorY, Time.deltaTime * 12f);
            }

            nextPos.y = floorY;
            transform.position = nextPos;

            // 플레이어를 향해 사격 수행
            TryShootAtPlayer(dist);
        }

        // Kinemation 전신 애니메이션 상태 갱신
        if (kinemationAnim != null)
        {
            float movedSpeed = Vector3.Distance(prevPos, transform.position) / Mathf.Max(0.0001f, Time.deltaTime);
            bool movingNow = movedSpeed > 0.1f;
            float leanPeek = holdAngleTactic ? Mathf.Sin((Time.time + strafeSeed) * 1.35f) * 0.65f : 0f;
            kinemationAnim.SetSituationalState(
                movingNow,
                false,
                false,
                true,
                false,
                dist <= detectRange,
                true,
                Mathf.Clamp01(movedSpeed / 2.2f),
                new Vector2(0f, movingNow ? 1f : 0f),
                leanPeek,
                0f,
                0f,
                hitFlinchTimer > 0f ? 1f : 0f,
                0f);
        }
    }

    /// <summary>
    /// 발밑의 유효한 바닥 콜라이더 높이를 탐색합니다 (자신·플레이어·트리거 제외, 경사면/바닥 법선 검사 포함).
    /// </summary>
    private bool TrySampleFloor(Vector3 pos, out float sampledY)
    {
        RaycastHit[] hits = Physics.RaycastAll(pos + Vector3.up * 1.15f, Vector3.down, 2.45f, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i].collider;
            if (c == null || c.transform.IsChildOf(transform)) continue;
            if (playerTarget != null && c.transform.IsChildOf(playerTarget)) continue;
            if (hits[i].normal.y < 0.70f) continue;
            sampledY = hits[i].point.y;
            return true;
        }
        sampledY = floorY;
        return false;
    }

    /// <summary>
    /// 상대 NPC가 플레이어를 실제 시야에 포착했을 때만 SCAR-L을 발사합니다.
    /// - 앉기(Crouch) 높이 / 피킹(Q·E) 머리 위치를 반영해 엄폐물(상자·선반·드럼통·벽·기둥) 뒤에 숨어 있으면 절대 쏘지 않음
    /// - 적 총구가 엄폐물에 파묻힌 상태로 벽을 뚫고 쏘는 현상 방지
    /// </summary>
    private void TryShootAtPlayer(float distToPlayer)
    {
        if (playerController == null || playerController.isDead) return;
        if (Time.time < nextEnemyFireTime || hitFlinchTimer > 0f) return;
        if (distToPlayer > detectRange) return;

        Vector3 enemyEyeOrigin = transform.position + Vector3.up * 1.48f;
        Vector3 muzzlePos = equippedWeapon != null
            ? equippedWeapon.transform.TransformPoint(new Vector3(0f, 0.06f, 0.52f))
            : transform.position + Vector3.up * 1.32f + transform.forward * 0.45f;

        // 적 몸통(눈)과 총구 사이에 벽/상자가 끼어 있으면(엄폐물에 총이 박힌 상태) 사격 금지
        Vector3 eyeToMuzzle = muzzlePos - enemyEyeOrigin;
        float muzzleDist = eyeToMuzzle.magnitude;
        if (muzzleDist > 0.05f)
        {
            RaycastHit[] muzzleCheck = Physics.RaycastAll(enemyEyeOrigin, eyeToMuzzle / muzzleDist, muzzleDist, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < muzzleCheck.Length; i++)
            {
                Collider c = muzzleCheck[i].collider;
                if (c == null || c.transform.IsChildOf(transform)) continue;
                if (!c.transform.IsChildOf(playerTarget))
                {
                    nextEnemyFireTime = Time.time + 0.35f;
                    return;
                }
            }
        }

        // 플레이어의 실제 현재 키(서기 1.8m / 앉기 1.0m)와 피킹 카메라 위치 기준 가슴·머리 좌표 계산
        GetActualPlayerAimPoints(out Vector3 actualChestPos, out Vector3 actualHeadPos);

        Vector3 validTargetPos;
        if (HasUnobstructedShotToPoint(enemyEyeOrigin, actualChestPos) &&
            HasUnobstructedShotToPoint(muzzlePos, actualChestPos))
        {
            validTargetPos = actualChestPos;
        }
        else if (HasUnobstructedShotToPoint(enemyEyeOrigin, actualHeadPos) &&
                 HasUnobstructedShotToPoint(muzzlePos, actualHeadPos))
        {
            validTargetPos = actualHeadPos;
        }
        else
        {
            // 엄폐물 뒤에 가려져 있으면 사격 보류
            nextEnemyFireTime = Time.time + 0.35f;
            return;
        }

        nextEnemyFireTime = Time.time + fireInterval;

        if (kinemationAnim != null)
        {
            kinemationAnim.TriggerAnimatorShoot();
        }

        if (bulletTracer != null)
        {
            bulletTracer.SetPosition(0, muzzlePos);
            bulletTracer.SetPosition(1, validTargetPos + Random.insideUnitSphere * 0.05f);
            bulletTracer.enabled = true;
            tracerHideTime = Time.time + 0.085f;
        }

        playerController.TakeDamage(1, muzzlePos);
    }

    private void GetActualPlayerAimPoints(out Vector3 chestPos, out Vector3 headPos)
    {
        CharacterController pcc = playerTarget != null ? playerTarget.GetComponent<CharacterController>() : null;
        float pHeight = pcc != null ? pcc.height : (playerController != null && playerController.IsCrouching ? 1.0f : 1.8f);
        chestPos = playerTarget.position + Vector3.up * (pHeight * 0.56f);

        if (playerController != null && playerController.cameraTransform != null && !playerController.isThirdPerson)
        {
            headPos = playerController.cameraTransform.position;
        }
        else
        {
            headPos = playerTarget.position + Vector3.up * Mathf.Max(0.45f, pHeight - 0.16f);
        }
    }

    /// <summary>
    /// 시작점(fromOrigin)에서 목표점(targetPoint)까지 엄폐물(상자·선반·벽·기둥·드럼통)에 막히지 않고
    /// 실제로 플레이어 콜라이더에 도달하는지 Raycast + SphereCast(0.08m)로 엄격히 검사합니다.
    /// </summary>
    private bool HasUnobstructedShotToPoint(Vector3 fromOrigin, Vector3 targetPoint)
    {
        if (playerTarget == null) return false;
        Vector3 dir = targetPoint - fromOrigin;
        float dist = dir.magnitude;
        if (dist < 0.05f) return true;
        Vector3 normDir = dir / dist;

        // 1) 중심 Raycast: 플레이어 콜라이더에 직접 닿기 전에 어떤 장애물도 없어야 함
        RaycastHit[] rayHits = Physics.RaycastAll(fromOrigin, normDir, dist + 0.55f, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(rayHits, (a, b) => a.distance.CompareTo(b.distance));
        bool hitPlayerRay = false;
        for (int i = 0; i < rayHits.Length; i++)
        {
            Collider col = rayHits[i].collider;
            if (col == null || col.transform.IsChildOf(transform)) continue;
            if (col.transform.IsChildOf(playerTarget))
            {
                hitPlayerRay = true;
                break;
            }
            return false; // 플레이어보다 앞에 엄폐물/벽 존재
        }
        if (!hitPlayerRay) return false;

        // 2) 반경 0.08m SphereCast: 선반 틈새나 엄폐물 모서리 미세 틈을 뚫고 쏘는 현상 방지
        RaycastHit[] sphereHits = Physics.SphereCastAll(fromOrigin, 0.08f, normDir, dist, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(sphereHits, (a, b) => a.distance.CompareTo(b.distance));
        for (int i = 0; i < sphereHits.Length; i++)
        {
            Collider col = sphereHits[i].collider;
            if (col == null || col.transform.IsChildOf(transform)) continue;
            if (col.transform.IsChildOf(playerTarget)) return true;
            return false;
        }

        return true;
    }

    public void SetAlerted()
    {
        if (isAlerted) return;
        isAlerted = true;
        nextEnemyFireTime = Mathf.Max(nextEnemyFireTime, Time.time + Random.Range(0.75f, 1.15f));
    }

    public void AlertFromNearbyCombat(Vector3 soundPos)
    {
        if (isDefeated || isAlerted) return;
        if (Mathf.Abs(soundPos.y - transform.position.y) > 3.0f) return;
        float horizDist = Vector3.Distance(
            new Vector3(soundPos.x, 0f, soundPos.z),
            new Vector3(transform.position.x, 0f, transform.position.z));
        if (horizDist <= 11.5f)
        {
            SetAlerted();
        }
    }

    private bool HasDirectLineOfSightToPlayer()
    {
        if (playerTarget == null) return false;
        Vector3 eyePos = transform.position + Vector3.up * 1.52f;
        GetActualPlayerAimPoints(out Vector3 actualChestPos, out Vector3 actualHeadPos);
        return HasUnobstructedShotToPoint(eyePos, actualHeadPos) || HasUnobstructedShotToPoint(eyePos, actualChestPos);
    }

    public void TakeHit(bool headshot, Vector3 hitDirection)
    {
        if (isDefeated) return;
        SetAlerted();
        if (spawner != null) spawner.AlertNearbySuspects(transform.position);

        if (headshot)
        {
            isDefeated = true;
            if (bulletTracer != null) bulletTracer.enabled = false;
            if (kinemationAnim != null) kinemationAnim.enabled = false;
            TriggerDefeatRagdoll(hitDirection * 1.25f);
            if (spawner != null)
            {
                spawner.OnSuspectNeutralized(this);
            }
            Neutralized?.Invoke(this, true);
            Destroy(gameObject, 1.1f);
        }
        else
        {
            bodyHits++;
            hitFlinchTimer = 0.22f;
            if (kinemationAnim != null) kinemationAnim.TriggerAnimatorShoot();

            Vector3 knockDir = new Vector3(hitDirection.x, 0f, hitDirection.z).normalized;
            if (knockDir.sqrMagnitude > 0.01f && !Physics.Raycast(transform.position + Vector3.up * 0.9f, knockDir, 0.5f))
            {
                transform.position += knockDir * 0.10f;
            }

            if (bodyHits >= 3)
            {
                isDefeated = true;
                if (bulletTracer != null) bulletTracer.enabled = false;
                if (kinemationAnim != null) kinemationAnim.enabled = false;
                TriggerDefeatRagdoll(hitDirection);
                if (spawner != null)
                {
                    spawner.OnSuspectNeutralized(this);
                }
                Neutralized?.Invoke(this, false);
                Destroy(gameObject, 1.2f);
            }
        }
    }

    private void TriggerDefeatRagdoll(Vector3 hitDirection)
    {
        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.isKinematic = false;
            rb.AddForce(hitDirection * 6.5f + Vector3.up * 2.0f, ForceMode.Impulse);
            rb.AddTorque(Random.insideUnitSphere * 10f, ForceMode.Impulse);
        }
    }
}

public class HitZone : MonoBehaviour
{
    public TargetDummy Owner;
    public bool IsHead;
}
