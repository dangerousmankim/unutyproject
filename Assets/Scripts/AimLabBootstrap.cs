using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Kinemation.SightsAligner;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
#endif

/// <summary>
/// Ready or Not 스타일 CQB 전술 작전 부트스트랩, Kinemation 상황별 플레이어 애니메이션 세팅 및 구역(Sector) 기반 용의자 스포너
/// </summary>
public class AimLabBootstrap : MonoBehaviour
{
    private const string PlayerDummyPrefabPath = "Assets/Kevin Iglesias/Human Character Dummy/Prefabs/HumanDummy_M White.prefab";
    private const string EnemyRedPrefabPath = "Assets/Kevin Iglesias/Human Character Dummy/Prefabs/HumanDummy_M Red.prefab";
    private const string EnemyYellowPrefabPath = "Assets/Kevin Iglesias/Human Character Dummy/Prefabs/HumanDummy_M Yellow.prefab";
    private const string RedMatPath = "Assets/Kevin Iglesias/Human Character Dummy/Materials/HumanDummy_Red.mat";

    private const string ScarSimplePrefabPath = "Assets/Serrage_CGArt/ShooterWeaponSet/Resource/WEAPON/AR/SCAR_L/Prefabs/AR_SCARL.3_simple.prefab";
    private const string ScarFullPrefabPath = "Assets/Serrage_CGArt/ShooterWeaponSet/Prefabs/WEAPON/AR/SCAR_L/AR_SCARL.3.prefab";
    private const string ScarMatPath = "Assets/Serrage_CGArt/ShooterWeaponSet/Resource/WEAPON/AR/SCAR_L/Materials/M_AR_FNSCARL_RAR3.mat";
    private const string ScarAnimatorPath = "Assets/Serrage_CGArt/ShooterWeaponSet/Resource/WEAPON/AR/SCAR_L/Animation/Gun_Animator.controller";
    private const string ScarAlbedoPath = "Assets/Serrage_CGArt/ShooterWeaponSet/Resource/WEAPON/AR/SCAR_L/Materials/Texture/T_AR_FNSCARL_RAR3_Albedo.psd";
    private const string ScarNormalPath = "Assets/Serrage_CGArt/ShooterWeaponSet/Resource/WEAPON/AR/SCAR_L/Materials/Texture/T_AR_FNSCARL_RAR3_Normal.psd";

    private const string ScopeAttachmentPath = "Assets/Serrage_CGArt/ShooterWeaponSet/Prefabs/SET/SCOPE/SCOPE_ARMGDMRSMGSG_BRAVO4_Simple.prefab";
    private const string MagAttachmentPath = "Assets/Serrage_CGArt/ShooterWeaponSet/Prefabs/SET/MAG/MAG_ARSMG_2.prefab";
    private const string GripAttachmentPath = "Assets/Serrage_CGArt/ShooterWeaponSet/Prefabs/SET/GRIP/GRIP_2.prefab";
    private const string LaserAttachmentPath = "Assets/Serrage_CGArt/ShooterWeaponSet/Prefabs/SET/FLASHLIGHT/LASER_ARMGSMGSG_1.prefab";

    private const string KinemationAimDataPath = "Assets/Kinemation/SightsAligner/SCARL_TargetAimData.asset";
    private const string KinemationAnimDir = "Assets/Kinemation/SightsAligner/Animations";
    private const string KinemationControllerPath = "Assets/Kinemation/SightsAligner/Animations/Kinemation_PlayerAnimator.controller";

    [Header("--- [플레이어 및 상대 AI 에셋 설정] ---")]
    [Tooltip("현재 씬의 플레이어 Transform (Player_HumanDummy)")]
    [SerializeField] private Transform playerTransform;

    [Tooltip("상대방 AI로 생성할 Human Character Dummy 프리팹")]
    [SerializeField] private GameObject enemyDummyPrefab;

    [Tooltip("플레이어(흰색)와 구별되는 상대방 AI 기본 머티리얼 (기본: 빨간색)")]
    [SerializeField] private Material primaryEnemyMaterial;

    [Tooltip("플레이어(흰색)와 다른 상대방 AI 색상 머티리얼 목록 (Red, Yellow, Orange, Purple, Blue, Green)")]
    [SerializeField] private Material[] enemyMaterials;

    [Tooltip("체크 시 스폰되는 AI마다 플레이어와 다른 색상 머티리얼들을 랜덤 적용 (해제 시 primaryEnemyMaterial 단일 적용)")]
    [SerializeField] private bool useRandomEnemyColors = false;

    [Header("--- [SCAR-L 무기, 4종 부착물 및 애니메이션 설정 (Serrage_CGArt)] ---")]
    [Tooltip("모든 사람 에셋(플레이어 및 상대 AI)에 장착할 SCAR-L 프리팹")]
    [SerializeField] private GameObject scarWeaponPrefab;

    [Tooltip("모든 SCAR-L 총기 본체에 통일 적용할 머티리얼 (M_AR_FNSCARL_RAR3.mat)")]
    [SerializeField] private Material scarUnifiedMaterial;

    [Tooltip("플레이어의 SCAR-L에 사용할 애니메이터 컨트롤러 (Gun_Animator.controller)")]
    [SerializeField] private RuntimeAnimatorController scarAnimatorController;

    [Tooltip("플레이어 본체에 사용할 Kinemation 애니메이터 컨트롤러")]
    [SerializeField] private RuntimeAnimatorController playerKinemationController;

    [Tooltip("SCAR-L 상단 레일 부착물: Bravo4 4배율 조준경 (SCOPE_ARMGDMRSMGSG_BRAVO4_Simple)")]
    [SerializeField] private GameObject scopeAttachmentPrefab;

    [Tooltip("SCAR-L 하부 탄창 부착물: 전술 탄창 (MAG_ARSMG_2)")]
    [SerializeField] private GameObject magAttachmentPrefab;

    [Tooltip("SCAR-L 하단 총열 수직 그립 부착물 (GRIP_2)")]
    [SerializeField] private GameObject gripAttachmentPrefab;

    [Tooltip("SCAR-L 측면 AN/PEQ-15 레이저 표적지시기 부착물 (LASER_ARMGSMGSG_1)")]
    [SerializeField] private GameObject laserAttachmentPrefab;

    [Header("--- [Ready or Not 스타일 CQB 구역별 스폰 설정] ---")]
    [Tooltip("플레이어가 시작 지점에서 이 거리(m) 이상 전진했을 때 첫 CQB 구역 용의자 출현")]
    [SerializeField] private float triggerMoveDistance = 1.5f;

    [Tooltip("한 구역(Sector)에서 출현하는 용의자 수 (CQB 단독 작전 기준 1~2명)")]
    [SerializeField] private int targetCount = 1;

    [Tooltip("다음 터널 구역으로 이 거리(m)만큼 전진할 때마다 새로운 용의자(1~2명) 출현")]
    [SerializeField] private float additionalSpawnMoveDistance = 15f;

    [Tooltip("상대 NPC 스폰 빈도 배율 (1.0 = 기존, 0.95 = 5% 감소). 낮을수록 더 멀리 전진해야 다음 NPC 출현")]
    [Range(0.5f, 1.5f)]
    [SerializeField] private float spawnFrequencyScale = 0.95f;

    [Tooltip("용의자를 제압한 지점 기준 이 반경(m) 안은 클리어 구역으로 처리되어 NPC가 재등장하지 않음")]
    [SerializeField] private float clearedZoneRadius = 12f;
    private readonly List<Vector3> clearedZones = new List<Vector3>();

    [Tooltip("좁은 터널 내 동시 최대 교전 용의자 수 (최대 2명)")]
    [SerializeField] private int maxActiveEnemies = 2;

    [Header("--- [지하철 터널 CQB 교전 스폰 범위] ---")]
    [Tooltip("플레이어 전방 용의자 출현 거리 범위 (m)")]
    [SerializeField] private Vector2 spawnForwardRange = new Vector2(11f, 22f);

    [Tooltip("지하철 터널 내부 중앙 바닥 좌우(X축) 랜덤 범위")]
    [SerializeField] private Vector2 tunnelXRange = new Vector2(-48.25f, -46.80f);

    [Tooltip("지하철 터널 내부 전후(Z축) 전체 안전 범위")]
    [SerializeField] private Vector2 tunnelZBounds = new Vector2(32f, 185f);

    private Vector3 playerStartPos;
    private Vector3 lastSpawnTriggerPos;
    private bool hasTriggeredInitialWave = false;
    private bool wasPlayerIndoors = false;
    private int clearedSectorsCount = 0;
    private Transform enemyContainer;
    private readonly List<TargetDummy> activeEnemies = new List<TargetDummy>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureRuntimeSpawnerExists()
    {
        AimLabBootstrap existing = Object.FindFirstObjectByType<AimLabBootstrap>();
        if (existing == null)
        {
            GameObject spawnerObj = new GameObject("EnemyAI_Spawner");
            existing = spawnerObj.AddComponent<AimLabBootstrap>();
        }
        else if (!existing.gameObject.activeInHierarchy || !existing.enabled)
        {
            existing.gameObject.SetActive(true);
            existing.enabled = true;
        }
    }

    private void Awake()
    {
        triggerMoveDistance = 1.5f;
        if (targetCount < 1 || targetCount > 2) targetCount = 1;
        maxActiveEnemies = 2;
        additionalSpawnMoveDistance = 15f;
        tunnelXRange = new Vector2(-48.25f, -46.80f);
        spawnForwardRange = new Vector2(11f, 22f);
        tunnelZBounds = new Vector2(32f, 185f);

        ResolveAssets();
        FindOrAssignPlayer();
        EnsurePlayerEquippedAtRuntime();

        GameObject containerObj = GameObject.Find("Enemy_AI_Container");
        if (containerObj == null)
        {
            containerObj = new GameObject("Enemy_AI_Container");
        }
        enemyContainer = containerObj.transform;
    }

    private void EnsurePlayerEquippedAtRuntime()
    {
        if (playerTransform == null || scarWeaponPrefab == null) return;

        Transform extraTps = playerTransform.Find("SCAR_L_TPS");
        if (extraTps != null) Destroy(extraTps.gameObject);

        PlayerControllers.FPP_PlayerController fpp = playerTransform.GetComponent<PlayerControllers.FPP_PlayerController>();
        Transform camTrans = fpp != null && fpp.cameraTransform != null
            ? fpp.cameraTransform
            : playerTransform.Find("PlayerCamera");

        if (camTrans == null) return;

        Transform existingGun = camTrans.Find("SCAR_L");
        if (existingGun == null) existingGun = camTrans.Find("SCAR_L_FPS");

        GameObject fpsGun;
        if (existingGun == null)
        {
            fpsGun = Instantiate(scarWeaponPrefab, camTrans);
            fpsGun.name = "SCAR_L";
            fpsGun.transform.localPosition = new Vector3(0.22f, -0.22f, 0.48f);
            fpsGun.transform.localRotation = Quaternion.identity;
            fpsGun.transform.localScale = Vector3.one;
        }
        else
        {
            fpsGun = existingGun.gameObject;
        }

        TargetDummy.AttachWeaponAttachments(
            fpsGun,
            scopeAttachmentPrefab,
            magAttachmentPrefab,
            gripAttachmentPrefab,
            laserAttachmentPrefab);

        foreach (Collider wCol in fpsGun.GetComponentsInChildren<Collider>(true))
        {
            Destroy(wCol);
        }

        Animator anim = fpsGun.GetComponentInChildren<Animator>(true);
        if (anim == null) anim = fpsGun.AddComponent<Animator>();
        if (scarAnimatorController != null) anim.runtimeAnimatorController = scarAnimatorController;
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        if (scarUnifiedMaterial != null)
            TargetDummy.ApplyUnifiedWeaponMaterial(fpsGun, scarUnifiedMaterial);

        // 플레이어 캐릭터 본체에 Kinemation 애니메이터 및 CoreAnimComponent 연결 보장
        Animator playerAnim = playerTransform.GetComponent<Animator>();
        if (playerAnim == null) playerAnim = playerTransform.gameObject.AddComponent<Animator>();
        if (playerKinemationController != null)
        {
            playerAnim.runtimeAnimatorController = playerKinemationController;
        }
        playerAnim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        CoreAnimComponent coreAnim = playerTransform.GetComponent<CoreAnimComponent>();
        if (coreAnim == null) coreAnim = playerTransform.gameObject.AddComponent<CoreAnimComponent>();
        coreAnim.SetupBones();

        if (fpp != null)
        {
            fpp.magazineSize = 30;
            fpp.currentAmmo = 30;
            fpp.fpsWeaponObject = fpsGun;
            fpp.weaponAnimator = anim;
            fpp.playerAnimator = playerAnim;
            fpp.kinemationComponent = coreAnim;
            fpp.SetupWeaponReferences();
        }
    }

    private void Start()
    {
        if (playerTransform != null)
        {
            playerStartPos = playerTransform.position;
            lastSpawnTriggerPos = playerStartPos;
        }
    }

    private void Update()
    {
        if (playerTransform == null)
        {
            FindOrAssignPlayer();
            if (playerTransform != null)
            {
                playerStartPos = playerTransform.position;
                lastSpawnTriggerPos = playerStartPos;
            }
            return;
        }

        for (int i = activeEnemies.Count - 1; i >= 0; i--)
        {
            if (activeEnemies[i] == null)
            {
                activeEnemies.RemoveAt(i);
            }
        }

        bool isPlayerIndoors = IsPlayerInIndoorZone();
        bool playerInClearedZone = IsInClearedZone(playerTransform.position);

        // 0. 플레이어가 터널에서 실내(TechRoom / 복도 / 계단실 등)로 진입하면 즉시 실내 내부에 상대 NPC 스폰 보장
        //    (단, 이미 용의자를 제압한 클리어 구역이면 재등장시키지 않음)
        if (isPlayerIndoors && !wasPlayerIndoors && playerInClearedZone)
        {
            wasPlayerIndoors = true;
            lastSpawnTriggerPos = playerTransform.position;
        }
        if (isPlayerIndoors && !wasPlayerIndoors)
        {
            wasPlayerIndoors = true;
            hasTriggeredInitialWave = true;
            lastSpawnTriggerPos = playerTransform.position;
            clearedSectorsCount++;

            // 터널 멀리에 남아 있는 기존 NPC가 정원을 채우고 있다면 실내 교전을 위해 정리
            if (activeEnemies.Count >= maxActiveEnemies)
            {
                for (int i = activeEnemies.Count - 1; i >= 0; i--)
                {
                    if (activeEnemies[i] != null)
                    {
                        float d = Vector3.Distance(activeEnemies[i].transform.position, playerTransform.position);
                        bool enemyInTunnel = Mathf.Abs(activeEnemies[i].transform.position.x - (-47.53f)) < 1.8f;
                        if (d > 14f || enemyInTunnel)
                        {
                            Destroy(activeEnemies[i].gameObject);
                            activeEnemies.RemoveAt(i);
                            break;
                        }
                    }
                }
            }

            if (activeEnemies.Count < maxActiveEnemies)
            {
                SpawnTarget(0.1f);
            }
            return;
        }
        wasPlayerIndoors = isPlayerIndoors;

        // 1. 첫 CQB 구역 진입: 시작 위치에서 1.5m 이상 전진하면 전방에 용의자 배치
        if (!hasTriggeredInitialWave)
        {
            float movedFromStart = Vector3.Distance(
                new Vector3(playerTransform.position.x, 0f, playerTransform.position.z),
                new Vector3(playerStartPos.x, 0f, playerStartPos.z)
            );

            if (movedFromStart >= triggerMoveDistance)
            {
                hasTriggeredInitialWave = true;
                lastSpawnTriggerPos = playerTransform.position;
                clearedSectorsCount = 1;

                int firstSectorCount = Mathf.Clamp(targetCount, 1, maxActiveEnemies);
                Debug.Log($"[CQB 작전] 1구역 진입: 전방에 무장 용의자 {firstSectorCount}명 식별됨.");

                for (int i = 0; i < firstSectorCount; i++)
                {
                    SpawnTarget(i * 0.25f);
                }
            }
        }
        else
        {
            // 클리어한 구역 안에서는 새 스폰 대기 거리를 누적하지 않음 (구역을 벗어나 새 구역으로 전진해야 다음 NPC 출현)
            if (playerInClearedZone)
            {
                lastSpawnTriggerPos = playerTransform.position;
                return;
            }

            // 2. 다음 터널 또는 실내 구역 전진 시
            float movedSinceLastWave = Vector3.Distance(
                playerTransform.position,
                lastSpawnTriggerPos
            );

            float requiredAdvance = isPlayerIndoors
                ? 7.5f
                : ((activeEnemies.Count == 0) ? 10f : additionalSpawnMoveDistance);

            // 스폰 빈도 배율 적용 (0.95 = 기존 대비 5% 감소 → 필요 전진 거리가 약 5.3% 늘어남)
            requiredAdvance /= Mathf.Clamp(spawnFrequencyScale, 0.1f, 2f);

            // 멀리 뒤처진 적(> 32m)은 자동 회수하여 현재 구역(실내/터널)에 새로운 적이 나오도록 보장
            for (int i = activeEnemies.Count - 1; i >= 0; i--)
            {
                if (activeEnemies[i] != null &&
                    Vector3.Distance(activeEnemies[i].transform.position, playerTransform.position) > 32f)
                {
                    Destroy(activeEnemies[i].gameObject);
                    activeEnemies.RemoveAt(i);
                }
            }

            if (movedSinceLastWave >= requiredAdvance && activeEnemies.Count < maxActiveEnemies)
            {
                lastSpawnTriggerPos = playerTransform.position;
                clearedSectorsCount++;

                int sectorSuspects = Mathf.Clamp(targetCount, 1, maxActiveEnemies);
                int spawnNeed = Mathf.Min(sectorSuspects, maxActiveEnemies - activeEnemies.Count);
                for (int i = 0; i < spawnNeed; i++)
                {
                    SpawnTarget(i * 0.3f);
                }
            }
        }
    }

    private bool IsPlayerInIndoorZone()
    {
        if (playerTransform == null) return false;
        Vector3 p = playerTransform.position;
        // 중앙 지하철 터널(x ≈ -48.5 ~ -46.5, y ≈ 0.13) 바깥쪽 방/복도/계단/2층 이상은 모두 실내 구역으로 판정
        return Mathf.Abs(p.x - (-47.53f)) > 1.95f || p.y > 0.85f;
    }

    public void OnSuspectNeutralized(TargetDummy suspect)
    {
        activeEnemies.Remove(suspect);

        // 제압한 용의자 위치와 그때의 플레이어 위치를 클리어 구역으로 기록 → 이 구역에는 다시 NPC가 등장하지 않음
        if (suspect != null) clearedZones.Add(suspect.transform.position);
        if (playerTransform != null) clearedZones.Add(playerTransform.position);
    }

    /// <summary>
    /// 해당 위치가 이미 용의자를 제압한 클리어 구역 안인지 확인합니다. (같은 층 기준, 수평 반경 clearedZoneRadius)
    /// </summary>
    private bool IsInClearedZone(Vector3 pos)
    {
        float r2 = clearedZoneRadius * clearedZoneRadius;
        for (int i = 0; i < clearedZones.Count; i++)
        {
            Vector3 z = clearedZones[i];
            if (Mathf.Abs(z.y - pos.y) > 3f) continue; // 다른 층은 별개 구역
            float dx = z.x - pos.x;
            float dz = z.z - pos.z;
            if (dx * dx + dz * dz <= r2) return true;
        }
        return false;
    }

    public void SpawnTarget(float delay = 0f)
    {
        StartCoroutine(SpawnTargetCoroutine(delay));
    }

    public void ReplaceTarget(float delay = 0f)
    {
    }

    private IEnumerator SpawnTargetCoroutine(float delay)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        if (activeEnemies.Count >= maxActiveEnemies) yield break;

        // 클리어 구역 밖의 스폰 좌표를 찾을 때까지 재시도, 끝내 못 찾으면 이번 스폰은 취소
        Vector3 spawnPos = Vector3.zero;
        bool foundSpawn = false;
        for (int attempt = 0; attempt < 8; attempt++)
        {
            Vector3 candidate = GetRandomTunnelSpawnPosition(activeEnemies.Count + attempt);
            if (!IsInClearedZone(candidate))
            {
                spawnPos = candidate;
                foundSpawn = true;
                break;
            }
        }
        if (!foundSpawn) yield break;

        Quaternion spawnRot = Quaternion.Euler(0f, 180f, 0f);
        if (playerTransform != null)
        {
            Vector3 lookDir = playerTransform.position - spawnPos;
            lookDir.y = 0f;
            if (lookDir.sqrMagnitude > 0.01f)
            {
                spawnRot = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
            }
        }

        GameObject enemyObj = SafeInstantiateEnemyDummy(spawnPos, spawnRot, enemyContainer);
        if (enemyObj != null)
        {
            enemyObj.SetActive(true);
            Material chosenMat = ChooseEnemyMaterial();
            enemyObj.name = $"Suspect_HumanDummy ({clearedSectorsCount}-{activeEnemies.Count + 1})";

            TargetDummy dummy = enemyObj.GetComponent<TargetDummy>();
            if (dummy == null) dummy = enemyObj.AddComponent<TargetDummy>();
            dummy.Configure(
                this,
                playerTransform,
                chosenMat,
                scarWeaponPrefab,
                scarUnifiedMaterial,
                scopeAttachmentPrefab,
                magAttachmentPrefab,
                gripAttachmentPrefab,
                laserAttachmentPrefab);

            activeEnemies.Add(dummy);
        }
    }

    private Vector3 GetRandomTunnelSpawnPosition(int indexHint = 0)
    {
        if (playerTransform != null)
        {
            bool playerIndoors = IsPlayerInIndoorZone();
            bool facingSideDoorway = Mathf.Abs(playerTransform.forward.x) > 0.55f;

            // 플레이어가 실내(방/복도/계단/상층부)에 있거나 측면 실내 출입문을 바라보고 있을 때 실내 바닥 스폰 좌표 탐색
            if (playerIndoors || facingSideDoorway)
            {
                Vector3 pPos = playerTransform.position;
                Vector3 flatFwd = new Vector3(playerTransform.forward.x, 0f, playerTransform.forward.z);
                if (flatFwd.sqrMagnitude < 0.01f) flatFwd = Vector3.forward;
                flatFwd.Normalize();

                float[] candidateAngles = new float[] { 0f, -18f, 18f, -35f, 35f, -55f, 55f, -80f, 80f, 120f, -120f };
                Vector3 chestOrigin = pPos + Vector3.up * 1.05f;

                for (int i = 0; i < candidateAngles.Length; i++)
                {
                    float ang = candidateAngles[(i + indexHint * 2) % candidateAngles.Length] + Random.Range(-7f, 7f);
                    Vector3 rayDir = Quaternion.Euler(0f, ang, 0f) * flatFwd;

                    float maxClearDist = 11.5f;
                    if (Physics.Raycast(chestOrigin, rayDir, out RaycastHit wallHit, 12.5f))
                    {
                        maxClearDist = wallHit.distance - 0.85f;
                    }

                    if (maxClearDist >= 4.2f)
                    {
                        float spawnDist = Random.Range(4.0f, Mathf.Min(9.5f, maxClearDist));
                        Vector3 sampleHoriz = pPos + rayDir * spawnDist;

                        // 플레이어가 터널에 있으면서 문 쪽을 볼 때는 실제로 실내 좌표로 들어간 경우에만 채택
                        if (!playerIndoors && Mathf.Abs(sampleHoriz.x - (-47.53f)) < 2.1f)
                        {
                            continue;
                        }

                        // 천장에 스냅되지 않도록 가슴 높이(+1.1m)에서 아래로만 바닥을 탐색
                        Vector3 sampleFloor = sampleHoriz;
                        if (Physics.Raycast(sampleHoriz + Vector3.up * 1.1f, Vector3.down, out RaycastHit floorHit, 2.8f))
                        {
                            sampleFloor.y = floorHit.point.y;
                        }
                        else
                        {
                            sampleFloor.y = pPos.y;
                        }

                        bool tooCloseToOther = false;
                        for (int e = 0; e < activeEnemies.Count; e++)
                        {
                            if (activeEnemies[e] != null &&
                                Vector3.Distance(activeEnemies[e].transform.position, sampleFloor) < 2.8f)
                            {
                                tooCloseToOther = true;
                                break;
                            }
                        }
                        if (!tooCloseToOther)
                        {
                            return sampleFloor;
                        }
                    }
                }

                // 만약 정면이 좁은 방 막다른 벽이라면 플레이어 기준 열린 방향 아무 곳이나 탐색
                for (int deg = 0; deg < 360; deg += 30)
                {
                    Vector3 rayDir = Quaternion.Euler(0f, deg, 0f) * Vector3.forward;
                    float clearD = 8.0f;
                    if (Physics.Raycast(chestOrigin, rayDir, out RaycastHit wHit, 8.5f))
                    {
                        clearD = wHit.distance - 0.8f;
                    }
                    if (clearD >= 3.5f)
                    {
                        Vector3 fallbackIndoor = pPos + rayDir * Mathf.Min(5.5f, clearD);
                        if (Physics.Raycast(fallbackIndoor + Vector3.up * 1.1f, Vector3.down, out RaycastHit fHit, 2.8f))
                        {
                            fallbackIndoor.y = fHit.point.y;
                        }
                        return fallbackIndoor;
                    }
                }
            }
        }

        float baseZ = playerTransform != null ? playerTransform.position.z : 40.474f;
        float floorY = 0.13097f;
        if (playerTransform != null && Mathf.Abs(playerTransform.position.y - 0.131f) < 0.35f)
        {
            floorY = playerTransform.position.y;
        }

        float dirZ = 1f;
        if (playerTransform != null && playerTransform.forward.z < -0.25f && baseZ > 48f)
        {
            dirZ = -1f;
        }

        for (int attempt = 0; attempt < 15; attempt++)
        {
            float randX;
            if (Random.value < 0.7f)
            {
                randX = (Random.value < 0.5f)
                    ? Random.Range(tunnelXRange.x, tunnelXRange.x + 0.45f)
                    : Random.Range(tunnelXRange.y - 0.45f, tunnelXRange.y);
            }
            else
            {
                randX = Random.Range(tunnelXRange.x, tunnelXRange.y);
            }

            float minDist = spawnForwardRange.x + indexHint * 5.5f;
            float maxDist = spawnForwardRange.y + indexHint * 4.5f;
            float forwardOffset = Random.Range(minDist, maxDist);

            float candidateZ = baseZ + dirZ * forwardOffset;
            if (candidateZ > tunnelZBounds.y || candidateZ < tunnelZBounds.x)
            {
                candidateZ = baseZ - dirZ * forwardOffset;
            }
            candidateZ = Mathf.Clamp(candidateZ, tunnelZBounds.x, tunnelZBounds.y);

            Vector3 candidate = new Vector3(randX, floorY, candidateZ);

            bool tooClose = false;
            for (int i = 0; i < activeEnemies.Count; i++)
            {
                if (activeEnemies[i] != null && Vector3.Distance(activeEnemies[i].transform.position, candidate) < 4.5f)
                {
                    tooClose = true;
                    break;
                }
            }
            if (tooClose && attempt < 12) continue;

            return candidate;
        }

        return new Vector3(-47.53f, floorY, Mathf.Clamp(baseZ + 14f, tunnelZBounds.x, tunnelZBounds.y));
    }

    private Material ChooseEnemyMaterial()
    {
        if (useRandomEnemyColors && enemyMaterials != null && enemyMaterials.Length > 0)
        {
            Material mat = enemyMaterials[Random.Range(0, enemyMaterials.Length)];
            if (mat != null) return mat;
        }

        if (primaryEnemyMaterial != null)
        {
            return primaryEnemyMaterial;
        }

        if (enemyMaterials != null && enemyMaterials.Length > 0)
        {
            return enemyMaterials[0];
        }

        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        if (sh != null)
        {
            Material fallbackMat = new Material(sh);
            Color red = new Color(0.9f, 0.15f, 0.15f, 1f);
            fallbackMat.color = red;
            if (fallbackMat.HasProperty("_BaseColor")) fallbackMat.SetColor("_BaseColor", red);
            return fallbackMat;
        }

        return null;
    }

    private GameObject SafeInstantiateEnemyDummy(Vector3 position, Quaternion rotation, Transform parent)
    {
        if (enemyDummyPrefab != null)
        {
            GameObject obj = parent != null
                ? Instantiate(enemyDummyPrefab, position, rotation, parent)
                : Instantiate(enemyDummyPrefab, position, rotation);
            if (obj != null) return obj;
        }

#if UNITY_EDITOR
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(EnemyRedPrefabPath);
        if (asset == null) asset = AssetDatabase.LoadAssetAtPath<GameObject>(EnemyYellowPrefabPath);
        if (asset != null)
        {
            GameObject obj = parent != null
                ? Instantiate(asset, position, rotation, parent)
                : Instantiate(asset, position, rotation);
            if (obj != null) return obj;
        }
#endif

        GameObject fallback = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        fallback.transform.SetPositionAndRotation(position, rotation);
        if (parent != null) fallback.transform.SetParent(parent, true);
        return fallback;
    }

    private void FindOrAssignPlayer()
    {
        if (playerTransform != null) return;

        GameObject pObj = GameObject.Find("Player_HumanDummy");
        if (pObj == null) pObj = GameObject.FindWithTag("Player");
        if (pObj != null)
        {
            playerTransform = pObj.transform;
        }
    }

    private void ResolveAssets()
    {
#if UNITY_EDITOR
        if (enemyDummyPrefab == null)
        {
            enemyDummyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(EnemyRedPrefabPath);
            if (enemyDummyPrefab == null)
                enemyDummyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(EnemyYellowPrefabPath);
        }

        if (primaryEnemyMaterial == null)
        {
            primaryEnemyMaterial = AssetDatabase.LoadAssetAtPath<Material>(RedMatPath);
        }

        if (enemyMaterials == null || enemyMaterials.Length == 0)
        {
            string[] matPaths = new string[]
            {
                "Assets/Kevin Iglesias/Human Character Dummy/Materials/HumanDummy_Red.mat",
                "Assets/Kevin Iglesias/Human Character Dummy/Materials/HumanDummy_Yellow.mat",
                "Assets/Kevin Iglesias/Human Character Dummy/Materials/HumanDummy_Orange.mat",
                "Assets/Kevin Iglesias/Human Character Dummy/Materials/HumanDummy_Purple.mat",
                "Assets/Kevin Iglesias/Human Character Dummy/Materials/HumanDummy_Blue.mat",
                "Assets/Kevin Iglesias/Human Character Dummy/Materials/HumanDummy_Green.mat"
            };
            List<Material> loaded = new List<Material>();
            foreach (string path in matPaths)
            {
                Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m != null) loaded.Add(m);
            }
            enemyMaterials = loaded.ToArray();
        }

        if (scarWeaponPrefab == null)
        {
            scarWeaponPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ScarSimplePrefabPath);
            if (scarWeaponPrefab == null)
                scarWeaponPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ScarFullPrefabPath);
        }

        if (scarUnifiedMaterial == null)
        {
            scarUnifiedMaterial = AssetDatabase.LoadAssetAtPath<Material>(ScarMatPath);
        }

        if (scarAnimatorController == null)
        {
            scarAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ScarAnimatorPath);
        }

        if (playerKinemationController == null)
        {
            playerKinemationController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(KinemationControllerPath);
        }

        if (scopeAttachmentPrefab == null)
            scopeAttachmentPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ScopeAttachmentPath);
        if (magAttachmentPrefab == null)
            magAttachmentPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MagAttachmentPath);
        if (gripAttachmentPrefab == null)
            gripAttachmentPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GripAttachmentPath);
        if (laserAttachmentPrefab == null)
            laserAttachmentPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(LaserAttachmentPath);
#endif
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        ResolveAssets();
    }

    [InitializeOnLoadMethod]
    private static void AutoLoadPixelDriftMetroOnce()
    {
        EditorApplication.delayCall += () =>
        {
            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!SessionState.GetBool("AimLab_MetroScarL_Kinemation_v5", false) ||
                GameObject.Find("Player_HumanDummy") == null ||
                GameObject.Find("EnemyAI_Spawner") == null ||
                GameObject.Find("SCOPE_ARMGDMRSMGSG_BRAVO4_Simple") == null ||
                AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(KinemationControllerPath) == null)
            {
                SessionState.SetBool("AimLab_MetroScarL_Kinemation_v5", true);
                LoadPixelDriftMetroMap();
            }
        };
    }

    /// <summary>
    /// Assets/Kinemation/SightsAligner 폴더 내에 플레이어의 상황별(Idle, Walk, Run, Crouch, Jump, Aim, Shoot, Reload)
    /// 애니메이션 클립과 Kinemation_PlayerAnimator.controller 및 SCARL_TargetAimData.asset을 생성합니다.
    /// </summary>
    private static RuntimeAnimatorController EnsureKinemationPlayerAssets(out TargetAimData aimDataAsset)
    {
        if (!AssetDatabase.IsValidFolder(KinemationAnimDir))
        {
            AssetDatabase.CreateFolder("Assets/Kinemation/SightsAligner", "Animations");
        }

        aimDataAsset = AssetDatabase.LoadAssetAtPath<TargetAimData>(KinemationAimDataPath);
        if (aimDataAsset == null)
        {
            aimDataAsset = ScriptableObject.CreateInstance<TargetAimData>();
            aimDataAsset.stateName = "Aim";
            aimDataAsset.aimLoc = new Vector3(0f, -0.1525f, 0.26f);
            aimDataAsset.aimRot = Quaternion.identity;
            AssetDatabase.CreateAsset(aimDataAsset, KinemationAimDataPath);
        }

        AnimationClip idleClip = CreateOrLoadKinemationClip("Kinemation_Idle", true);
        AnimationClip walkClip = CreateOrLoadKinemationClip("Kinemation_Walk", true);
        AnimationClip runClip = CreateOrLoadKinemationClip("Kinemation_Run", true);
        AnimationClip crouchClip = CreateOrLoadKinemationClip("Kinemation_Crouch", true);
        AnimationClip jumpClip = CreateOrLoadKinemationClip("Kinemation_Jump", false);
        AnimationClip aimClip = CreateOrLoadKinemationClip("Kinemation_Aim", true);
        AnimationClip shootClip = CreateOrLoadKinemationClip("Kinemation_Shoot", false);
        AnimationClip reloadClip = CreateOrLoadKinemationClip("Kinemation_Reload", false);

        if (aimDataAsset.staticPose == null)
        {
            aimDataAsset.staticPose = aimClip;
            EditorUtility.SetDirty(aimDataAsset);
        }

        AnimatorController ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(KinemationControllerPath);
        if (ctrl == null)
        {
            ctrl = AnimatorController.CreateAnimatorControllerAtPath(KinemationControllerPath);

            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("IsMoving", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("IsRunning", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("IsCrouching", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("IsGrounded", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("IsAiming", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("IsReloading", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Lean", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Shoot", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Reload", AnimatorControllerParameterType.Trigger);

            AnimatorStateMachine sm = ctrl.layers[0].stateMachine;

            AnimatorState stIdle = sm.AddState("Idle", new Vector3(260, 60, 0));
            stIdle.motion = idleClip;
            sm.defaultState = stIdle;

            AnimatorState stWalk = sm.AddState("Walk", new Vector3(520, 20, 0));
            stWalk.motion = walkClip;

            AnimatorState stRun = sm.AddState("Run", new Vector3(780, 20, 0));
            stRun.motion = runClip;

            AnimatorState stCrouch = sm.AddState("Crouch", new Vector3(520, 130, 0));
            stCrouch.motion = crouchClip;

            AnimatorState stJump = sm.AddState("Jump", new Vector3(260, -60, 0));
            stJump.motion = jumpClip;

            AnimatorState stAim = sm.AddState("Aim", new Vector3(260, 190, 0));
            stAim.motion = aimClip;

            AnimatorState stShoot = sm.AddState("Shoot", new Vector3(40, 190, 0));
            stShoot.motion = shootClip;

            AnimatorState stReload = sm.AddState("Reload", new Vector3(40, -60, 0));
            stReload.motion = reloadClip;

            // 상태 전환 연결 (Idle <-> Walk <-> Run, Crouch, Jump, Aim, Shoot, Reload)
            var tIdleToWalk = stIdle.AddTransition(stWalk);
            tIdleToWalk.hasExitTime = false;
            tIdleToWalk.duration = 0.15f;
            tIdleToWalk.AddCondition(AnimatorConditionMode.If, 0, "IsMoving");

            var tWalkToIdle = stWalk.AddTransition(stIdle);
            tWalkToIdle.hasExitTime = false;
            tWalkToIdle.duration = 0.15f;
            tWalkToIdle.AddCondition(AnimatorConditionMode.IfNot, 0, "IsMoving");

            var tWalkToRun = stWalk.AddTransition(stRun);
            tWalkToRun.hasExitTime = false;
            tWalkToRun.duration = 0.15f;
            tWalkToRun.AddCondition(AnimatorConditionMode.If, 0, "IsRunning");

            var tRunToWalk = stRun.AddTransition(stWalk);
            tRunToWalk.hasExitTime = false;
            tRunToRunOrWalk(tRunToWalk);

            var tIdleToCrouch = stIdle.AddTransition(stCrouch);
            tIdleToCrouch.hasExitTime = false;
            tIdleToCrouch.duration = 0.15f;
            tIdleToCrouch.AddCondition(AnimatorConditionMode.If, 0, "IsCrouching");

            var tCrouchToIdle = stCrouch.AddTransition(stIdle);
            tCrouchToIdle.hasExitTime = false;
            tCrouchToIdle.duration = 0.15f;
            tCrouchToIdle.AddCondition(AnimatorConditionMode.IfNot, 0, "IsCrouching");

            var tIdleToAim = stIdle.AddTransition(stAim);
            tIdleToAim.hasExitTime = false;
            tIdleToAim.duration = 0.12f;
            tIdleToAim.AddCondition(AnimatorConditionMode.If, 0, "IsAiming");

            var tAimToIdle = stAim.AddTransition(stIdle);
            tAimToIdle.hasExitTime = false;
            tAimToIdle.duration = 0.12f;
            tAimToIdle.AddCondition(AnimatorConditionMode.IfNot, 0, "IsAiming");

            var tAnyToJump = sm.AddAnyStateTransition(stJump);
            tAnyToJump.hasExitTime = false;
            tAnyToJump.duration = 0.1f;
            tAnyToJump.canTransitionToSelf = false;
            tAnyToJump.AddCondition(AnimatorConditionMode.IfNot, 0, "IsGrounded");

            var tJumpToIdle = stJump.AddTransition(stIdle);
            tJumpToIdle.hasExitTime = false;
            tJumpToIdle.duration = 0.15f;
            tJumpToIdle.AddCondition(AnimatorConditionMode.If, 0, "IsGrounded");

            var tAnyToShoot = sm.AddAnyStateTransition(stShoot);
            tAnyToShoot.hasExitTime = false;
            tAnyToShoot.duration = 0.05f;
            tAnyToShoot.AddCondition(AnimatorConditionMode.If, 0, "Shoot");

            var tShootToIdle = stShoot.AddTransition(stIdle);
            tShootToIdle.hasExitTime = true;
            tShootToIdle.exitTime = 0.9f;
            tShootToIdle.duration = 0.1f;

            var tAnyToReload = sm.AddAnyStateTransition(stReload);
            tAnyToReload.hasExitTime = false;
            tAnyToReload.duration = 0.15f;
            tAnyToReload.canTransitionToSelf = false;
            tAnyToReload.AddCondition(AnimatorConditionMode.If, 0, "Reload");

            var tReloadToIdle = stReload.AddTransition(stIdle);
            tReloadToIdle.hasExitTime = false;
            tReloadToIdle.duration = 0.2f;
            tReloadToIdle.AddCondition(AnimatorConditionMode.IfNot, 0, "IsReloading");

            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
        }

        return ctrl;
    }

    private static void tRunToRunOrWalk(AnimatorStateTransition tr)
    {
        tr.duration = 0.15f;
        tr.AddCondition(AnimatorConditionMode.IfNot, 0, "IsRunning");
    }

    private static AnimationClip CreateOrLoadKinemationClip(string clipName, bool loop)
    {
        string clipPath = $"{KinemationAnimDir}/{clipName}.anim";
        AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
        if (clip == null)
        {
            clip = new AnimationClip { name = clipName };
            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            AssetDatabase.CreateAsset(clip, clipPath);
        }
        return clip;
    }

    private static Material EnsureScarMaterialUrp()
    {
        Material scarMat = AssetDatabase.LoadAssetAtPath<Material>(ScarMatPath);
        if (scarMat == null) return null;

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit != null && scarMat.shader != urpLit)
        {
            scarMat.shader = urpLit;
        }

        Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(ScarAlbedoPath);
        Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>(ScarNormalPath);

        if (albedo != null)
        {
            if (scarMat.HasProperty("_BaseMap")) scarMat.SetTexture("_BaseMap", albedo);
            if (scarMat.HasProperty("_MainTex")) scarMat.SetTexture("_MainTex", albedo);
        }
        if (normal != null && scarMat.HasProperty("_BumpMap"))
        {
            scarMat.SetTexture("_BumpMap", normal);
            scarMat.EnableKeyword("_NORMALMAP");
        }
        if (scarMat.HasProperty("_BaseColor")) scarMat.SetColor("_BaseColor", Color.white);
        if (scarMat.HasProperty("_Color")) scarMat.SetColor("_Color", Color.white);
        if (scarMat.HasProperty("_Smoothness")) scarMat.SetFloat("_Smoothness", 0.45f);
        if (scarMat.HasProperty("_Metallic")) scarMat.SetFloat("_Metallic", 0.35f);

        EditorUtility.SetDirty(scarMat);
        return scarMat;
    }

    private static void AttachPrefabEditor(Transform mountPoint, string prefabPath, string instanceName, Scene scene)
    {
        if (mountPoint == null) return;
        Transform existing = mountPoint.Find(instanceName);
        if (existing != null) DestroyImmediate(existing.gameObject);

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null) return;

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        inst.name = instanceName;
        inst.transform.SetParent(mountPoint, false);
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = Quaternion.identity;
        inst.transform.localScale = Vector3.one;

        foreach (Collider c in inst.GetComponentsInChildren<Collider>(true))
        {
            DestroyImmediate(c);
        }
    }

    [MenuItem("AimLab/PixelDrift Metro 맵 & 플레이어(Kinemation 애니메이션) & SCAR-L & AI 스포너 배치하기")]
    public static void LoadPixelDriftMetroMap()
    {
        string sampleScenePath = "Assets/Scenes/SampleScene.unity";
        string freeDemoPath = "Assets/EmaceArt/PixelDrift Metro Free/Scenes/FreeDemo.unity";

        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (GameObject.Find("__EA_ART__ (#75)") == null)
        {
            if (!System.IO.File.Exists(freeDemoPath))
            {
                Debug.LogWarning("[AimLab] FreeDemo.unity 파일을 찾을 수 없습니다: " + freeDemoPath);
                return;
            }
            activeScene = EditorSceneManager.OpenScene(freeDemoPath, OpenSceneMode.Single);
        }

        GameObject proInfo = GameObject.Find("Metro_PRO_Information");
        if (proInfo != null) DestroyImmediate(proInfo);

        GameObject oldCamSystem = GameObject.Find("Camera (#1)");
        if (oldCamSystem != null) DestroyImmediate(oldCamSystem);

        Vector3 spawnPos = new Vector3(-47.52993f, 0.13097f, 40.474247f);
        GameObject targetArch = GameObject.Find("PAEA01_Arch_Tunel_Roof_Seam_Exodus_01a (4)");
        if (targetArch != null)
        {
            spawnPos.x = targetArch.transform.position.x;
            spawnPos.y = targetArch.transform.position.y;
            spawnPos.z = targetArch.transform.position.z;
        }

        GameObject playerObj = GameObject.Find("Player_HumanDummy");
        if (playerObj == null)
        {
            GameObject dummyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerDummyPrefabPath);
            if (dummyPrefab != null)
            {
                playerObj = (GameObject)PrefabUtility.InstantiatePrefab(dummyPrefab, activeScene);
            }
            else
            {
                playerObj = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            }
            playerObj.name = "Player_HumanDummy";
        }

        playerObj.tag = "Player";
        playerObj.transform.position = spawnPos;
        playerObj.transform.rotation = Quaternion.identity;
        playerObj.transform.localScale = Vector3.one;

        Transform oldFpsGun = playerObj.transform.Find("PlayerCamera/SCAR_L_FPS");
        if (oldFpsGun != null) DestroyImmediate(oldFpsGun.gameObject);
        Transform oldSingleGun = playerObj.transform.Find("PlayerCamera/SCAR_L");
        if (oldSingleGun != null) DestroyImmediate(oldSingleGun.gameObject);
        Transform oldTpsGun = playerObj.transform.Find("SCAR_L_TPS");
        if (oldTpsGun != null) DestroyImmediate(oldTpsGun.gameObject);

        Material whiteMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Kevin Iglesias/Human Character Dummy/Materials/HumanDummy.mat");
        if (whiteMat != null)
        {
            foreach (Renderer r in playerObj.GetComponentsInChildren<Renderer>(true))
            {
                r.sharedMaterial = whiteMat;
            }
        }

        CharacterController cc = playerObj.GetComponent<CharacterController>();
        if (cc == null) cc = playerObj.AddComponent<CharacterController>();
        cc.height = 1.8f;
        cc.radius = 0.35f;
        cc.center = new Vector3(0f, 0.9f, 0f);
        cc.stepOffset = 0.3f;
        cc.slopeLimit = 60f;

        Transform existingCam = playerObj.transform.Find("PlayerCamera");
        GameObject camHolder = existingCam != null ? existingCam.gameObject : new GameObject("PlayerCamera");
        camHolder.tag = "MainCamera";
        camHolder.transform.SetParent(playerObj.transform, false);
        camHolder.transform.localPosition = new Vector3(0f, 1.65f, 0.15f);
        camHolder.transform.localRotation = Quaternion.identity;

        Camera cam = camHolder.GetComponent<Camera>();
        if (cam == null) cam = camHolder.AddComponent<Camera>();
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 300f;
        cam.fieldOfView = 70f;
        if (camHolder.GetComponent<AudioListener>() == null)
            camHolder.AddComponent<AudioListener>();

        Material scarMat = EnsureScarMaterialUrp();
        GameObject scarPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ScarSimplePrefabPath);
        if (scarPrefab == null) scarPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ScarFullPrefabPath);
        RuntimeAnimatorController scarAnimCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ScarAnimatorPath);

        GameObject fpsScarObj = null;
        Animator fpsAnimator = null;

        if (scarPrefab != null)
        {
            fpsScarObj = (GameObject)PrefabUtility.InstantiatePrefab(scarPrefab, activeScene);
            fpsScarObj.name = "SCAR_L";
            fpsScarObj.transform.SetParent(camHolder.transform, false);
            fpsScarObj.transform.localPosition = new Vector3(0.22f, -0.22f, 0.48f);
            fpsScarObj.transform.localRotation = Quaternion.identity;
            fpsScarObj.transform.localScale = Vector3.one;

            Transform scopePt = fpsScarObj.transform.Find("SCOPE1_Point");
            if (scopePt != null)
            {
                scopePt.localPosition = new Vector3(0f, 0.11857286f, 0.0545f);
                scopePt.localRotation = Quaternion.identity;
                AttachPrefabEditor(scopePt, ScopeAttachmentPath, "SCOPE_ARMGDMRSMGSG_BRAVO4_Simple", activeScene);
            }

            Transform magPt = fpsScarObj.transform.Find("MAGAZINE_point");
            if (magPt != null)
            {
                magPt.localPosition = new Vector3(0f, 0.028309405f, 0.11340042f);
                magPt.localRotation = Quaternion.identity;
                AttachPrefabEditor(magPt, MagAttachmentPath, "MAG_ARSMG_2", activeScene);
            }

            Transform gripPt = fpsScarObj.transform.Find("RVG_point");
            if (gripPt != null)
            {
                gripPt.localPosition = new Vector3(0f, 0.04176285f, 0.3271f);
                gripPt.localRotation = Quaternion.identity;
                AttachPrefabEditor(gripPt, GripAttachmentPath, "GRIP_2", activeScene);
            }

            Transform laserPt = fpsScarObj.transform.Find("LASERDESIGNATOR_point");
            if (laserPt != null)
            {
                laserPt.localPosition = new Vector3(-0.030600144f, 0.070162885f, 0.29741678f);
                laserPt.localRotation = new Quaternion(0f, 0f, -0.7071066f, 0.70710695f);
                AttachPrefabEditor(laserPt, LaserAttachmentPath, "LASER_ARMGSMGSG_1", activeScene);
            }

            fpsAnimator = fpsScarObj.GetComponentInChildren<Animator>(true);
            if (fpsAnimator == null) fpsAnimator = fpsScarObj.AddComponent<Animator>();
            if (scarAnimCtrl != null) fpsAnimator.runtimeAnimatorController = scarAnimCtrl;
            fpsAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            if (scarMat != null)
            {
                TargetDummy.ApplyUnifiedWeaponMaterial(fpsScarObj, scarMat);
            }
        }

        // Kinemation 애니메이터 컨트롤러 및 CoreAnimComponent 장착
        RuntimeAnimatorController kinemationCtrl = EnsureKinemationPlayerAssets(out TargetAimData aimDataAsset);
        Animator playerAnim = playerObj.GetComponent<Animator>();
        if (playerAnim == null) playerAnim = playerObj.AddComponent<Animator>();
        playerAnim.runtimeAnimatorController = kinemationCtrl;
        playerAnim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        CoreAnimComponent coreAnim = playerObj.GetComponent<CoreAnimComponent>();
        if (coreAnim == null) coreAnim = playerObj.AddComponent<CoreAnimComponent>();
        coreAnim.SetupBones();
        coreAnim.aimData.target = aimDataAsset;
        coreAnim.aimData.aimSpeed = 12f;
        if (fpsScarObj != null)
        {
            coreAnim.aimData.pivotPoint = fpsScarObj.transform;
            Transform scopePt = fpsScarObj.transform.Find("SCOPE1_Point");
            if (scopePt != null) coreAnim.aimData.aimPoint = scopePt;
        }

        PlayerControllers.FPP_PlayerController fpp = playerObj.GetComponent<PlayerControllers.FPP_PlayerController>();
        if (fpp == null) fpp = playerObj.AddComponent<PlayerControllers.FPP_PlayerController>();
        fpp.cameraTransform = camHolder.transform;
        SkinnedMeshRenderer smr = playerObj.transform.Find("HumanDummy_M")?.GetComponent<SkinnedMeshRenderer>();
        if (smr == null) smr = playerObj.GetComponentInChildren<SkinnedMeshRenderer>();
        fpp.characterModel = smr != null ? smr.gameObject : null;
        fpp.hideModelInFPP = false;
        fpp.tppOffset = new Vector3(0.52f, 1.66f, -2.15f);
        fpp.hipWeaponLocalPos = new Vector3(0.19f, -0.20f, 0.38f);
        fpp.maxHealth = 6;
        fpp.currentHealth = 6;
        fpp.isDead = false;
        fpp.walkSpeed = 3.8f;
        fpp.runSpeed = 6.5f;
        fpp.canJump = true;
        fpp.jumpHeight = 1.0f;
        fpp.gravity = -20f;
        fpp.adsFov = 18f;
        fpp.magazineSize = 30;
        fpp.currentAmmo = 30;
        fpp.fpsWeaponObject = fpsScarObj;
        fpp.weaponAnimator = fpsAnimator;
        fpp.playerAnimator = playerAnim;
        fpp.kinemationComponent = coreAnim;
        fpp.SetupWeaponReferences();

        GameObject spawnerObj = GameObject.Find("EnemyAI_Spawner");
        if (spawnerObj == null)
        {
            spawnerObj = new GameObject("EnemyAI_Spawner");
            SceneManager.MoveGameObjectToScene(spawnerObj, activeScene);
        }

        AimLabBootstrap spawner = spawnerObj.GetComponent<AimLabBootstrap>();
        if (spawner == null) spawner = spawnerObj.AddComponent<AimLabBootstrap>();
        spawner.playerTransform = playerObj.transform;
        spawner.scarWeaponPrefab = scarPrefab;
        spawner.scarUnifiedMaterial = scarMat;
        spawner.scarAnimatorController = scarAnimCtrl;
        spawner.playerKinemationController = kinemationCtrl;
        spawner.triggerMoveDistance = 1.5f;
        spawner.targetCount = 1;
        spawner.maxActiveEnemies = 2;
        spawner.additionalSpawnMoveDistance = 15f;
        spawner.tunnelXRange = new Vector2(-48.25f, -46.80f);
        spawner.spawnForwardRange = new Vector2(11f, 22f);
        spawner.ResolveAssets();

        Selection.activeGameObject = playerObj;
        EditorSceneManager.MarkSceneDirty(activeScene);
        EditorSceneManager.SaveScene(activeScene, sampleScenePath);

        Debug.Log("[AimLab] Kinemation 플레이어 상황별 애니메이션(Idle, Walk, Run, Crouch, Jump, Lean, Aim, Shoot, Reload) 및 양손 총기 IK 세팅 완료!");
    }

    [MenuItem("AimLab/하이라키 전체 비우기 (Clear Hierarchy)")]
    public static void ClearSceneHierarchy()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.isLoaded) return;

        GameObject[] roots = activeScene.GetRootGameObjects();
        for (int i = roots.Length - 1; i >= 0; i--)
        {
            DestroyImmediate(roots[i]);
        }

        EditorSceneManager.MarkSceneDirty(activeScene);
        EditorSceneManager.SaveScene(activeScene);
    }
#endif
}
