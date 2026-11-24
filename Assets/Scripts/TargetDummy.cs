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
    public float detectRange = 36f;

    [Tooltip("체크 시 자리를 지키며 좌우 피킹 위주로 교전 (Ambush / Hold Angle)")]
    public bool holdAngleTactic = false;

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
    private float floorY = 0.131f;
    private float strafeSeed;
    private float anchorX;
    private float hitFlinchTimer = 0f;
    private float nextEnemyFireTime = 0f;
    private float tracerHideTime = -1f;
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
        if (Physics.Raycast(transform.position + Vector3.up * 1.0f, Vector3.down, out RaycastHit floorHit, 2.5f))
        {
            floorY = floorHit.point.y;
        }
        else if (player != null)
        {
            floorY = player.position.y;
        }

        strafeSeed = Random.Range(0f, 100f);
        holdAngleTactic = Random.value < 0.45f;
        moveSpeed = Random.Range(1.25f, 1.70f);
        stoppingDistance = holdAngleTactic ? Random.Range(7.5f, 12.0f) : Random.Range(5.5f, 8.5f);
        fireInterval = Random.Range(1.15f, 1.55f);
        nextEnemyFireTime = Time.time + Random.Range(0.75f, 1.25f);

        Vector3 startPos = transform.position;
        startPos.y = floorY;
        transform.position = startPos;
        anchorX = startPos.x;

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

        if (dist <= detectRange && dist > 0.01f)
        {
            Quaternion targetRot = Quaternion.LookRotation(flatDir.normalized, Vector3.up);
            if (hitFlinchTimer > 0f)
            {
                targetRot *= Quaternion.Euler(-10f * (hitFlinchTimer / 0.22f), 8f, 0f);
            }
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * turnSpeed);

            Vector3 nextPos = transform.position;
            bool bothInCentralTunnel = Mathf.Abs(transform.position.x - (-47.53f)) < 1.35f
                                       && Mathf.Abs(playerTarget.position.x - (-47.53f)) < 1.35f
                                       && playerTarget.position.y < 0.85f;

            if (hitFlinchTimer <= 0f)
            {
                Vector3 desiredMove = Vector3.zero;
                if (dist > stoppingDistance)
                {
                    float advanceFactor = holdAngleTactic ? 0.55f : 1.0f;
                    desiredMove = flatDir.normalized * (moveSpeed * advanceFactor * Time.deltaTime);
                }
                else if (dist < stoppingDistance - 2.2f)
                {
                    desiredMove = -flatDir.normalized * (moveSpeed * 0.65f * Time.deltaTime);
                }

                // 실내/문틀 벽면에 막히지 않는 경우에만 전진/후퇴 적용
                if (desiredMove.sqrMagnitude > 0.00001f)
                {
                    Vector3 waistOrigin = transform.position + Vector3.up * 0.9f;
                    if (!Physics.Raycast(waistOrigin, desiredMove.normalized, 0.55f))
                    {
                        nextPos += desiredMove;
                    }
                }

                if (bothInCentralTunnel)
                {
                    float strafeWave = Mathf.Sin((Time.time + strafeSeed) * 1.35f) * 0.42f * strafeScale;
                    float targetX = Mathf.Clamp(anchorX + strafeWave, -48.28f, -46.75f);
                    nextPos.x = Mathf.Lerp(nextPos.x, targetX, Time.deltaTime * 2.2f);
                }
                else
                {
                    // 실내 공간에서는 좌우(Right 벡터) 방향으로 벽 충돌을 확인하며 자연스럽게 피킹/기동
                    float strafeVel = Mathf.Cos((Time.time + strafeSeed) * 1.35f) * 0.45f * strafeScale * Time.deltaTime;
                    Vector3 strafeDir = transform.right * Mathf.Sign(strafeVel);
                    if (!Physics.Raycast(transform.position + Vector3.up * 0.9f, strafeDir, 0.55f))
                    {
                        nextPos += transform.right * strafeVel;
                    }
                }
            }

            if (bothInCentralTunnel)
            {
                nextPos.x = Mathf.Clamp(nextPos.x, -48.32f, -46.72f);
            }

            // 실내 바닥 및 계단 높이를 근거리 하향 레이캐스트로 추적 (천장 스냅 방지를 위해 +1.0m에서만 아래로 검사)
            if (Physics.Raycast(nextPos + Vector3.up * 1.05f, Vector3.down, out RaycastHit groundHit, 2.3f))
            {
                if (!groundHit.collider.transform.IsChildOf(transform) && !groundHit.collider.transform.IsChildOf(playerTarget))
                {
                    floorY = Mathf.Lerp(floorY, groundHit.point.y, Time.deltaTime * 12f);
                }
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
    /// 상대 NPC가 플레이어를 시야에 포착하면 SCAR-L을 발사하여 플레이어 체력을 1씩 깎습니다 (총 6발 피격 시 플레이어 사망).
    /// </summary>
    private void TryShootAtPlayer(float distToPlayer)
    {
        if (playerController == null || playerController.isDead) return;
        if (Time.time < nextEnemyFireTime || hitFlinchTimer > 0f) return;
        if (distToPlayer > detectRange) return;

        Vector3 muzzlePos = equippedWeapon != null
            ? equippedWeapon.transform.TransformPoint(new Vector3(0f, 0.06f, 0.52f))
            : transform.position + Vector3.up * 1.32f + transform.forward * 0.45f;
        Vector3 targetChestPos = playerTarget.position + Vector3.up * 1.25f;
        Vector3 fireDir = (targetChestPos - muzzlePos).normalized;
        float checkDist = Vector3.Distance(muzzlePos, targetChestPos);

        // 벽 너머에서는 쏘지 않도록 시야(Line of Sight) 확인
        RaycastHit[] hits = Physics.RaycastAll(muzzlePos, fireDir, checkDist);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null || col.isTrigger) continue;
            if (col.transform.IsChildOf(transform)) continue;
            if (col.transform.IsChildOf(playerTarget))
            {
                break; // 플레이어에게 도달 성공
            }
            // 중간에 벽이나 장애물이 가로막고 있으면 사격 보류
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
            bulletTracer.SetPosition(1, targetChestPos + Random.insideUnitSphere * 0.08f);
            bulletTracer.enabled = true;
            tracerHideTime = Time.time + 0.085f;
        }

        playerController.TakeDamage(1);
    }

    public void TakeHit(bool headshot, Vector3 hitDirection)
    {
        if (isDefeated) return;

        if (headshot)
        {
            isDefeated = true;
            if (bulletTracer != null) bulletTracer.enabled = false;
            if (kinemationAnim != null) kinemationAnim.enabled = false;
            TriggerDefeatRagdoll(hitDirection * 1.25f);
            Neutralized?.Invoke(this, true);
            if (spawner != null)
            {
                spawner.OnSuspectNeutralized(this);
            }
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
                Neutralized?.Invoke(this, false);
                if (spawner != null)
                {
                    spawner.OnSuspectNeutralized(this);
                }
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
