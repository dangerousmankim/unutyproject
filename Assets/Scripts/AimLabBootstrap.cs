using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Kinemation.SightsAligner;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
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

    private const string SciFiWarehouseScenePath = "Assets/SciFi Warehouse Kit/Demo/Scene/SciFi_Warehouse.unity";
    private const string SciFiWarehouseMaterialsDir = "Assets/SciFi Warehouse Kit/Art/Materials";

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

    [Tooltip("다음 구역으로 이 거리(m)만큼 전진할 때마다 새로운 용의자(1~2명) 출현")]
    [SerializeField] private float additionalSpawnMoveDistance = 15f;

    [Tooltip("상대 NPC 스폰 빈도 배율 (1.0 = 기존, 0.95 = 5% 감소). 낮을수록 더 멀리 전진해야 다음 NPC 출현")]
    [Range(0.5f, 1.5f)]
    [SerializeField] private float spawnFrequencyScale = 0.95f;

    [Tooltip("용의자를 제압한 지점 기준 이 반경(m) 안은 클리어 구역으로 처리되어 NPC가 재등장하지 않음")]
    [SerializeField] private float clearedZoneRadius = 12f;
    private readonly List<Vector3> clearedZones = new List<Vector3>();

    [Tooltip("동시 최대 교전 용의자 수 (구 동적 스폰 폴백용)")]
    [SerializeField] private int maxActiveEnemies = 3;

    [Tooltip("SciFi Warehouse 전체에 배치되는 총 용의자 수 (권장 8~12명, 모두 사살 시 CLEAR)")]
    [SerializeField] private int totalMissionTargets = 10;

    [Tooltip("체크 시 SciFi Warehouse 전 구역(본관·캣워크·남쪽 복도·2층 창고)의 전술 초소에 사전 배치 (무작위 허공 팝인 방지)")]
    [SerializeField] private bool useTacticalSectorDeployment = true;

    [Header("--- [SciFi Warehouse CQB 교전 스폰 범위] ---")]
    [Tooltip("플레이어 전방 용의자 출현 거리 범위 (m)")]
    [SerializeField] private Vector2 spawnForwardRange = new Vector2(8.5f, 20f);

    public bool IsMissionCleared { get; private set; }
    public int TotalMissionTargets => Mathf.Max(1, effectiveMissionTargets > 0 ? effectiveMissionTargets : totalMissionTargets);
    public int TotalNeutralized => totalNeutralizedCount;
    public int RemainingTargets => Mathf.Max(0, TotalMissionTargets - totalNeutralizedCount);

    private struct TacticalPost
    {
        public string sectorName;
        public int zoneGroup; // 0: 창고 본관 1층, 1: 중층 캣워크, 2: 남쪽 복도, 3: 2층 상층부
        public Vector3 position;
        public Vector3 lookTarget;
        public float jitterRadius;
        public bool preferHoldAngle;
    }

    // SciFi_Warehouse.unity 전 구역 28개 전술 스팟 (매판 구역별 균형 추첨 + 반경 내 랜덤 위치 변주로 매판 완전히 다른 배치)
    private static readonly TacticalPost[] WarehousePosts = new TacticalPost[]
    {
        // --- Zone 0: 창고 본관 1층 (13개 후보 스팟) ---
        new TacticalPost { zoneGroup = 0, sectorName = "창고 서측 하역장",     position = new Vector3(4.5f,  0.0f,  9.5f),  lookTarget = new Vector3(13.0f, 0.0f,  5.0f),  jitterRadius = 2.6f, preferHoldAngle = true  },
        new TacticalPost { zoneGroup = 0, sectorName = "창고 서측 화물 통로",  position = new Vector3(6.5f,  0.0f, 16.5f),  lookTarget = new Vector3(14.0f, 0.0f,  8.0f),  jitterRadius = 3.0f, preferHoldAngle = false },
        new TacticalPost { zoneGroup = 0, sectorName = "창고 북서 적재 구역",  position = new Vector3(5.5f,  0.0f, 24.5f),  lookTarget = new Vector3(18.0f, 0.0f, 20.0f),  jitterRadius = 3.0f, preferHoldAngle = true  },
        new TacticalPost { zoneGroup = 0, sectorName = "창고 중앙 서측 선반",  position = new Vector3(13.5f, 0.0f, 14.5f),  lookTarget = new Vector3(12.5f, 0.0f,  4.0f),  jitterRadius = 2.8f, preferHoldAngle = false },
        new TacticalPost { zoneGroup = 0, sectorName = "창고 중앙 메인 통로",  position = new Vector3(17.5f, 0.0f, 20.0f),  lookTarget = new Vector3(12.0f, 0.0f,  6.0f),  jitterRadius = 3.2f, preferHoldAngle = true  },
        new TacticalPost { zoneGroup = 0, sectorName = "창고 북측 중앙 구역",  position = new Vector3(15.5f, 0.0f, 26.0f),  lookTarget = new Vector3(16.0f, 0.0f, 14.0f),  jitterRadius = 2.8f, preferHoldAngle = true  },
        new TacticalPost { zoneGroup = 0, sectorName = "창고 남동 입구측",     position = new Vector3(23.5f, 0.0f,  6.5f),  lookTarget = new Vector3(13.0f, 0.0f,  5.0f),  jitterRadius = 2.6f, preferHoldAngle = false },
        new TacticalPost { zoneGroup = 0, sectorName = "창고 중앙 동측 통로",  position = new Vector3(24.5f, 0.0f, 15.0f),  lookTarget = new Vector3(12.0f, 0.0f, 12.0f),  jitterRadius = 3.0f, preferHoldAngle = false },
        new TacticalPost { zoneGroup = 0, sectorName = "창고 북동 화물 구역",  position = new Vector3(23.5f, 0.0f, 24.0f),  lookTarget = new Vector3(14.0f, 0.0f, 20.0f),  jitterRadius = 3.0f, preferHoldAngle = true  },
        new TacticalPost { zoneGroup = 0, sectorName = "창고 동측 벽면 통로",  position = new Vector3(32.0f, 0.0f,  8.0f),  lookTarget = new Vector3(20.0f, 0.0f,  8.0f),  jitterRadius = 2.8f, preferHoldAngle = true  },
        new TacticalPost { zoneGroup = 0, sectorName = "창고 동측 기둥 구역",  position = new Vector3(33.5f, 0.0f, 15.5f),  lookTarget = new Vector3(20.0f, 0.0f, 14.0f),  jitterRadius = 2.8f, preferHoldAngle = false },
        new TacticalPost { zoneGroup = 0, sectorName = "창고 캣워크 하부",     position = new Vector3(33.5f, 0.0f, 23.0f),  lookTarget = new Vector3(20.0f, 0.0f, 20.0f),  jitterRadius = 2.8f, preferHoldAngle = true  },
        new TacticalPost { zoneGroup = 0, sectorName = "창고 동남 코너",       position = new Vector3(36.5f, 0.0f,  4.5f),  lookTarget = new Vector3(24.0f, 0.0f,  8.0f),  jitterRadius = 2.2f, preferHoldAngle = true  },

        // --- Zone 1: 중층 캣워크 (Y=4.5, 4개 후보 스팟) ---
        new TacticalPost { zoneGroup = 1, sectorName = "중층 캣워크 서측",     position = new Vector3(25.0f, 4.5f, 15.0f),  lookTarget = new Vector3(14.0f, 1.0f,  9.0f),  jitterRadius = 1.6f, preferHoldAngle = true  },
        new TacticalPost { zoneGroup = 1, sectorName = "중층 캣워크 중앙",     position = new Vector3(30.0f, 4.5f, 15.8f),  lookTarget = new Vector3(16.0f, 1.0f, 10.0f),  jitterRadius = 1.6f, preferHoldAngle = true  },
        new TacticalPost { zoneGroup = 1, sectorName = "중층 캣워크 동측",     position = new Vector3(36.0f, 4.5f, 16.0f),  lookTarget = new Vector3(22.0f, 2.0f, 14.0f),  jitterRadius = 1.6f, preferHoldAngle = true  },
        new TacticalPost { zoneGroup = 1, sectorName = "중층 북측 계단 상단",  position = new Vector3(25.5f, 4.5f, 27.5f),  lookTarget = new Vector3(25.0f, 4.5f, 16.0f),  jitterRadius = 1.4f, preferHoldAngle = true  },

        // --- Zone 2: 남쪽 복도 구역 (Y=0.0, 6개 후보 스팟) ---
        new TacticalPost { zoneGroup = 2, sectorName = "남쪽 연결 통로 입구",  position = new Vector3(6.0f,  0.0f, -6.0f),  lookTarget = new Vector3(6.0f,  0.0f,  4.0f),  jitterRadius = 1.6f, preferHoldAngle = true  },
        new TacticalPost { zoneGroup = 2, sectorName = "남쪽 복도 T자로",      position = new Vector3(12.0f, 0.0f, -12.0f), lookTarget = new Vector3(12.0f, 0.0f,  0.0f),  jitterRadius = 1.8f, preferHoldAngle = true  },
        new TacticalPost { zoneGroup = 2, sectorName = "남쪽 복도 동측 코너",  position = new Vector3(24.0f, 0.0f, -18.0f), lookTarget = new Vector3(12.0f, 0.0f, -18.0f), jitterRadius = 1.8f, preferHoldAngle = false },
        new TacticalPost { zoneGroup = 2, sectorName = "남쪽 복도 서측 코너",  position = new Vector3(12.0f, 0.0f, -30.0f), lookTarget = new Vector3(12.0f, 0.0f, -16.0f), jitterRadius = 1.8f, preferHoldAngle = true  },
        new TacticalPost { zoneGroup = 2, sectorName = "남쪽 복도 교차로",     position = new Vector3(24.0f, 0.0f, -30.0f), lookTarget = new Vector3(14.0f, 0.0f, -30.0f), jitterRadius = 2.0f, preferHoldAngle = false },
        new TacticalPost { zoneGroup = 2, sectorName = "남쪽 복도 창가 끝",    position = new Vector3(30.0f, 0.0f, -39.0f), lookTarget = new Vector3(24.0f, 0.0f, -30.0f), jitterRadius = 1.8f, preferHoldAngle = true  },

        // --- Zone 3: 2층 상층부 (Y=6.0 ~ 9.0, 5개 후보 스팟) ---
        new TacticalPost { zoneGroup = 3, sectorName = "동측 경사로 중간",     position = new Vector3(54.0f, 6.0f, -25.0f), lookTarget = new Vector3(54.0f, 6.0f, -32.0f), jitterRadius = 1.4f, preferHoldAngle = true  },
        new TacticalPost { zoneGroup = 3, sectorName = "2층 상층 창고 남측",   position = new Vector3(55.5f, 9.0f, -10.5f), lookTarget = new Vector3(58.0f, 9.0f,  0.0f),  jitterRadius = 2.2f, preferHoldAngle = true  },
        new TacticalPost { zoneGroup = 3, sectorName = "2층 상층 창고 북측",   position = new Vector3(58.5f, 9.0f,  -2.5f), lookTarget = new Vector3(55.0f, 9.0f, -11.0f), jitterRadius = 2.2f, preferHoldAngle = false },
        new TacticalPost { zoneGroup = 3, sectorName = "2층 동측 복도",        position = new Vector3(51.0f, 9.0f,  12.0f), lookTarget = new Vector3(42.0f, 9.0f,  12.0f), jitterRadius = 1.8f, preferHoldAngle = true  },
        new TacticalPost { zoneGroup = 3, sectorName = "2층 상부 캣워크",      position = new Vector3(25.0f, 9.0f,   5.0f), lookTarget = new Vector3(14.0f, 1.0f,  12.0f), jitterRadius = 1.4f, preferHoldAngle = true  }
    };

    private Vector3 playerStartPos;
    private Vector3 lastSpawnTriggerPos;
    private bool hasTriggeredInitialWave = false;
    private bool hasDeployedSectors = false;
    private int clearedSectorsCount = 0;
    private int effectiveMissionTargets = 0;
    private int totalSpawnedCount = 0;
    private int totalNeutralizedCount = 0;
    private float missionStartTime = 0f;
    private float missionClearElapsed = 0f;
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
        maxActiveEnemies = 3;
        if (totalMissionTargets <= 6) totalMissionTargets = 10;
        additionalSpawnMoveDistance = 15f;
        spawnForwardRange = new Vector2(8.5f, 20f);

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

        if (playerTransform.GetComponent<VlmTacticalSystem>() == null)
        {
            playerTransform.gameObject.AddComponent<VlmTacticalSystem>();
        }
        if (playerTransform.GetComponent<PushPhysics>() == null)
        {
            playerTransform.gameObject.AddComponent<PushPhysics>();
        }
    }

    private void Start()
    {
        missionStartTime = Time.time;
        if (playerTransform != null)
        {
            playerStartPos = playerTransform.position;
            lastSpawnTriggerPos = playerStartPos;
        }
    }

    private void Update()
    {
        if (GameOpeningMenu.IsMenuOpen) return;

        if (IsMissionCleared)
        {
            bool restartPressed = false;
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null &&
                (Keyboard.current.rKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame))
            {
                restartPressed = true;
            }
#else
            if (Input.GetKeyDown(KeyCode.R) || Input.GetKeyDown(KeyCode.Return))
            {
                restartPressed = true;
            }
#endif
            if (restartPressed)
            {
                if (GameOpeningMenu.Instance != null) GameOpeningMenu.Instance.RestartMission();
                else ResetMission();
            }
            return;
        }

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

        // [전술 초소 사전 배치 모드] 게임 시작 시 SciFi Warehouse 전 구역의 실제 초소에 용의자를 1회 배치
        // (갑자기 허공에서 막무가내로 팝인하지 않고, 각 구역을 직접 수색하며 1~2명씩 교전하는 Ready or Not 방식)
        if (useTacticalSectorDeployment)
        {
            if (!hasDeployedSectors)
            {
                DeploySciFiWarehouseSectors();
                return;
            }

            if (activeEnemies.Count == 0 && totalNeutralizedCount >= TotalMissionTargets)
            {
                TriggerMissionClear();
            }
            return;
        }

        int remainingToSpawn = Mathf.Max(0, TotalMissionTargets - totalSpawnedCount);
        if (remainingToSpawn <= 0)
        {
            // 더 이상 스폰할 적이 없는데도 활성 적이 0명이면 클리어 보장
            if (activeEnemies.Count == 0 && totalNeutralizedCount >= TotalMissionTargets)
            {
                TriggerMissionClear();
            }
            return;
        }

        bool playerInClearedZone = IsInClearedZone(playerTransform.position);

        // 1. 첫 CQB 구역 진입: 시작 위치에서 1.5m 이상 전진하면 전방 창고 통로/복도에 용의자 배치
        if (!hasTriggeredInitialWave)
        {
            float movedFromStart = Vector3.Distance(
                new Vector3(playerTransform.position.x, 0f, playerTransform.position.z),
                new Vector3(playerStartPos.x, 0f, playerStartPos.z)
            );

            if (movedFromStart >= triggerMoveDistance)
            {
                hasTriggeredInitialWave = true;
                missionStartTime = Time.time;
                lastSpawnTriggerPos = playerTransform.position;
                clearedSectorsCount = 1;

                int firstSectorCount = Mathf.Min(Mathf.Clamp(targetCount, 1, maxActiveEnemies), remainingToSpawn);
                Debug.Log($"[CQB 작전] 1구역 진입: SciFi Warehouse 전방에 무장 용의자 {firstSectorCount}명 식별됨.");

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

            // 2. 다음 창고 구역/복도/상층부 전진 시
            float movedSinceLastWave = Vector3.Distance(
                playerTransform.position,
                lastSpawnTriggerPos
            );

            float requiredAdvance = (activeEnemies.Count == 0) ? 9.5f : additionalSpawnMoveDistance;

            // 스폰 빈도 배율 적용 (0.95 = 기존 대비 5% 감소 → 필요 전진 거리가 약 5.3% 늘어남)
            requiredAdvance /= Mathf.Clamp(spawnFrequencyScale, 0.1f, 2f);

            // 멀리 뒤처진 적(> 32m)은 자동 회수하고 스폰 카운트를 복구해 총 목표 수를 모두 사살할 수 있게 보장
            for (int i = activeEnemies.Count - 1; i >= 0; i--)
            {
                if (activeEnemies[i] != null &&
                    Vector3.Distance(activeEnemies[i].transform.position, playerTransform.position) > 32f)
                {
                    Destroy(activeEnemies[i].gameObject);
                    activeEnemies.RemoveAt(i);
                    totalSpawnedCount = Mathf.Max(totalNeutralizedCount, totalSpawnedCount - 1);
                }
            }

            remainingToSpawn = Mathf.Max(0, TotalMissionTargets - totalSpawnedCount);
            if (movedSinceLastWave >= requiredAdvance && activeEnemies.Count < maxActiveEnemies && remainingToSpawn > 0)
            {
                lastSpawnTriggerPos = playerTransform.position;
                clearedSectorsCount++;

                int sectorSuspects = Mathf.Clamp(targetCount, 1, maxActiveEnemies);
                int spawnNeed = Mathf.Min(sectorSuspects, Mathf.Min(maxActiveEnemies - activeEnemies.Count, remainingToSpawn));
                for (int i = 0; i < spawnNeed; i++)
                {
                    SpawnTarget(i * 0.3f);
                }
            }
        }
    }

    /// <summary>
    /// SciFi Warehouse의 28개 전술 스팟에서 매판 구역별 균형 있게 랜덤 추첨하고,
    /// 각 스팟 반경(jitterRadius) 안에서도 매번 다른 엄폐/통로 위치로 랜덤 배치합니다.
    /// </summary>
    private void DeploySciFiWarehouseSectors()
    {
        hasDeployedSectors = true;
        missionStartTime = Time.time;

        // 매 실행/재시작마다 시드 다양성 확보
        Random.InitState(System.Environment.TickCount ^ System.Guid.NewGuid().GetHashCode());

        // 구역(0: 본관 1층, 1: 중층 캣워크, 2: 남쪽 복도, 3: 2층 상층부)별로 후보군을 분리 후 각각 셔플
        List<TacticalPost>[] buckets = new List<TacticalPost>[4];
        for (int g = 0; g < 4; g++) buckets[g] = new List<TacticalPost>();
        for (int i = 0; i < WarehousePosts.Length; i++)
        {
            int g = Mathf.Clamp(WarehousePosts[i].zoneGroup, 0, 3);
            buckets[g].Add(WarehousePosts[i]);
        }
        for (int g = 0; g < 4; g++) ShuffleList(buckets[g]);

        // 구역별 균형 할당 (기본 10명 기준: 본관 1층 4~5명, 중층 캣워크 1~2명, 남쪽 복도 2~3명, 2층 상층부 1~2명)
        int desiredCount = Mathf.Clamp(totalMissionTargets, 1, WarehousePosts.Length);
        List<TacticalPost> orderedCandidates = new List<TacticalPost>();
        int[] minPerZone = new int[] { 4, 1, 2, 1 };

        for (int g = 0; g < 4; g++)
        {
            int take = Mathf.Min(minPerZone[g], buckets[g].Count);
            for (int k = 0; k < take; k++)
            {
                orderedCandidates.Add(buckets[g][0]);
                buckets[g].RemoveAt(0);
            }
        }

        // 남은 후보 스팟을 모두 합쳐 랜덤 셔플 후 뒤에 붙여 다양성 극대화
        List<TacticalPost> remainder = new List<TacticalPost>();
        for (int g = 0; g < 4; g++) remainder.AddRange(buckets[g]);
        ShuffleList(remainder);
        orderedCandidates.AddRange(remainder);

        Vector3 pPos = playerTransform != null ? playerTransform.position : new Vector3(12.46f, 0f, 3.36f);

        for (int i = 0; i < orderedCandidates.Count && activeEnemies.Count < desiredCount; i++)
        {
            TacticalPost post = orderedCandidates[i];
            if (!TryFindRandomizedFloorInSpot(post.position, post.jitterRadius, pPos, out Vector3 spawnPos))
            {
                continue;
            }

            Vector3 lookDir = post.lookTarget - spawnPos;
            lookDir.y = 0f;
            Quaternion spawnRot = lookDir.sqrMagnitude > 0.01f
                ? Quaternion.LookRotation(lookDir.normalized, Vector3.up) * Quaternion.Euler(0f, Random.Range(-28f, 28f), 0f)
                : Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

            GameObject enemyObj = SafeInstantiateEnemyDummy(spawnPos, spawnRot, enemyContainer);
            if (enemyObj == null) continue;

            enemyObj.SetActive(true);
            Material chosenMat = ChooseEnemyMaterial();
            totalSpawnedCount++;
            enemyObj.name = $"Suspect_{post.sectorName} ({totalSpawnedCount})";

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
            dummy.assignedSectorName = post.sectorName;
            dummy.holdAngleTactic = Random.value < (post.preferHoldAngle ? 0.65f : 0.35f);

            activeEnemies.Add(dummy);
        }

        effectiveMissionTargets = Mathf.Max(1, activeEnemies.Count);
        Debug.Log($"[CQB 작전] SciFi Warehouse 전 구역 랜덤 배치 완료 ({activeEnemies.Count}명).");
    }

    private static void ShuffleList<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            T tmp = list[i];
            list[i] = list[j];
            list[j] = tmp;
        }
    }

    /// <summary>
    /// 매판 똑같은 자리에 서 있지 않도록 기준점 주변 jitterRadius 범위에서 먼저 무작위 지점을 시도하고,
    /// 장애물이 걸리면 기준점 주변 나선 탐색으로 안전한 바닥 좌표를 찾습니다.
    /// </summary>
    private bool TryFindRandomizedFloorInSpot(Vector3 anchor, float jitterRadius, Vector3 playerPos, out Vector3 cleanPos)
    {
        cleanPos = Vector3.zero;

        // 1) 매판 위치 변주를 위한 랜덤 오프셋 탐색 (최대 10회 시도)
        if (jitterRadius > 0.25f)
        {
            for (int attempt = 0; attempt < 10; attempt++)
            {
                Vector2 rnd = Random.insideUnitCircle * jitterRadius;
                Vector3 candidate = anchor + new Vector3(rnd.x, 0f, rnd.y);
                if (TrySnapAndValidateSpawnPoint(candidate, playerPos, out cleanPos) &&
                    Mathf.Abs(cleanPos.y - anchor.y) < 1.3f &&
                    Vector3.Distance(cleanPos, playerPos) >= 8.0f)
                {
                    return true;
                }
            }
        }

        // 2) 랜덤 지점이 상자/선반에 겹쳤다면 기준점 + 나선 탐색 폴백
        if (TrySnapAndValidateSpawnPoint(anchor, playerPos, out cleanPos) &&
            Vector3.Distance(cleanPos, playerPos) >= 7.5f)
        {
            return true;
        }

        float startAngle = Random.Range(0f, 360f);
        float[] radii = new float[] { 0.9f, 1.7f, 2.5f, 3.3f };
        for (int r = 0; r < radii.Length; r++)
        {
            for (int a = 0; a < 8; a++)
            {
                float rad = (startAngle + a * 45f) * Mathf.Deg2Rad;
                Vector3 candidate = anchor + new Vector3(Mathf.Cos(rad) * radii[r], 0f, Mathf.Sin(rad) * radii[r]);
                if (TrySnapAndValidateSpawnPoint(candidate, playerPos, out cleanPos) &&
                    Mathf.Abs(cleanPos.y - anchor.y) < 1.3f &&
                    Vector3.Distance(cleanPos, playerPos) >= 7.5f)
                {
                    return true;
                }
            }
        }
        return false;
    }

    public void AlertNearbySuspects(Vector3 combatPos)
    {
        for (int i = 0; i < activeEnemies.Count; i++)
        {
            if (activeEnemies[i] != null)
            {
                activeEnemies[i].AlertFromNearbyCombat(combatPos);
            }
        }
    }

    public void OnSuspectNeutralized(TargetDummy suspect)
    {
        activeEnemies.Remove(suspect);
        totalNeutralizedCount++;

        // 제압한 용의자 위치와 그때의 플레이어 위치를 클리어 구역으로 기록 → 이 구역에는 다시 NPC가 등장하지 않음
        if (suspect != null) clearedZones.Add(suspect.transform.position);
        if (playerTransform != null) clearedZones.Add(playerTransform.position);

        if (totalNeutralizedCount >= TotalMissionTargets)
        {
            TriggerMissionClear();
        }
    }

    private void TriggerMissionClear()
    {
        if (IsMissionCleared) return;
        IsMissionCleared = true;
        missionClearElapsed = Mathf.Max(0f, Time.time - missionStartTime);
        StopAllCoroutines();
        Debug.Log($"[CQB 작전] CLEAR! 모든 용의자({totalNeutralizedCount}/{TotalMissionTargets}) 제압 완료.");
    }

    /// <summary>
    /// 오프닝/일시정지 메뉴에서 작전을 처음부터 재시작할 때 기존 용의자와 클리어 기록을 초기화합니다.
    /// </summary>
    public void ResetMission()
    {
        StopAllCoroutines();
        for (int i = activeEnemies.Count - 1; i >= 0; i--)
        {
            if (activeEnemies[i] != null)
            {
                Destroy(activeEnemies[i].gameObject);
            }
        }
        activeEnemies.Clear();
        clearedZones.Clear();
        hasTriggeredInitialWave = false;
        hasDeployedSectors = false;
        IsMissionCleared = false;
        clearedSectorsCount = 0;
        effectiveMissionTargets = 0;
        totalSpawnedCount = 0;
        totalNeutralizedCount = 0;
        missionStartTime = Time.time;
        missionClearElapsed = 0f;

        if (playerTransform != null)
        {
            playerStartPos = playerTransform.position;
            lastSpawnTriggerPos = playerStartPos;
        }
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
        if (IsMissionCleared || activeEnemies.Count >= maxActiveEnemies || totalSpawnedCount >= TotalMissionTargets) yield break;

        // 클리어 구역 밖의 안전한 바닥 스폰 좌표를 찾을 때까지 재시도, 못 찾으면 스폰 취소
        Vector3 spawnPos = Vector3.zero;
        bool foundSpawn = false;
        for (int attempt = 0; attempt < 8; attempt++)
        {
            if (TryGetSmartCqbSpawnPosition(activeEnemies.Count + attempt, out Vector3 candidate) &&
                !IsInClearedZone(candidate))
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
            totalSpawnedCount++;
            enemyObj.name = $"Suspect_HumanDummy ({totalSpawnedCount}/{TotalMissionTargets})";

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

    private void OnGUI()
    {
        if (GameOpeningMenu.IsMenuOpen) return;

        float sw = Screen.width;
        float sh = Screen.height;

        // 1. 우측 상단 미니멀 다크 글래스 남은 적 배지
        if (!IsMissionCleared)
        {
            float badgeW = 132f;
            float badgeH = 32f;
            float bx = sw - badgeW - 26f;
            float by = 20f;

            TacticalUiSkin.DrawGlassPanel(new Rect(bx, by, badgeW, badgeH), TacticalUiSkin.GlassDark, TacticalUiSkin.RimSubtle, false);

            // 상태 도트
            TacticalUiSkin.DrawPill(new Rect(bx + 12f, by + 12f, 8f, 8f), TacticalUiSkin.AccentCoral);

            GUIStyle lblStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            TacticalUiSkin.DrawShadowLabel(new Rect(bx + 26f, by, 54f, badgeH), "HOSTILES", lblStyle, TacticalUiSkin.TextMuted);

            GUIStyle cntStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleRight
            };
            TacticalUiSkin.DrawShadowLabel(new Rect(bx + badgeW - 56f, by, 44f, badgeH),
                $"{RemainingTargets}/{TotalMissionTargets}", cntStyle, TacticalUiSkin.TextPrimary);

            // 마지막 1~2명이 남았을 때는 넓은 창고에서 헤매지 않도록 잔여 구역 인텔 표시
            if (RemainingTargets > 0 && RemainingTargets <= 2 && activeEnemies.Count > 0)
            {
                TargetDummy nearest = null;
                float bestDist = float.MaxValue;
                Vector3 refPos = playerTransform != null ? playerTransform.position : Vector3.zero;
                for (int i = 0; i < activeEnemies.Count; i++)
                {
                    if (activeEnemies[i] == null || activeEnemies[i].IsDefeated) continue;
                    float d = Vector3.Distance(refPos, activeEnemies[i].transform.position);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        nearest = activeEnemies[i];
                    }
                }
                if (nearest != null && !string.IsNullOrEmpty(nearest.assignedSectorName))
                {
                    float intelW = 204f;
                    float intelH = 24f;
                    Rect intelRect = new Rect(sw - intelW - 26f, by + badgeH + 6f, intelW, intelH);
                    TacticalUiSkin.DrawGlassPanel(intelRect, TacticalUiSkin.GlassDark, new Color(0.94f, 0.71f, 0.28f, 0.28f), false);
                    GUIStyle intelSt = new GUIStyle(GUI.skin.label) { fontSize = 11, alignment = TextAnchor.MiddleRight };
                    TacticalUiSkin.DrawShadowLabel(
                        new Rect(intelRect.x + 8f, intelRect.y, intelRect.width - 18f, intelRect.height),
                        $"잔여 구역 · {nearest.assignedSectorName}", intelSt, TacticalUiSkin.AccentAmber);
                }
            }
            return;
        }

        // 2. 모든 NPC 사살 완료 시 깔끔한 글래스 CLEAR 오버레이
        float cx = sw * 0.5f;
        float cy = sh * 0.5f;

        GUI.color = new Color(0.02f, 0.03f, 0.04f, 0.54f);
        GUI.DrawTexture(new Rect(0f, 0f, sw, sh), Texture2D.whiteTexture);
        TacticalUiSkin.DrawVignette(sw, sh, new Color(0.05f, 0.25f, 0.20f, 0.55f));

        float panelW = Mathf.Min(490f, sw * 0.82f);
        float panelH = 224f;
        Rect card = new Rect(cx - panelW * 0.5f, cy - panelH * 0.5f, panelW, panelH);

        TacticalUiSkin.DrawGlassPanel(card, TacticalUiSkin.GlassDeep, new Color(0.30f, 0.85f, 0.67f, 0.48f));

        GUIStyle clearStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 52,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        TacticalUiSkin.DrawShadowLabel(new Rect(card.x, card.y + 18f, card.width, 60f), "CLEAR", clearStyle, TacticalUiSkin.AccentMint);

        GUIStyle subStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 14,
            alignment = TextAnchor.MiddleCenter
        };
        TacticalUiSkin.DrawShadowLabel(new Rect(card.x, card.y + 80f, card.width, 24f),
            $"전 구역 용의자 제압 완료  ({totalNeutralizedCount} / {TotalMissionTargets})", subStyle, TacticalUiSkin.TextPrimary);

        int mins = Mathf.FloorToInt(missionClearElapsed / 60f);
        int secs = Mathf.FloorToInt(missionClearElapsed % 60f);
        string statLine = $"시간 {mins:00}:{secs:00}";
        if (playerTransform != null)
        {
            PlayerControllers.FPP_PlayerController pc = playerTransform.GetComponent<PlayerControllers.FPP_PlayerController>();
            if (pc != null)
            {
                float acc = pc.statShotsFired > 0 ? (float)pc.statHits / pc.statShotsFired * 100f : 0f;
                statLine += $"   ·   명중률 {acc:F0}%   ·   헤드샷 {pc.statHeadshots}";
            }
        }

        Rect statPill = new Rect(card.x + 44f, card.y + 114f, card.width - 88f, 28f);
        TacticalUiSkin.DrawPill(statPill, new Color(1f, 1f, 1f, 0.06f));
        GUIStyle statStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleCenter };
        TacticalUiSkin.DrawShadowLabel(statPill, statLine, statStyle, TacticalUiSkin.TextMuted);

        GUI.color = new Color(1f, 1f, 1f, 0.09f);
        GUI.DrawTexture(new Rect(card.x + 36f, card.y + 158f, card.width - 72f, 1f), Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUIStyle hintStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        TacticalUiSkin.DrawShadowLabel(new Rect(card.x, card.y + 170f, card.width, 28f),
            "[R] / [Enter]  다시 시작    ·    [P]  작전 보고서    ·    [ESC]  메뉴", hintStyle, TacticalUiSkin.AccentAmber);

        GUI.color = Color.white;
    }

    /// <summary>
    /// SciFi Warehouse(창고 본관·통로·복도·캣워크·상층부 등) 어디서든 벽/선반/상자/허공을 피해
    /// 실제 걸을 수 있는 바닥 위 안전한 CQB 스폰 좌표를 탐색합니다.
    /// </summary>
    private bool TryGetSmartCqbSpawnPosition(int indexHint, out Vector3 validPos)
    {
        validPos = Vector3.zero;
        if (playerTransform == null) return false;

        Vector3 pPos = playerTransform.position;
        Vector3 flatFwd = new Vector3(playerTransform.forward.x, 0f, playerTransform.forward.z);
        if (flatFwd.sqrMagnitude < 0.01f) flatFwd = Vector3.forward;
        flatFwd.Normalize();

        Vector3 chestOrigin = pPos + Vector3.up * 1.15f;
        float minDist = Mathf.Max(5.5f, spawnForwardRange.x);
        float maxDist = Mathf.Max(minDist + 2f, spawnForwardRange.y);

        // 1단계: 플레이어 시야 전방 ~ 측면 부채꼴 방향으로 열린 통로/창고 바닥 탐색
        float[] directAngles = new float[] { 0f, -15f, 15f, -30f, 30f, -48f, 48f, -68f, 68f, -95f, 95f, -135f, 135f, 180f };
        for (int i = 0; i < directAngles.Length; i++)
        {
            float ang = directAngles[(i + indexHint * 3) % directAngles.Length] + Random.Range(-7f, 7f);
            Vector3 rayDir = Quaternion.Euler(0f, ang, 0f) * flatFwd;

            float clearDist = maxDist;
            if (Physics.Raycast(chestOrigin, rayDir, out RaycastHit wallHit, maxDist + 1f, ~0, QueryTriggerInteraction.Ignore))
            {
                clearDist = wallHit.distance - 1.0f;
            }

            if (clearDist >= minDist)
            {
                float spawnDist = Random.Range(minDist, Mathf.Min(maxDist, clearDist));
                Vector3 sample = pPos + rayDir * spawnDist;
                if (TrySnapAndValidateSpawnPoint(sample, pPos, out validPos))
                {
                    return true;
                }
            }
        }

        // 2단계: 선반·상자·벽 코너 너머 L자형 통로 매복 지점 탐색 (정면이 선반에 막혀 있을 때 유용)
        float[] branchAngles = new float[] { -60f, 60f, -90f, 90f, -30f, 30f, -120f, 120f };
        for (int i = 0; i < branchAngles.Length; i++)
        {
            float ang = branchAngles[(i + indexHint) % branchAngles.Length] + Random.Range(-10f, 10f);
            Vector3 dir1 = Quaternion.Euler(0f, ang, 0f) * flatFwd;
            float leg1Max = 12f;
            if (Physics.Raycast(chestOrigin, dir1, out RaycastHit hit1, leg1Max + 1f, ~0, QueryTriggerInteraction.Ignore))
            {
                leg1Max = hit1.distance - 1.0f;
            }
            if (leg1Max < 3.5f) continue;

            Vector3 corner = pPos + dir1 * Random.Range(3.2f, leg1Max);
            Vector3 cornerChest = corner + Vector3.up * 1.15f;

            // 코너에서 원래 전방 또는 ±90도 방향으로 꺾어 들어가기
            Vector3[] turns = new Vector3[] { flatFwd, Quaternion.Euler(0f, 90f, 0f) * dir1, Quaternion.Euler(0f, -90f, 0f) * dir1 };
            for (int t = 0; t < turns.Length; t++)
            {
                Vector3 dir2 = turns[t];
                float leg2Max = 12f;
                if (Physics.Raycast(cornerChest, dir2, out RaycastHit hit2, leg2Max + 1f, ~0, QueryTriggerInteraction.Ignore))
                {
                    leg2Max = hit2.distance - 1.0f;
                }
                if (leg2Max >= 3.5f)
                {
                    Vector3 sample = corner + dir2 * Random.Range(3.2f, leg2Max);
                    if (TrySnapAndValidateSpawnPoint(sample, pPos, out validPos))
                    {
                        return true;
                    }
                }
            }
        }

        // 3단계: 좁은 복도용 360도 근거리 폴백 탐색
        for (int deg = 0; deg < 360; deg += 30)
        {
            Vector3 rayDir = Quaternion.Euler(0f, deg + indexHint * 17f, 0f) * Vector3.forward;
            float clearD = 11f;
            if (Physics.Raycast(chestOrigin, rayDir, out RaycastHit wHit, 12f, ~0, QueryTriggerInteraction.Ignore))
            {
                clearD = wHit.distance - 0.9f;
            }
            if (clearD >= 4.2f)
            {
                Vector3 sample = pPos + rayDir * Random.Range(4.0f, clearD);
                if (TrySnapAndValidateSpawnPoint(sample, pPos, out validPos))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private bool TrySnapAndValidateSpawnPoint(Vector3 horizontalCandidate, Vector3 playerPos, out Vector3 snappedPos)
    {
        snappedPos = Vector3.zero;

        // 1) 후보 위치 바로 아래에 실제 걸을 수 있는 바닥 콜라이더가 있는지 검사 (허공/천장 스폰 방지)
        RaycastHit[] floorHits = Physics.RaycastAll(
            horizontalCandidate + Vector3.up * 1.5f,
            Vector3.down,
            3.4f,
            ~0,
            QueryTriggerInteraction.Ignore);

        if (floorHits == null || floorHits.Length == 0) return false;
        System.Array.Sort(floorHits, (a, b) => a.distance.CompareTo(b.distance));

        bool foundFloor = false;
        Vector3 floorPoint = Vector3.zero;
        for (int i = 0; i < floorHits.Length; i++)
        {
            Collider c = floorHits[i].collider;
            if (c == null) continue;
            if (playerTransform != null && c.transform.IsChildOf(playerTransform)) continue;
            if (floorHits[i].normal.y < 0.75f) continue;
            floorPoint = floorHits[i].point;
            foundFloor = true;
            break;
        }
        if (!foundFloor) return false;

        // 2) 플레이어와 너무 가깝지 않은지 확인
        if (Vector3.Distance(floorPoint, playerPos) < 4.5f) return false;

        // 3) 사람 크기 캡슐 공간이 선반/상자/기둥/벽과 겹치지 않는지 확인
        Vector3 capBottom = floorPoint + Vector3.up * 0.45f;
        Vector3 capTop = floorPoint + Vector3.up * 1.75f;
        if (Physics.CheckCapsule(capBottom, capTop, 0.36f, ~0, QueryTriggerInteraction.Ignore))
        {
            return false;
        }

        // 4) 다른 활성 용의자와 겹치지 않는지 확인
        for (int e = 0; e < activeEnemies.Count; e++)
        {
            if (activeEnemies[e] != null &&
                Vector3.Distance(activeEnemies[e].transform.position, floorPoint) < 3.5f)
            {
                return false;
            }
        }

        snappedPos = floorPoint;
        return true;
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
    private static void AutoLoadSciFiWarehouseOnce()
    {
        EditorApplication.delayCall += () =>
        {
            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!SessionState.GetBool("AimLab_SciFiWarehouse_v1", false) ||
                GameObject.Find("Floors & Floor Props") == null ||
                GameObject.Find("Walls") == null ||
                GameObject.Find("FirstPersonPlayer") != null ||
                GameObject.Find("Player_HumanDummy") == null ||
                GameObject.Find("EnemyAI_Spawner") == null ||
                GameObject.Find("SCOPE_ARMGDMRSMGSG_BRAVO4_Simple") == null ||
                AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(KinemationControllerPath) == null)
            {
                SessionState.SetBool("AimLab_SciFiWarehouse_v1", true);
                LoadSciFiWarehouseMap();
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

    /// <summary>
    /// SciFi Warehouse Kit의 Built-in Standard 머티리얼 30종을 Unity 6 URP/Lit으로 자동 변환합니다
    /// (알베도, 노멀, 메탈릭, 스무스니스, 투명/알파클립, 이미션 속성 전부 유지하여 핑크색 깨짐 방지).
    /// </summary>
    private static void EnsureSciFiWarehouseMaterialsUrp()
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) return;

        string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { SciFiWarehouseMaterialsDir });
        int converted = 0;
        foreach (string guid in matGuids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null || mat.shader == null) continue;
            if (mat.shader == urpLit) continue;
            if (mat.shader.name.Contains("Skybox")) continue;

            Texture mainTex = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null;
            Vector2 mainScale = mat.HasProperty("_MainTex") ? mat.GetTextureScale("_MainTex") : Vector2.one;
            Vector2 mainOffset = mat.HasProperty("_MainTex") ? mat.GetTextureOffset("_MainTex") : Vector2.zero;
            Color baseColor = mat.HasProperty("_Color") ? mat.GetColor("_Color") : Color.white;
            Texture bumpMap = mat.HasProperty("_BumpMap") ? mat.GetTexture("_BumpMap") : null;
            float bumpScale = mat.HasProperty("_BumpScale") ? mat.GetFloat("_BumpScale") : 1f;
            float metallic = mat.HasProperty("_Metallic") ? mat.GetFloat("_Metallic") : 0f;
            float smoothness = mat.HasProperty("_Glossiness") ? mat.GetFloat("_Glossiness") : 0.5f;
            float cutoff = mat.HasProperty("_Cutoff") ? mat.GetFloat("_Cutoff") : 0.5f;
            int stdMode = mat.HasProperty("_Mode") ? Mathf.RoundToInt(mat.GetFloat("_Mode")) : 0;
            Texture emissionMap = mat.HasProperty("_EmissionMap") ? mat.GetTexture("_EmissionMap") : null;
            Color emissionColor = mat.HasProperty("_EmissionColor") ? mat.GetColor("_EmissionColor") : Color.black;
            bool hasEmission = mat.IsKeywordEnabled("_EMISSION") || emissionMap != null ||
                               (emissionColor.r > 0.01f || emissionColor.g > 0.01f || emissionColor.b > 0.01f);

            mat.shader = urpLit;

            if (mainTex != null)
            {
                mat.SetTexture("_BaseMap", mainTex);
                mat.SetTextureScale("_BaseMap", mainScale);
                mat.SetTextureOffset("_BaseMap", mainOffset);
            }
            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);

            if (bumpMap != null)
            {
                mat.SetTexture("_BumpMap", bumpMap);
                mat.SetFloat("_BumpScale", bumpScale);
                mat.EnableKeyword("_NORMALMAP");
            }
            else
            {
                mat.DisableKeyword("_NORMALMAP");
            }

            if (hasEmission)
            {
                if (emissionMap != null) mat.SetTexture("_EmissionMap", emissionMap);
                mat.SetColor("_EmissionColor", emissionColor);
                mat.EnableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else
            {
                mat.DisableKeyword("_EMISSION");
            }

            if (stdMode == 1)
            {
                // Cutout (Shelf Trans, Stairs Trans, Vent Trans, Walls Alpha)
                mat.SetFloat("_Surface", 0f);
                mat.SetFloat("_AlphaClip", 1f);
                mat.SetFloat("_Cutoff", cutoff);
                mat.EnableKeyword("_ALPHATEST_ON");
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetOverrideTag("RenderType", "TransparentCutout");
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
                mat.SetInt("_ZWrite", 1);
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            }
            else if (stdMode >= 2)
            {
                // Fade / Transparent (Windows, Structure Trans)
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetFloat("_AlphaClip", 0f);
                mat.DisableKeyword("_ALPHATEST_ON");
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            else
            {
                // Opaque
                mat.SetFloat("_Surface", 0f);
                mat.SetFloat("_AlphaClip", 0f);
                mat.DisableKeyword("_ALPHATEST_ON");
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetOverrideTag("RenderType", "Opaque");
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
                mat.SetInt("_ZWrite", 1);
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry;
            }

            EditorUtility.SetDirty(mat);
            converted++;
        }

        if (converted > 0)
        {
            AssetDatabase.SaveAssets();
            Debug.Log($"[AimLab] SciFi Warehouse 머티리얼 {converted}개를 URP/Lit으로 자동 변환 완료!");
        }
    }

    private static void FixSceneParticlesForUrp()
    {
        Shader urpParticle = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (urpParticle == null) return;

        string dustMatPath = $"{SciFiWarehouseMaterialsDir}/URP_DustParticle.mat";
        Material dustMat = AssetDatabase.LoadAssetAtPath<Material>(dustMatPath);
        if (dustMat == null)
        {
            dustMat = new Material(urpParticle);
            dustMat.SetFloat("_Surface", 1f);
            dustMat.SetFloat("_Blend", 0f);
            dustMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            dustMat.SetOverrideTag("RenderType", "Transparent");
            dustMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            dustMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            dustMat.SetInt("_ZWrite", 0);
            dustMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            Color dustCol = new Color(0.85f, 0.88f, 0.90f, 0.25f);
            if (dustMat.HasProperty("_BaseColor")) dustMat.SetColor("_BaseColor", dustCol);
            AssetDatabase.CreateAsset(dustMat, dustMatPath);
        }

        foreach (ParticleSystemRenderer psr in Object.FindObjectsByType<ParticleSystemRenderer>(FindObjectsSortMode.None))
        {
            if (psr == null) continue;
            if (psr.sharedMaterial == null ||
                psr.sharedMaterial.shader == null ||
                !psr.sharedMaterial.shader.name.StartsWith("Universal Render Pipeline"))
            {
                psr.sharedMaterial = dustMat;
            }
        }
    }

    [MenuItem("AimLab/SciFi Warehouse 맵으로 교체 & 플레이어·SCAR-L·AI·VLM 세팅하기")]
    public static void LoadSciFiWarehouseMap()
    {
        string sampleScenePath = "Assets/Scenes/SampleScene.unity";

        EnsureSciFiWarehouseMaterialsUrp();

        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (GameObject.Find("Floors & Floor Props") == null || GameObject.Find("Walls") == null)
        {
            if (!System.IO.File.Exists(SciFiWarehouseScenePath))
            {
                Debug.LogWarning("[AimLab] SciFi_Warehouse.unity 파일을 찾을 수 없습니다: " + SciFiWarehouseScenePath);
                return;
            }
            activeScene = EditorSceneManager.OpenScene(SciFiWarehouseScenePath, OpenSceneMode.Single);
        }

        FixSceneParticlesForUrp();

        // SciFi Warehouse 데모 기본 FirstPersonPlayer(구 Input Manager 사용 + 중복 카메라)의 위치를 가져온 뒤 제거
        Vector3 spawnPos = new Vector3(12.46f, 0.02f, 3.36f);
        Quaternion spawnRot = new Quaternion(0f, -0.28151128f, 0f, 0.9595579f);

        GameObject demoPlayer = GameObject.Find("FirstPersonPlayer");
        if (demoPlayer != null)
        {
            spawnPos = new Vector3(demoPlayer.transform.position.x, 0.02f, demoPlayer.transform.position.z);
            spawnRot = Quaternion.Euler(0f, demoPlayer.transform.eulerAngles.y, 0f);
            DestroyImmediate(demoPlayer);
        }

        if (Physics.Raycast(spawnPos + Vector3.up * 2.0f, Vector3.down, out RaycastHit floorHit, 5.0f, ~0, QueryTriggerInteraction.Ignore))
        {
            spawnPos.y = floorHit.point.y + 0.02f;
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
        playerObj.transform.rotation = spawnRot;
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

        if (playerObj.GetComponent<VlmTacticalSystem>() == null)
            playerObj.AddComponent<VlmTacticalSystem>();
        if (playerObj.GetComponent<PushPhysics>() == null)
            playerObj.AddComponent<PushPhysics>();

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
        spawner.maxActiveEnemies = 3;
        spawner.totalMissionTargets = 10;
        spawner.useTacticalSectorDeployment = true;
        spawner.additionalSpawnMoveDistance = 15f;
        spawner.spawnForwardRange = new Vector2(8.5f, 20f);
        spawner.ResolveAssets();

        GameObject menuObj = GameObject.Find("GameOpeningMenu");
        if (menuObj == null)
        {
            menuObj = new GameObject("GameOpeningMenu");
            SceneManager.MoveGameObjectToScene(menuObj, activeScene);
        }
        if (menuObj.GetComponent<GameOpeningMenu>() == null)
        {
            menuObj.AddComponent<GameOpeningMenu>();
        }

        Selection.activeGameObject = playerObj;
        EditorSceneManager.MarkSceneDirty(activeScene);
        EditorSceneManager.SaveScene(activeScene, sampleScenePath);

        Debug.Log("[AimLab] SciFi Warehouse 맵 교체 + URP 머티리얼 변환 + 플레이어(Kinemation/SCAR-L/VLM) & AI 스포너 세팅 완료!");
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
