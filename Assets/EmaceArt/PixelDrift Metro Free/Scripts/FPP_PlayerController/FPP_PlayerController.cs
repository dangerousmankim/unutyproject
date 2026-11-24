using UnityEngine;
using Kinemation.SightsAligner;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace PlayerControllers
{
    /// <summary>
    /// Ready or Not 스타일 CQB 전술 컨트롤러 + Kinemation 상황별 애니메이션 연동:
    /// - Kinemation (CoreAnimComponent & AnimToolkitLib) 기반 상황별 애니메이션:
    ///   1) Idle (호흡 및 전술 사격 대기 자세, 양손 총기/수직그립 IK 파지)
    ///   2) Walk (전/후/좌/우 보행 스트라이드 및 총기 보행 흔들림)
    ///   3) Run / Sprint (Left Shift 전술 질주 - 총기를 가슴 앞으로 기울이는 택티컬 스프린트 모션)
    ///   4) Crouch (Left Ctrl/C 앉기 - 무릎/골반 낮추기 및 CQB 캔티드 사격 자세)
    ///   5) Jump & Land (Space 점프 체공 및 착지 쿠션 충격 모션)
    ///   6) Lean Q/E (코너 피킹 상체 기울이기)
    ///   7) Aim ADS (우클릭 Kinemation SightsAligner 정조준 및 Bravo4 4배율 스코프 뷰)
    ///   8) Shoot (좌클릭 상체/어깨 반동 및 노리쇠 왕복)
    ///   9) Reload (R키 30발 탄창 재장전 - 왼손 IK가 탄창 탈부착 및 노리쇠 당김 수행)
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class FPP_PlayerController : MonoBehaviour
    {
        [Header("CQB Tactical Movement")]
        public float walkSpeed = 3.8f;
        public float runSpeed = 6.5f;
        public float crouchSpeed = 2.0f;
        public float gravity = -20f;

        [Header("Jump")]
        public bool canJump = true;
        public float jumpHeight = 1.0f;

        [Header("Crouch & Tactical Lean (Q/E)")]
        public float crouchHeight = 1f;
        public KeyCode crouchKey = KeyCode.LeftControl;
        public float crouchTransitionSpeed = 10f;
        public float maxLeanAngle = 12f;
        public float maxLeanOffset = 0.24f;
        public float leanTransitionSpeed = 9f;

        [Header("View (Camera)")]
        public Transform cameraTransform;
        public float mouseSensitivity = 2f;
        public float maxLookAngle = 80f;
        public bool invertMouseY = false;

        [Header("Third Person Mode (PUBG Over-The-Shoulder TPP)")]
        public bool isThirdPerson = false;
        public Vector3 tppOffset = new Vector3(0.52f, 1.66f, -2.15f);
        public KeyCode viewToggleKey = KeyCode.V;

        [Header("Player Health (6 Hits to Die)")]
        [Tooltip("플레이어 최대 체력 (NPC 총격 6발 피격 시 사망)")]
        public int maxHealth = 6;
        [Tooltip("현재 남은 체력 (0이 되면 사망)")]
        public int currentHealth = 6;
        public bool isDead = false;
        [Tooltip("마지막 피격 후 이 시간(초) 동안 총에 맞지 않으면 체력 자동 회복 시작")]
        public float healthRegenDelay = 5f;
        [Tooltip("회복 시작 후 체력 1칸이 차오르는 데 걸리는 시간(초)")]
        public float healthRegenInterval = 1.2f;
        private float _regenProgress;

        // --- VLM 작전 리포트(AAR)용 전투 통계 및 이벤트 ---
        public int statShotsFired { get; private set; }
        public int statHits { get; private set; }
        public int statHeadshots { get; private set; }
        public int statDamageTaken { get; private set; }
        public int statDeaths { get; private set; }
        public event System.Action<int> Damaged;
        public event System.Action Died;

        public bool IsReloading => _isReloading;
        public float AdsBlend => Mathf.Max(_adsBlend, _tppAimBlend);
        public bool IsCrouching => _isCrouching;
        public bool IsSprinting => _isRunningInput && _moveInput.sqrMagnitude > 0.01f && !_isCrouching;
        public Camera PlayerCamera => _cam;

        [Header("Character Model & Kinemation Animation")]
        public GameObject characterModel;
        public bool hideModelInFPP = false;
        public CoreAnimComponent kinemationComponent;
        public Animator playerAnimator;

        [Header("Head Bobbing (FPP only)")]
        public bool headBobEnabled = true;
        public float bobFrequency = 1.6f;
        public float bobAmplitude = 0.035f;

        [Header("SCAR-L Weapon, 30-Round Magazine & Animation")]
        public GameObject fpsWeaponObject;
        public Animator weaponAnimator;
        [Tooltip("SCAR-L 1탄창 최대 장탄수 (기본 30발)")]
        public int magazineSize = 30;
        [Tooltip("현재 탄창에 남은 탄약 수")]
        public int currentAmmo = 30;
        public float fireRate = 0.11f;
        public float shootRange = 250f;
        public float reloadDuration = 2.2f;
        public bool showCrosshair = true;

        [Header("SCAR-L Attachment References (Auto-Resolved)")]
        public Transform scopePointTransform;
        public Transform magazinePointTransform;
        public Transform gripPointTransform;
        public Transform laserPointMountTransform;
        public Transform scopeAttachment;
        public Transform magazineAttachment;
        public Transform gripAttachment;
        public Transform laserAttachment;
        public Transform rootBoneTransform;
        public Transform boltBoneTransform;

        [Header("Bravo4 Scope 4x Magnification (Right Click) & Laser (F Key)")]
        public Vector3 hipWeaponLocalPos = new Vector3(0.19f, -0.20f, 0.38f);
        public Vector3 adsWeaponLocalPos = new Vector3(0.0f, -0.1525f, 0.26f);
        public float hipFov = 70f;
        [Tooltip("스코프 정조준 시 배율 시야각 (기본 18도 = 약 4배율 확대, 마우스 휠로 2배율~6배율 조절 가능)")]
        public float adsFov = 18f;
        public float adsTransitionSpeed = 14f;
        public bool laserEnabled = true;

        private CharacterController _cc;
        private Camera _cam;
        private float _verticalVelocity;
        private float _cameraPitch;
        private float _bobTimer;
        private Vector3 _cameraLocalOrigin;
        private float _defaultHeight;
        private bool _isCrouching;
        private bool _isRunningInput;
        private bool _wasGrounded = true;
        private Vector2 _moveInput;
        private float _currentLean;
        private float _nextFireTime;
        private float _reloadStartTime = -10f;
        private float _reloadEndTime;
        private bool _isReloading;
        private bool _ammoRefilledThisReload;
        private float _lastShotTime = -10f;
        private float _lastEmptyClickTime = -10f;
        private float _adsBlend;
        private float _tppAimBlend;
        private float _sprintBlend;
        private float _crouchWeaponBlend;
        private float _airWeaponOffset;
        private float _landWeaponImpulse;
        private float _lastDamageTime = -10f;
        private Vector3 _initialSpawnPosition;
        private Quaternion _initialSpawnRotation;
        private bool _weaponRenderersHiddenForScope;
        private Vector3 _recoilOffsetPos;
        private Vector3 _recoilOffsetEuler;
        private LineRenderer _laserLine;
        private Transform _laserEmitterPoint;
        private GameObject _laserDot;
        private float _smoothHealthFill = 6f;

        private struct DamageIndicator
        {
            public Vector3 attackerWorldPos;
            public float hitTime;
            public float duration;
        }
        private readonly System.Collections.Generic.List<DamageIndicator> _damageIndicators =
            new System.Collections.Generic.List<DamageIndicator>();
        private Renderer[] _weaponRenderers;
        private Renderer[] _characterRenderers;
        private static Texture2D _scopeOverlayTex;

        private static readonly Vector3 ScopeMountPos = new Vector3(0f, 0.11857286f, 0.0545f);
        private static readonly Vector3 MagMountPos = new Vector3(0f, 0.028309405f, 0.11340042f);
        private static readonly Vector3 GripMountPos = new Vector3(0f, 0.04176285f, 0.3271f);
        private static readonly Vector3 LaserMountPos = new Vector3(-0.030600144f, 0.070162885f, 0.29741678f);
        private static readonly Quaternion LaserMountRot = new Quaternion(0f, 0f, -0.7071066f, 0.70710695f);

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            _defaultHeight = _cc.height;
            _initialSpawnPosition = transform.position;
            _initialSpawnRotation = transform.rotation;

            if (cameraTransform != null)
            {
                _cameraLocalOrigin = cameraTransform.localPosition;
                _cam = cameraTransform.GetComponent<Camera>();
            }

            if (adsFov > 24f)
            {
                adsFov = 18f;
            }

            // 배그(PUBG) 스타일 우측 어깨 너머(Over-the-shoulder) 3인칭 기본 오프셋 보장
            if (Mathf.Abs(tppOffset.x) < 0.1f)
            {
                tppOffset = new Vector3(0.52f, 1.66f, -2.15f);
            }

            if (hipWeaponLocalPos.z > 0.42f)
            {
                hipWeaponLocalPos = new Vector3(0.19f, -0.20f, 0.38f);
            }

            maxHealth = 6;
            currentHealth = maxHealth;
            isDead = false;

            magazineSize = 30;
            currentAmmo = magazineSize;

            if (!GameOpeningMenu.IsMenuOpen)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }

            SetupModel();
            SetupWeaponReferences();
            SetupKinemationReferences();
            EnsureScopeOverlayTexture();
        }

        /// <summary>
        /// 상대 NPC의 사격에 맞았을 때 호출됩니다 (공격자 월드 좌표 전달 시 화면 중앙 피격 방향 인디케이터 표시).
        /// </summary>
        public void TakeDamage(int amount, Vector3 attackerWorldPos)
        {
            if (!isDead)
            {
                _damageIndicators.Add(new DamageIndicator
                {
                    attackerWorldPos = attackerWorldPos,
                    hitTime = Time.time,
                    duration = 1.45f
                });
                while (_damageIndicators.Count > 5)
                {
                    _damageIndicators.RemoveAt(0);
                }
            }
            TakeDamage(amount);
        }

        /// <summary>
        /// 상대 NPC의 사격에 맞았을 때 호출됩니다. 총 6발 피격 시 플레이어가 사망합니다.
        /// </summary>
        public void TakeDamage(int amount = 1)
        {
            if (isDead) return;

            currentHealth = Mathf.Max(0, currentHealth - amount);
            _lastDamageTime = Time.time;
            _regenProgress = 0f;
            statDamageTaken += amount;
            Damaged?.Invoke(amount);

            // 피격 시 화면/총기 미세 흔들림 피드백
            _recoilOffsetPos += new Vector3(Random.Range(-0.006f, 0.006f), -0.008f, -0.012f);
            _recoilOffsetEuler += new Vector3(-Random.Range(1.8f, 3.2f), Random.Range(-2.0f, 2.0f), Random.Range(-2.0f, 2.0f));

            if (currentHealth <= 0)
            {
                isDead = true;
                _isReloading = false;
                _adsBlend = 0f;
                _tppAimBlend = 0f;
                SetWeaponRenderersVisible(true);
                statDeaths++;
                Died?.Invoke();
            }
        }

        public void RespawnPlayer()
        {
            _regenProgress = 0f;
            isDead = false;
            currentHealth = maxHealth;
            _smoothHealthFill = maxHealth;
            currentAmmo = magazineSize;
            _damageIndicators.Clear();
            VlmTacticalSystem.CloseReportIfOpen();
            _isReloading = false;
            _adsBlend = 0f;
            _tppAimBlend = 0f;
            _cameraPitch = 0f;
            _currentLean = 0f;

            if (_cc != null) _cc.enabled = false;
            transform.SetPositionAndRotation(_initialSpawnPosition, _initialSpawnRotation);
            if (_cc != null) _cc.enabled = true;
        }

        public void SetupWeaponReferences()
        {
            Transform extraTps = transform.Find("SCAR_L_TPS");
            if (extraTps != null) Destroy(extraTps.gameObject);

            if (cameraTransform != null && _cam == null)
                _cam = cameraTransform.GetComponent<Camera>();

            if (fpsWeaponObject == null && cameraTransform != null)
            {
                Transform foundFps = cameraTransform.Find("SCAR_L");
                if (foundFps == null) foundFps = cameraTransform.Find("SCAR_L_FPS");
                if (foundFps != null) fpsWeaponObject = foundFps.gameObject;
            }

            if (fpsWeaponObject != null)
            {
                if (weaponAnimator == null)
                    weaponAnimator = fpsWeaponObject.GetComponentInChildren<Animator>(true);

                rootBoneTransform = fpsWeaponObject.transform.Find("joint_SCARL_00");
                if (rootBoneTransform != null)
                    boltBoneTransform = rootBoneTransform.Find("joint_SCARL_01");

                scopePointTransform = fpsWeaponObject.transform.Find("SCOPE1_Point");
                magazinePointTransform = fpsWeaponObject.transform.Find("MAGAZINE_point");
                gripPointTransform = fpsWeaponObject.transform.Find("RVG_point");
                laserPointMountTransform = fpsWeaponObject.transform.Find("LASERDESIGNATOR_point");

                if (scopePointTransform != null && scopePointTransform.childCount > 0)
                    scopeAttachment = scopePointTransform.GetChild(0);
                if (magazinePointTransform != null && magazinePointTransform.childCount > 0)
                    magazineAttachment = magazinePointTransform.GetChild(0);
                if (gripPointTransform != null && gripPointTransform.childCount > 0)
                    gripAttachment = gripPointTransform.GetChild(0);
                if (laserPointMountTransform != null && laserPointMountTransform.childCount > 0)
                {
                    laserAttachment = laserPointMountTransform.GetChild(0);
                    _laserEmitterPoint = laserAttachment.Find("laser_point");
                }

                SetupScopeOcularGlassOnModel();
                SetupLaserLineRenderer();
                _weaponRenderers = fpsWeaponObject.GetComponentsInChildren<Renderer>(true);
            }

            if (weaponAnimator != null)
            {
                weaponAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                weaponAnimator.SetBool("Reload", false);
            }

            SetupKinemationReferences();
        }

        /// <summary>
        /// Kinemation(SightsAligner / CoreAnimComponent)을 플레이어 캐릭터에 장착하고
        /// 총기 그립(권총손잡이, 수직그립, 탄창, 노리쇠, 조준경)과 본 IK를 연결합니다.
        /// </summary>
        public void SetupKinemationReferences()
        {
            if (playerAnimator == null)
                playerAnimator = GetComponent<Animator>();

            if (kinemationComponent == null)
                kinemationComponent = GetComponent<CoreAnimComponent>();
            if (kinemationComponent == null)
                kinemationComponent = gameObject.AddComponent<CoreAnimComponent>();

            kinemationComponent.SetupBones();

            if (fpsWeaponObject != null)
            {
                kinemationComponent.weaponRootTransform = fpsWeaponObject.transform;
                kinemationComponent.magazineTransform = magazineAttachment != null ? magazineAttachment : magazinePointTransform;
                kinemationComponent.boltTransform = boltBoneTransform;

                // 오른손 권총손잡이(Pistol Grip) IK 타겟
                Transform rGrip = fpsWeaponObject.transform.Find("Kinemation_RightHandGrip");
                if (rGrip == null)
                {
                    GameObject rgObj = new GameObject("Kinemation_RightHandGrip");
                    rgObj.transform.SetParent(fpsWeaponObject.transform, false);
                    rgObj.transform.localPosition = new Vector3(0.015f, -0.025f, -0.02f);
                    rgObj.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
                    rGrip = rgObj.transform;
                }
                kinemationComponent.rightHandGripTarget = rGrip;

                // 왼손 수직그립(GRIP_2) IK 타겟
                Transform lGripParent = gripPointTransform != null ? gripPointTransform : fpsWeaponObject.transform;
                Transform lGrip = lGripParent.Find("Kinemation_LeftHandGrip");
                if (lGrip == null)
                {
                    GameObject lgObj = new GameObject("Kinemation_LeftHandGrip");
                    lgObj.transform.SetParent(lGripParent, false);
                    lgObj.transform.localPosition = gripPointTransform != null
                        ? new Vector3(0f, -0.045f, 0f)
                        : new Vector3(-0.01f, -0.01f, 0.31f);
                    lgObj.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                    lGrip = lgObj.transform;
                }
                kinemationComponent.leftHandGripTarget = lGrip;

                if (kinemationComponent.aimData.pivotPoint == null)
                    kinemationComponent.aimData.pivotPoint = fpsWeaponObject.transform;
                if (kinemationComponent.aimData.aimPoint == null && scopePointTransform != null)
                    kinemationComponent.aimData.aimPoint = scopePointTransform;
                if (kinemationComponent.aimData.aimSpeed <= 0.01f)
                    kinemationComponent.aimData.aimSpeed = 12f;
            }

            if (characterModel != null)
            {
                _characterRenderers = characterModel.GetComponentsInChildren<Renderer>(true);
            }
        }

        private void SetupScopeOcularGlassOnModel()
        {
            if (scopeAttachment == null) return;
            Transform existingGlass = scopeAttachment.Find("Bravo4_OcularLensDark");
            if (existingGlass != null) return;

            MeshFilter mf = scopeAttachment.GetComponentInChildren<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return;

            Bounds b = mf.sharedMesh.bounds;
            GameObject lensObj = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            lensObj.name = "Bravo4_OcularLensDark";
            Collider col = lensObj.GetComponent<Collider>();
            if (col != null) Destroy(col);

            lensObj.transform.SetParent(mf.transform, false);
            lensObj.transform.localPosition = new Vector3(b.center.x, b.center.y + 0.0085f, b.min.z - 0.0008f);
            lensObj.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            lensObj.transform.localScale = new Vector3(0.031f, 0.0006f, 0.031f);

            Renderer r = lensObj.GetComponent<Renderer>();
            if (r != null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Lit");
                if (sh == null) sh = Shader.Find("Standard");
                if (sh != null)
                {
                    Material darkLensMat = new Material(sh);
                    Color lensColor = new Color(0.04f, 0.10f, 0.14f, 1f);
                    darkLensMat.color = lensColor;
                    if (darkLensMat.HasProperty("_BaseColor")) darkLensMat.SetColor("_BaseColor", lensColor);
                    if (darkLensMat.HasProperty("_Smoothness")) darkLensMat.SetFloat("_Smoothness", 0.92f);
                    if (darkLensMat.HasProperty("_Metallic")) darkLensMat.SetFloat("_Metallic", 0.6f);
                    r.sharedMaterial = darkLensMat;
                }
            }
        }

        private void SetupLaserLineRenderer()
        {
            if (laserAttachment == null) return;
            if (_laserEmitterPoint == null) _laserEmitterPoint = laserAttachment.Find("laser_point");
            if (_laserEmitterPoint == null) _laserEmitterPoint = laserAttachment;

            _laserLine = _laserEmitterPoint.GetComponent<LineRenderer>();
            if (_laserLine == null) _laserLine = _laserEmitterPoint.gameObject.AddComponent<LineRenderer>();

            _laserLine.useWorldSpace = true;
            _laserLine.positionCount = 2;
            _laserLine.startWidth = 0.0025f;
            _laserLine.endWidth = 0.0045f;
            _laserLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _laserLine.receiveShadows = false;

            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlitShader == null) unlitShader = Shader.Find("Sprites/Default");
            Material laserMat = _laserLine.sharedMaterial;
            if (unlitShader != null && laserMat == null)
            {
                laserMat = new Material(unlitShader);
                Color redLaser = new Color(1f, 0.08f, 0.08f, 0.85f);
                laserMat.color = redLaser;
                if (laserMat.HasProperty("_BaseColor")) laserMat.SetColor("_BaseColor", redLaser);
                _laserLine.sharedMaterial = laserMat;
            }

            if (_laserDot == null)
            {
                _laserDot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _laserDot.name = "SCARL_LaserDot";
                Collider dotCol = _laserDot.GetComponent<Collider>();
                if (dotCol != null) Destroy(dotCol);
                _laserDot.transform.localScale = Vector3.one * 0.024f;
                Renderer dotRend = _laserDot.GetComponent<Renderer>();
                if (dotRend != null)
                {
                    dotRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    dotRend.receiveShadows = false;
                    if (laserMat != null) dotRend.sharedMaterial = laserMat;
                }
                _laserDot.SetActive(false);
            }
        }

        private void SetupModel()
        {
            if (characterModel == null && GetComponentInChildren<SkinnedMeshRenderer>() != null)
            {
                characterModel = GetComponentInChildren<SkinnedMeshRenderer>().gameObject;
            }

            if (characterModel == null)
            {
                characterModel = GameObject.CreatePrimitive(PrimitiveType.Cube);
                characterModel.name = "Character_Placeholder";
                characterModel.transform.SetParent(this.transform);
                characterModel.transform.localScale = new Vector3(0.4f, _defaultHeight, 0.2f);
                characterModel.transform.localPosition = new Vector3(0f, _defaultHeight / 2f, 0f);

                Destroy(characterModel.GetComponent<BoxCollider>());

                Renderer rend = characterModel.GetComponent<Renderer>();
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Standard");
                rend.material = new Material(shader);
                rend.material.color = Color.gray;
                if (rend.material.HasProperty("_BaseColor"))
                    rend.material.SetColor("_BaseColor", Color.gray);
            }
        }

        private void Update()
        {
            if (GameOpeningMenu.IsMenuOpen) return;

            HandleCursorLock();

            if (isDead)
            {
                bool respawnPressed = false;
#if ENABLE_INPUT_SYSTEM
                if (Keyboard.current != null &&
                    (Keyboard.current.rKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame))
                {
                    respawnPressed = true;
                }
#else
                if (Input.GetKeyDown(KeyCode.R) || Input.GetKeyDown(KeyCode.Return))
                {
                    respawnPressed = true;
                }
#endif
                if (respawnPressed)
                {
                    RespawnPlayer();
                    return;
                }

                if (cameraTransform != null)
                {
                    cameraTransform.localPosition = Vector3.Lerp(cameraTransform.localPosition, new Vector3(0f, 0.25f, 0.1f), Time.deltaTime * 6f);
                    cameraTransform.localRotation = Quaternion.Slerp(cameraTransform.localRotation, Quaternion.Euler(15f, 0f, 65f), Time.deltaTime * 5f);
                }
                return;
            }

            HandleHealthRegen();
            HandleViewToggle();
            HandleCrouchAndLean();
            HandleMouseLook();
            HandleMovement();
            HandleWeaponActions();
            UpdateKinemationState();
            UpdateCameraView();
        }

        private void LateUpdate()
        {
            if (isDead || GameOpeningMenu.IsMenuOpen) return;

            UpdateWeaponAndAttachmentAnimations();
            if (kinemationComponent != null)
            {
                kinemationComponent.EvaluateKinemationPose();
            }
            UpdateLaserSightBeam();
        }

        /// <summary>
        /// 플레이어의 현재 행동 상황(정지, 보행, 질주, 앉기, 점프/착지, Q/E 피킹, 우클릭 조준, 재장전, 사격)을
        /// Kinemation CoreAnimComponent 및 Animator에 실시간 전달합니다.
        /// </summary>
        /// <summary>
        /// 마지막 피격 후 healthRegenDelay초 동안 총에 맞지 않으면 healthRegenInterval초마다 체력 1칸씩 자동 회복합니다.
        /// </summary>
        private void HandleHealthRegen()
        {
            if (currentHealth >= maxHealth)
            {
                _regenProgress = 0f;
                return;
            }

            if (Time.time - _lastDamageTime < healthRegenDelay)
            {
                _regenProgress = 0f;
                return;
            }

            _regenProgress += Time.deltaTime / Mathf.Max(0.1f, healthRegenInterval);
            if (_regenProgress >= 1f)
            {
                _regenProgress = 0f;
                currentHealth = Mathf.Min(maxHealth, currentHealth + 1);
            }
        }

        private void UpdateKinemationState()
        {
            if (kinemationComponent == null) return;

            Vector3 horizVel = new Vector3(_cc.velocity.x, 0f, _cc.velocity.z);
            float speedMag = horizVel.magnitude;
            bool isMovingNow = speedMag > 0.15f && _moveInput.sqrMagnitude > 0.01f;
            float speedNorm = Mathf.Clamp01(speedMag / Mathf.Max(0.1f, runSpeed));
            bool isSprintingNow = isMovingNow && _isRunningInput && !_isCrouching && !_isReloading && _adsBlend < 0.25f;

            float reloadNorm = _isReloading
                ? Mathf.Clamp01((Time.time - _reloadStartTime) / Mathf.Max(0.1f, reloadDuration))
                : 0f;

            float shotElapsed = Time.time - _lastShotTime;
            float recoilPulse = (shotElapsed >= 0f && shotElapsed < 0.12f) ? 1f : 0f;

            kinemationComponent.SetSituationalState(
                isMovingNow,
                isSprintingNow,
                _isCrouching,
                _cc.isGrounded,
                _isReloading,
                _adsBlend > 0.2f,
                isThirdPerson,
                speedNorm,
                _moveInput,
                _currentLean,
                _cameraPitch,
                reloadNorm,
                recoilPulse,
                _landWeaponImpulse);
        }

        private void HandleWeaponActions()
        {
            if (Cursor.lockState != CursorLockMode.Locked) return;

            if (_isReloading)
            {
                float normReload = (Time.time - _reloadStartTime) / Mathf.Max(0.1f, reloadDuration);
                if (!_ammoRefilledThisReload && normReload >= 0.55f)
                {
                    currentAmmo = magazineSize;
                    _ammoRefilledThisReload = true;
                }
                if (Time.time >= _reloadEndTime)
                {
                    _isReloading = false;
                    currentAmmo = magazineSize;
                    if (weaponAnimator != null && weaponAnimator.GetBool("Reload"))
                    {
                        weaponAnimator.SetBool("Reload", false);
                    }
                }
            }

            bool reloadPressed = false;
            bool shootHeld = false;
            bool shootPressedThisFrame = false;
            bool adsHeld = false;
            bool laserTogglePressed = false;
            float scrollDelta = 0f;

#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
            {
                if (Keyboard.current.rKey.wasPressedThisFrame) reloadPressed = true;
                if (Keyboard.current.fKey.wasPressedThisFrame || Keyboard.current.lKey.wasPressedThisFrame)
                    laserTogglePressed = true;
            }
            if (Mouse.current != null)
            {
                if (Mouse.current.leftButton.isPressed) shootHeld = true;
                if (Mouse.current.leftButton.wasPressedThisFrame) shootPressedThisFrame = true;
                if (Mouse.current.rightButton.isPressed) adsHeld = true;
                scrollDelta = Mouse.current.scroll.ReadValue().y;
            }
#else
            if (Input.GetKeyDown(KeyCode.R)) reloadPressed = true;
            if (Input.GetKeyDown(KeyCode.F) || Input.GetKeyDown(KeyCode.L)) laserTogglePressed = true;
            if (Input.GetMouseButton(0)) shootHeld = true;
            if (Input.GetMouseButtonDown(0)) shootPressedThisFrame = true;
            if (Input.GetMouseButton(1)) adsHeld = true;
            scrollDelta = Input.mouseScrollDelta.y;
#endif

            if (laserTogglePressed)
            {
                laserEnabled = !laserEnabled;
            }

            if (adsHeld && Mathf.Abs(scrollDelta) > 0.01f)
            {
                adsFov = Mathf.Clamp(adsFov - Mathf.Sign(scrollDelta) * 2.5f, 12f, 32f);
            }

            // 우클릭 시 1인칭은 Bravo4 4배율 스코프 정조준(ADS), 3인칭은 배그(PUBG) 스타일 견착(Over-the-shoulder) 조준 전환
            float targetAds = (adsHeld && !_isReloading && !isThirdPerson) ? 1f : 0f;
            _adsBlend = Mathf.MoveTowards(_adsBlend, targetAds, Time.deltaTime * (adsTransitionSpeed * 0.45f));

            float targetTppAim = (adsHeld && !_isReloading && isThirdPerson) ? 1f : 0f;
            _tppAimBlend = Mathf.MoveTowards(_tppAimBlend, targetTppAim, Time.deltaTime * 10f);

            bool shouldHideWeaponForScope = (_adsBlend >= 0.42f) && !isThirdPerson;
            SetWeaponRenderersVisible(!shouldHideWeaponForScope);

            if (_cam != null)
            {
                if (isThirdPerson)
                {
                    _cam.fieldOfView = Mathf.Lerp(hipFov, 48f, Mathf.SmoothStep(0f, 1f, _tppAimBlend));
                }
                else
                {
                    float zoomCurve = Mathf.SmoothStep(0f, 1f, _adsBlend);
                    _cam.fieldOfView = Mathf.Lerp(hipFov, adsFov, zoomCurve);
                }
            }

            // R 키 재장전 (30발 미만일 때 작동)
            if (reloadPressed && !_isReloading && currentAmmo < magazineSize)
            {
                StartReload();
                return;
            }

            // 탄창이 0발일 때 사격 시도 시 철컥거림 피드백
            if (currentAmmo <= 0 && !_isReloading)
            {
                if (shootPressedThisFrame && Time.time - _lastEmptyClickTime > 0.25f)
                {
                    _lastEmptyClickTime = Time.time;
                    _recoilOffsetPos += new Vector3(0f, -0.003f, -0.005f);
                }
                return;
            }

            // 마우스 좌클릭 사격
            if (shootHeld && !GameOpeningMenu.IsInputCooldownActive && !_isReloading && currentAmmo > 0 && Time.time >= _nextFireTime)
            {
                // 질주 중 사격 시 즉시 사격 자세로 복귀
                _sprintBlend = 0f;
                _nextFireTime = Time.time + fireRate;
                _lastShotTime = Time.time;
                currentAmmo = Mathf.Max(0, currentAmmo - 1);
                statShotsFired++;

                float recoilScale = Mathf.Lerp(1f, 0.35f, _adsBlend);
                _recoilOffsetPos += new Vector3(
                    Random.Range(-0.003f, 0.003f) * recoilScale,
                    Random.Range(0.004f, 0.008f) * recoilScale,
                    -0.028f * recoilScale);
                _recoilOffsetEuler += new Vector3(
                    -Random.Range(2.0f, 3.2f) * recoilScale,
                    Random.Range(-0.7f, 0.7f) * recoilScale,
                    Random.Range(-1.0f, 1.0f) * recoilScale);

                if (_adsBlend >= 0.42f)
                {
                    _cameraPitch = Mathf.Clamp(_cameraPitch - Random.Range(0.28f, 0.48f), -maxLookAngle, maxLookAngle);
                }

                PlayShootAnimation(weaponAnimator);
                if (kinemationComponent != null) kinemationComponent.TriggerAnimatorShoot();
                FireWeaponRaycast();
            }
        }

        private void StartReload()
        {
            _isReloading = true;
            _ammoRefilledThisReload = false;
            _reloadStartTime = Time.time;
            _reloadEndTime = Time.time + reloadDuration;
            PlayReloadAnimation(weaponAnimator);
            if (kinemationComponent != null) kinemationComponent.TriggerAnimatorReload();
        }

        private void SetWeaponRenderersVisible(bool visible)
        {
            if (_weaponRenderersHiddenForScope == !visible) return;
            _weaponRenderersHiddenForScope = !visible;

            if (fpsWeaponObject != null)
            {
                if (_weaponRenderers == null || _weaponRenderers.Length == 0)
                {
                    _weaponRenderers = fpsWeaponObject.GetComponentsInChildren<Renderer>(true);
                }

                for (int i = 0; i < _weaponRenderers.Length; i++)
                {
                    if (_weaponRenderers[i] != null && _weaponRenderers[i] != _laserLine)
                    {
                        _weaponRenderers[i].enabled = visible;
                    }
                }
            }

            // 스코프 확대 뷰에서는 캐릭터 손/팔 메쉬도 시야를 가리지 않도록 함께 토글
            if (characterModel != null && !hideModelInFPP)
            {
                if (_characterRenderers == null || _characterRenderers.Length == 0)
                {
                    _characterRenderers = characterModel.GetComponentsInChildren<Renderer>(true);
                }
                for (int i = 0; i < _characterRenderers.Length; i++)
                {
                    if (_characterRenderers[i] != null)
                    {
                        _characterRenderers[i].enabled = visible || isThirdPerson;
                    }
                }
            }
        }

        /// <summary>
        /// Kinemation AnimToolkitLib.Glerp 기반으로 상황별(Idle, Walk, Sprint, Crouch, Jump/Land, Lean, Reload, Shoot, ADS)
        /// 총기 및 4종 부착물 애니메이션을 구동합니다.
        /// </summary>
        private void UpdateWeaponAndAttachmentAnimations()
        {
            if (fpsWeaponObject == null) return;

            if (scopePointTransform == null || magazinePointTransform == null)
            {
                SetupWeaponReferences();
            }

            // 1. 부착물 포인트 좌표를 joint_SCARL_00 움직임과 동기화
            Vector3 rootBonePos = rootBoneTransform != null ? rootBoneTransform.localPosition : Vector3.zero;
            Quaternion rootBoneRot = rootBoneTransform != null ? rootBoneTransform.localRotation : Quaternion.identity;

            if (scopePointTransform != null)
            {
                scopePointTransform.localPosition = rootBonePos + rootBoneRot * ScopeMountPos;
                scopePointTransform.localRotation = rootBoneRot;
            }
            if (magazinePointTransform != null)
            {
                magazinePointTransform.localPosition = rootBonePos + rootBoneRot * MagMountPos;
                magazinePointTransform.localRotation = rootBoneRot;
            }
            if (gripPointTransform != null)
            {
                gripPointTransform.localPosition = rootBonePos + rootBoneRot * GripMountPos;
                gripPointTransform.localRotation = rootBoneRot;
            }
            if (laserPointMountTransform != null)
            {
                laserPointMountTransform.localPosition = rootBonePos + rootBoneRot * LaserMountPos;
                laserPointMountTransform.localRotation = rootBoneRot * LaserMountRot;
            }

            // 2. Kinemation AnimToolkitLib.Glerp 기반 상황별 전환 가중치 계산
            bool isMovingHoriz = new Vector2(_cc.velocity.x, _cc.velocity.z).sqrMagnitude > 0.04f && _cc.isGrounded;
            bool isSprinting = isMovingHoriz && _isRunningInput && !_isCrouching && !_isReloading && _adsBlend < 0.2f;

            _sprintBlend = AnimToolkitLib.Glerp(_sprintBlend, isSprinting ? 1f : 0f, 9f);
            _crouchWeaponBlend = AnimToolkitLib.Glerp(_crouchWeaponBlend, (_isCrouching && _adsBlend < 0.5f) ? 1f : 0f, 10f);
            float targetAirOffset = !_cc.isGrounded ? Mathf.Clamp(_verticalVelocity * -0.004f, -0.025f, 0.025f) : 0f;
            _airWeaponOffset = AnimToolkitLib.Glerp(_airWeaponOffset, targetAirOffset, 10f);
            _landWeaponImpulse = AnimToolkitLib.Glerp(_landWeaponImpulse, 0f, 11f);

            _recoilOffsetPos = AnimToolkitLib.Glerp(_recoilOffsetPos, Vector3.zero, 18f);
            _recoilOffsetEuler = AnimToolkitLib.Glerp(_recoilOffsetEuler, Vector3.zero, 16f);

            // 3. 상황별(Idle 호흡 / Walk 보행 / Sprint 전술 질주 / Crouch 캔티드 / Jump & Land) 총기 모션 계산
            float swayTime = Time.time * 2.0f;
            float swayScale = Mathf.Lerp(1f, 0.15f, _adsBlend);
            Vector3 idleSwayPos = new Vector3(
                Mathf.Sin(swayTime) * 0.002f * swayScale,
                Mathf.Cos(swayTime * 2f) * 0.002f * swayScale,
                0f);
            Vector3 idleSwayEuler = new Vector3(
                Mathf.Cos(swayTime * 2f) * 0.35f * swayScale,
                Mathf.Sin(swayTime) * 0.45f * swayScale,
                -_currentLean * 8f * (1f - _adsBlend * 0.7f));

            // 보행 및 전술 질주(Tactical Sprint) 총기 스윙
            Vector3 locomotionWeaponPos = Vector3.zero;
            Vector3 locomotionWeaponEuler = Vector3.zero;
            if (isMovingHoriz)
            {
                float walkPhase = _bobTimer * Mathf.PI * 2f;
                float moveFactor = (1f - _adsBlend * 0.8f);
                locomotionWeaponPos = new Vector3(
                    Mathf.Cos(walkPhase) * 0.008f * moveFactor,
                    Mathf.Abs(Mathf.Sin(walkPhase)) * -0.009f * moveFactor,
                    0f);
                locomotionWeaponEuler = new Vector3(
                    Mathf.Sin(walkPhase * 2f) * 1.1f * moveFactor,
                    Mathf.Cos(walkPhase) * 1.4f * moveFactor,
                    Mathf.Cos(walkPhase) * -1.2f * moveFactor);
            }

            // Left Shift 질주 시 Kinemation 택티컬 스프린트(가슴 앞으로 총기 기울이기) 자세
            float sprintWave = Mathf.Sin(Time.time * 11f) * _sprintBlend;
            Vector3 sprintPosOffset = new Vector3(-0.065f, -0.045f + Mathf.Abs(sprintWave) * 0.015f, -0.035f) * _sprintBlend;
            Vector3 sprintEulerOffset = new Vector3(12f + sprintWave * 2.5f, -30f + sprintWave * 3f, 20f) * _sprintBlend;

            // Left Ctrl 앉기 시 CQB 캔티드(Canted) 사격 자세 및 점프/착지 오프셋
            Vector3 crouchPosOffset = new Vector3(-0.016f, -0.010f, -0.01f) * _crouchWeaponBlend;
            Vector3 crouchEulerOffset = new Vector3(0f, 0f, 11f) * _crouchWeaponBlend;
            Vector3 jumpLandPosOffset = new Vector3(0f, _airWeaponOffset - _landWeaponImpulse * 0.032f, 0f);
            Vector3 jumpLandEulerOffset = new Vector3(_landWeaponImpulse * 7f - _airWeaponOffset * 90f, 0f, 0f);

            // 4. 재장전(SCARL_Reload) 중 탄창(MAG_ARSMG_2) 탈착/장착 및 총기 틸트 애니메이션
            Vector3 reloadGunPos = Vector3.zero;
            Vector3 reloadGunEuler = Vector3.zero;
            Vector3 magAnimPos = Vector3.zero;
            Quaternion magAnimRot = Quaternion.identity;

            if (_isReloading)
            {
                float normTime = Mathf.Clamp01((Time.time - _reloadStartTime) / reloadDuration);

                if (normTime < 0.22f)
                {
                    float t = Mathf.SmoothStep(0f, 1f, normTime / 0.22f);
                    reloadGunPos = Vector3.Lerp(Vector3.zero, new Vector3(-0.025f, 0.015f, -0.02f), t);
                    reloadGunEuler = Vector3.Lerp(Vector3.zero, new Vector3(-8f, -6f, 18f), t);

                    magAnimPos = Vector3.Lerp(Vector3.zero, new Vector3(0f, -0.26f, -0.035f), t);
                    magAnimRot = Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(26f, 0f, 8f), t);
                }
                else if (normTime < 0.50f)
                {
                    float t = Mathf.SmoothStep(0f, 1f, (normTime - 0.22f) / 0.28f);
                    reloadGunPos = Vector3.Lerp(new Vector3(-0.025f, 0.015f, -0.02f), new Vector3(-0.015f, 0.025f, -0.01f), t);
                    reloadGunEuler = Vector3.Lerp(new Vector3(-8f, -6f, 18f), new Vector3(-4f, -3f, 12f), t);

                    magAnimPos = Vector3.Lerp(new Vector3(0f, -0.26f, -0.035f), Vector3.zero, t);
                    magAnimRot = Quaternion.Slerp(Quaternion.Euler(26f, 0f, 8f), Quaternion.identity, t);
                }
                else if (normTime < 0.58f)
                {
                    float tap = Mathf.Sin(((normTime - 0.50f) / 0.08f) * Mathf.PI);
                    reloadGunPos = new Vector3(-0.015f, 0.025f + tap * 0.018f, -0.01f);
                    reloadGunEuler = new Vector3(-4f - tap * 4f, -3f, 12f);
                }
                else
                {
                    float t = Mathf.SmoothStep(0f, 1f, (normTime - 0.58f) / 0.42f);
                    float boltTilt = Mathf.Sin(t * Mathf.PI);
                    reloadGunPos = Vector3.Lerp(new Vector3(-0.015f, 0.025f, -0.01f), Vector3.zero, t)
                                   + new Vector3(0f, 0f, -boltTilt * 0.025f);
                    reloadGunEuler = Vector3.Lerp(new Vector3(-4f, -3f, 12f), Vector3.zero, t)
                                     + new Vector3(-boltTilt * 6f, boltTilt * 5f, -boltTilt * 14f);
                }
            }

            if (magazineAttachment != null)
            {
                magazineAttachment.localPosition = magAnimPos;
                magazineAttachment.localRotation = magAnimRot;
            }

            // 5. 사격 직후 조준경(Scope)/노리쇠(joint_SCARL_01) 왕복 및 공이치기 후퇴고정(탄창 0발 시) 표현
            float shotElapsed = Time.time - _lastShotTime;
            if (shotElapsed >= 0f && shotElapsed < 0.11f)
            {
                float pulse = Mathf.Sin((shotElapsed / 0.11f) * Mathf.PI);
                if (boltBoneTransform != null)
                {
                    boltBoneTransform.localPosition = new Vector3(0f, 0.09841564f, Mathf.Lerp(0.21411839f, 0.0886f, pulse));
                }
                if (scopeAttachment != null)
                {
                    scopeAttachment.localPosition = new Vector3(0f, 0f, -pulse * 0.004f);
                }
            }
            else
            {
                if (boltBoneTransform != null && !_isReloading)
                {
                    float targetBoltZ = (currentAmmo <= 0) ? 0.095f : 0.21411839f;
                    boltBoneTransform.localPosition = new Vector3(0f, 0.09841564f, targetBoltZ);
                }
                if (scopeAttachment != null)
                {
                    scopeAttachment.localPosition = Vector3.zero;
                }
            }

            // 6. 최종 총기 위치/회전 합성 (1인칭 카메라 기준 vs 3인칭 배그 스타일 캐릭터 어깨/양손 기준)
            Quaternion animRotOffset = Quaternion.Euler(
                idleSwayEuler
                + locomotionWeaponEuler
                + sprintEulerOffset
                + crouchEulerOffset
                + jumpLandEulerOffset
                + _recoilOffsetEuler
                + reloadGunEuler);

            Vector3 animPosOffset = idleSwayPos
                + locomotionWeaponPos
                + sprintPosOffset
                + crouchPosOffset
                + jumpLandPosOffset
                + _recoilOffsetPos
                + reloadGunPos;

            if (isThirdPerson)
            {
                // 3인칭(V키)에서는 총기가 카메라 뒤쪽에 떠 있지 않고 캐릭터의 우측 가슴/어깨 앞(양손 위치)에 정확히 들려 있도록 배치
                float crouchDrop = _isCrouching ? 0.34f : 0f;
                Quaternion aimWorldRot = Quaternion.Euler(_cameraPitch, transform.eulerAngles.y, -_currentLean * maxLeanAngle);
                Vector3 chestPivotWorld = transform.TransformPoint(new Vector3(_currentLean * 0.14f, 1.32f - crouchDrop, 0.04f));

                fpsWeaponObject.transform.position = chestPivotWorld
                    + aimWorldRot * (new Vector3(0.16f, -0.04f, 0.24f) + animPosOffset);
                fpsWeaponObject.transform.rotation = aimWorldRot * animRotOffset;
            }
            else
            {
                Vector3 baseWeaponPos = Vector3.Lerp(hipWeaponLocalPos, adsWeaponLocalPos, _adsBlend);
                fpsWeaponObject.transform.localPosition = baseWeaponPos + animPosOffset;
                fpsWeaponObject.transform.localRotation = animRotOffset;
            }
        }

        private void UpdateLaserSightBeam()
        {
            if (_laserLine == null) return;

            bool showLaser = laserEnabled && !_isReloading && _adsBlend < 0.42f && !isDead && !GameOpeningMenu.IsMenuOpen;
            _laserLine.enabled = showLaser;
            if (!showLaser || _laserEmitterPoint == null)
            {
                if (_laserDot != null && _laserDot.activeSelf) _laserDot.SetActive(false);
                return;
            }

            // 1. 화면 중앙 크로스헤어(카메라 정면)가 조준 중인 정확한 월드 좌표 계산
            const float maxLaserDist = 80f;
            Vector3 aimOrigin = cameraTransform != null ? cameraTransform.position : _laserEmitterPoint.position;
            Vector3 aimDir = cameraTransform != null ? cameraTransform.forward : transform.forward;
            Vector3 targetPoint = aimOrigin + aimDir * maxLaserDist;
            bool hitSurface = false;

            RaycastHit[] camHits = Physics.RaycastAll(aimOrigin, aimDir, maxLaserDist, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(camHits, (a, b) => a.distance.CompareTo(b.distance));
            for (int i = 0; i < camHits.Length; i++)
            {
                Collider col = camHits[i].collider;
                if (col == null || col.transform.IsChildOf(transform)) continue;
                targetPoint = camHits[i].point;
                hitSurface = true;
                break;
            }

            // 2. 총기 레이저 모듈에서 크로스헤어 조준점으로 수렴하도록 빔 방향 정렬 (중간 장애물도 체크)
            Vector3 startPos = _laserEmitterPoint.position;
            Vector3 toTarget = targetPoint - startPos;
            float distToTarget = toTarget.magnitude;
            Vector3 endPos = targetPoint;

            if (distToTarget > 0.05f)
            {
                RaycastHit[] beamHits = Physics.RaycastAll(startPos, toTarget / distToTarget, distToTarget - 0.02f, ~0, QueryTriggerInteraction.Ignore);
                System.Array.Sort(beamHits, (a, b) => a.distance.CompareTo(b.distance));
                for (int i = 0; i < beamHits.Length; i++)
                {
                    Collider col = beamHits[i].collider;
                    if (col == null || col.transform.IsChildOf(transform)) continue;
                    endPos = beamHits[i].point;
                    hitSurface = true;
                    break;
                }
            }

            _laserLine.SetPosition(0, startPos);
            _laserLine.SetPosition(1, endPos);

            if (_laserDot != null)
            {
                _laserDot.SetActive(hitSurface);
                if (hitSurface)
                {
                    _laserDot.transform.position = endPos - aimDir * 0.015f;
                    float dotSize = Mathf.Clamp(Vector3.Distance(aimOrigin, endPos) * 0.0028f, 0.014f, 0.055f);
                    _laserDot.transform.localScale = Vector3.one * dotSize;
                }
            }
        }

        private void PlayShootAnimation(Animator anim)
        {
            if (anim == null || !anim.gameObject.activeInHierarchy) return;
            anim.SetBool("Reload", false);
            anim.SetTrigger("Gun_Shoot");
            anim.Play("Shot", 0, 0f);
        }

        private void PlayReloadAnimation(Animator anim)
        {
            if (anim == null || !anim.gameObject.activeInHierarchy) return;
            anim.SetBool("Reload", false);
            anim.SetBool("Reload", true);
            anim.Play("Reload", 0, 0f);
        }

        private void FireWeaponRaycast()
        {
            if (cameraTransform == null) return;

            Ray ray = new Ray(cameraTransform.position, cameraTransform.forward);
            RaycastHit[] hits = Physics.RaycastAll(ray, shootRange);
            if (hits == null || hits.Length == 0) return;

            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null) continue;

                if (col.transform.IsChildOf(transform)) continue;

                HitZone zone = col.GetComponent<HitZone>();
                if (zone != null && zone.Owner != null)
                {
                    statHits++;
                    if (zone.IsHead) statHeadshots++;
                    zone.Owner.TakeHit(zone.IsHead, cameraTransform.forward);
                    break;
                }

                TargetDummy dummy = col.GetComponentInParent<TargetDummy>();
                if (dummy != null)
                {
                    statHits++;
                    dummy.TakeHit(false, cameraTransform.forward);
                    break;
                }

                if (!col.isTrigger)
                {
                    break;
                }
            }
        }

        private void HandleViewToggle()
        {
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null && Keyboard.current.vKey.wasPressedThisFrame)
            {
                isThirdPerson = !isThirdPerson;
            }
#else
            if (Input.GetKeyDown(viewToggleKey))
            {
                isThirdPerson = !isThirdPerson;
            }
#endif
        }

        private void HandleCrouchAndLean()
        {
            float targetLean = 0f;
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
            {
                _isCrouching = Keyboard.current.leftCtrlKey.isPressed || Keyboard.current.cKey.isPressed;
                if (Keyboard.current.qKey.isPressed) targetLean -= 1f;
                if (Keyboard.current.eKey.isPressed) targetLean += 1f;
            }
#else
            if (Input.GetKeyDown(crouchKey)) _isCrouching = true;
            if (Input.GetKeyUp(crouchKey)) _isCrouching = false;
            if (Input.GetKey(KeyCode.Q)) targetLean -= 1f;
            if (Input.GetKey(KeyCode.E)) targetLean += 1f;
#endif
            _currentLean = Mathf.Lerp(_currentLean, targetLean, Time.deltaTime * leanTransitionSpeed);

            float targetHeight = _isCrouching ? crouchHeight : _defaultHeight;
            _cc.height = Mathf.Lerp(_cc.height, targetHeight, Time.deltaTime * crouchTransitionSpeed);
            _cc.center = new Vector3(0f, _cc.height / 2f, 0f);

            _cameraLocalOrigin.y = _cc.height - 0.2f;

            if (characterModel != null && characterModel.name == "Character_Placeholder")
            {
                characterModel.transform.localScale = new Vector3(0.4f, _cc.height, 0.2f);
                characterModel.transform.localPosition = new Vector3(0f, _cc.height / 2f, 0f);
            }
        }

        private void HandleCursorLock()
        {
#if ENABLE_INPUT_SYSTEM
            if (GameOpeningMenu.Instance == null && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }

            if (Cursor.lockState != CursorLockMode.Locked && Mouse.current != null &&
                (Mouse.current.leftButton.wasPressedThisFrame || Mouse.current.rightButton.wasPressedThisFrame))
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
#else
            if (GameOpeningMenu.Instance == null && Input.GetKeyDown(KeyCode.Escape))
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }

            if (Cursor.lockState != CursorLockMode.Locked && (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1)))
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
#endif
        }

        private void HandleMouseLook()
        {
            if (Cursor.lockState != CursorLockMode.Locked) return;

            float mouseX = 0f;
            float mouseY = 0f;
            float fovRatio = (_cam != null && hipFov > 1f) ? (_cam.fieldOfView / hipFov) : 1f;
            float sensMultiplier = Mathf.Lerp(1f, Mathf.Clamp(fovRatio * 1.15f, 0.22f, 0.65f), _adsBlend);

#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null)
            {
                Vector2 delta = Mouse.current.delta.ReadValue() * 0.08f;
                mouseX = delta.x * mouseSensitivity * sensMultiplier;
                mouseY = delta.y * mouseSensitivity * sensMultiplier * (invertMouseY ? 1f : -1f);
            }
#else
            mouseX = Input.GetAxis("Mouse X") * mouseSensitivity * sensMultiplier;
            mouseY = Input.GetAxis("Mouse Y") * mouseSensitivity * sensMultiplier * (invertMouseY ? 1f : -1f);
#endif

            transform.Rotate(Vector3.up, mouseX);
            _cameraPitch = Mathf.Clamp(_cameraPitch + mouseY, -maxLookAngle, maxLookAngle);

            if (cameraTransform != null)
            {
                float leanRoll = -_currentLean * maxLeanAngle;
                cameraTransform.localEulerAngles = new Vector3(_cameraPitch, 0f, leanRoll);
            }
        }

        private void HandleMovement()
        {
            bool isGrounded = _cc.isGrounded;

            // 공중에서 바닥 착지 순간 감지 -> 착지 충격 애니메이션 트리거
            if (!_wasGrounded && isGrounded && _verticalVelocity < -3.5f)
            {
                _landWeaponImpulse = Mathf.Clamp01(Mathf.Abs(_verticalVelocity) / 12f);
            }
            _wasGrounded = isGrounded;

            if (isGrounded && _verticalVelocity < 0f) _verticalVelocity = -2f;

            float h = 0f;
            float v = 0f;
            bool isRunning = false;
            bool jumpPressed = false;

#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
            {
                if (Keyboard.current.aKey.isPressed || Keyboard.current.leftArrowKey.isPressed) h -= 1f;
                if (Keyboard.current.dKey.isPressed || Keyboard.current.rightArrowKey.isPressed) h += 1f;
                if (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed) v -= 1f;
                if (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed) v += 1f;
                isRunning = Keyboard.current.leftShiftKey.isPressed;
                jumpPressed = Keyboard.current.spaceKey.wasPressedThisFrame;
            }
#else
            h = Input.GetAxisRaw("Horizontal");
            v = Input.GetAxisRaw("Vertical");
            isRunning = Input.GetKey(KeyCode.LeftShift);
            jumpPressed = Input.GetButtonDown("Jump");
#endif
            _moveInput = new Vector2(h, v);
            _isRunningInput = isRunning;

            float speed = walkSpeed;
            if (_isCrouching) speed = crouchSpeed;
            else if (isRunning && _adsBlend < 0.3f && Mathf.Abs(_currentLean) < 0.2f) speed = runSpeed;
            else if (_adsBlend >= 0.42f || Mathf.Abs(_currentLean) >= 0.2f) speed = walkSpeed * 0.65f;

            Vector3 move = transform.right * h + transform.forward * v;
            if (move.magnitude > 1f) move.Normalize();
            move *= speed;

            // [Space 점프] CharacterController.isGrounded가 계단/경사/바닥 이음새에서 순간적으로 false가 되어
            // 점프가 씹히는 문제를 막기 위해 코요테 타임(지면 이탈 직후 유예) + 점프 입력 버퍼를 적용
            if (IsGroundedRobust(isGrounded)) _lastGroundedTime = Time.time;
            if (jumpPressed) _lastJumpPressedTime = Time.time;

            bool groundedRecently = Time.time - _lastGroundedTime <= 0.15f;
            bool jumpBuffered = Time.time - _lastJumpPressedTime <= 0.15f;

            if (canJump && jumpBuffered && groundedRecently && _verticalVelocity <= 0.5f)
            {
                // 앉은 상태에서 Space를 누르면 그대로 일어서며 점프
                _verticalVelocity = Mathf.Sqrt(-2f * gravity * Mathf.Max(0.2f, jumpHeight));
                _lastJumpPressedTime = -10f;
                _lastGroundedTime = -10f;
            }

            _verticalVelocity += gravity * Time.deltaTime;
            move.y = _verticalVelocity;

            _cc.Move(move * Time.deltaTime);

            // 점프 중 천장에 머리가 닿으면 상승 속도 제거
            if ((_cc.collisionFlags & CollisionFlags.Above) != 0 && _verticalVelocity > 0f)
            {
                _verticalVelocity = 0f;
            }
        }

        private float _lastGroundedTime = -10f;
        private float _lastJumpPressedTime = -10f;

        /// <summary>
        /// CharacterController.isGrounded에 더해 발밑 짧은 SphereCast로 지면 접촉을 보조 판정합니다.
        /// </summary>
        private bool IsGroundedRobust(bool ccGrounded)
        {
            if (ccGrounded) return true;
            if (_verticalVelocity > 0.5f) return false;

            float radius = Mathf.Max(0.05f, _cc.radius * 0.9f);
            Vector3 origin = transform.position + Vector3.up * (radius + 0.05f);
            RaycastHit[] hits = Physics.SphereCastAll(origin, radius, Vector3.down, 0.18f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].collider != null && !hits[i].collider.transform.IsChildOf(transform))
                {
                    return true;
                }
            }
            return false;
        }

        private void UpdateCameraView()
        {
            if (cameraTransform == null) return;

            if (characterModel != null && hideModelInFPP)
            {
                characterModel.SetActive(isThirdPerson);
            }

            if (isThirdPerson)
            {
                // 배그(PUBG) 스타일 우측 어깨 너머(Over-the-shoulder) 3인칭 뷰 + Q/E 좌우 숄더 피킹 + 우클릭 견착 줌 + 벽면 충돌 방지
                float shoulderX = (_currentLean < -0.15f) ? -Mathf.Abs(tppOffset.x) : Mathf.Abs(tppOffset.x);
                shoulderX += _currentLean * 0.25f;

                float crouchDrop = _isCrouching ? 0.38f : 0f;
                Vector3 baseTpp = new Vector3(shoulderX, tppOffset.y - crouchDrop, tppOffset.z);
                Vector3 zoomTpp = new Vector3(shoulderX * 0.82f, tppOffset.y - crouchDrop - 0.06f, -1.25f);
                Vector3 desiredLocal = Vector3.Lerp(baseTpp, zoomTpp, _tppAimBlend);

                // 실내 벽이나 문틀에 3인칭 카메라가 파묻히지 않도록 캐릭터 상체에서 카메라 방향으로 SphereCast 충돌 검사
                Vector3 pivotLocal = new Vector3(0f, (_cc.height * 0.82f), 0f);
                Vector3 pivotWorld = transform.TransformPoint(pivotLocal);
                Quaternion camOrbitRot = Quaternion.Euler(_cameraPitch, transform.eulerAngles.y, 0f);
                Vector3 desiredOffsetWorld = camOrbitRot * new Vector3(desiredLocal.x, 0.12f, desiredLocal.z);
                float maxDist = desiredOffsetWorld.magnitude;

                Vector3 finalWorldPos = pivotWorld + desiredOffsetWorld;
                if (maxDist > 0.05f)
                {
                    RaycastHit[] hits = Physics.SphereCastAll(pivotWorld, 0.18f, desiredOffsetWorld.normalized, maxDist);
                    float closestDist = maxDist;
                    for (int i = 0; i < hits.Length; i++)
                    {
                        Collider col = hits[i].collider;
                        if (col == null || col.isTrigger || col.transform.IsChildOf(transform)) continue;
                        if (hits[i].distance < closestDist)
                        {
                            closestDist = hits[i].distance;
                        }
                    }
                    finalWorldPos = pivotWorld + desiredOffsetWorld.normalized * Mathf.Max(0.35f, closestDist - 0.08f);
                }

                Vector3 targetLocal = transform.InverseTransformPoint(finalWorldPos);
                cameraTransform.localPosition = Vector3.Lerp(cameraTransform.localPosition, targetLocal, Time.deltaTime * 14f);
            }
            else
            {
                Vector3 targetCamLocal = _cameraLocalOrigin + new Vector3(_currentLean * maxLeanOffset, -Mathf.Abs(_currentLean) * 0.04f, 0f);
                if (headBobEnabled) HandleHeadBob(targetCamLocal);
                else cameraTransform.localPosition = Vector3.Lerp(cameraTransform.localPosition, targetCamLocal, Time.deltaTime * crouchTransitionSpeed);
            }
        }

        private void HandleHeadBob(Vector3 baseLocalPos)
        {
            bool isMoving = _cc.velocity.magnitude > 0.2f && _cc.isGrounded;

            if (isMoving)
            {
                float freqMult = (_isRunningInput && !_isCrouching) ? 1.45f : 1f;
                _bobTimer += Time.deltaTime * bobFrequency * freqMult;
                float bobScale = Mathf.Lerp(1f, 0.15f, _adsBlend);
                float bobOffset = Mathf.Sin(_bobTimer * Mathf.PI * 2f) * bobAmplitude * bobScale;
                cameraTransform.localPosition = baseLocalPos + Vector3.up * bobOffset;
            }
            else
            {
                _bobTimer = 0f;
                cameraTransform.localPosition = Vector3.Lerp(cameraTransform.localPosition, baseLocalPos, Time.deltaTime * 8f);
            }
        }

        private static void EnsureScopeOverlayTexture()
        {
            if (_scopeOverlayTex != null) return;

            const int size = 512;
            _scopeOverlayTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            _scopeOverlayTex.wrapMode = TextureWrapMode.Clamp;
            _scopeOverlayTex.filterMode = FilterMode.Bilinear;

            Color[] pixels = new Color[size * size];
            float center = (size - 1) * 0.5f;
            float maxR = center;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - center) / maxR;
                    float dy = (y - center) / maxR;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);

                    Color c;
                    if (r < 0.78f)
                    {
                        float edgeTint = Mathf.SmoothStep(0.62f, 0.78f, r);
                        c = new Color(0.05f, 0.18f, 0.22f, edgeTint * 0.16f);
                    }
                    else if (r < 0.85f)
                    {
                        float ringT = (r - 0.78f) / 0.07f;
                        float shade = Mathf.Lerp(0.08f, 0.02f, ringT);
                        c = new Color(shade, shade, shade + 0.01f, Mathf.SmoothStep(0.16f, 0.98f, ringT));
                    }
                    else
                    {
                        c = new Color(0.01f, 0.01f, 0.015f, 0.96f);
                    }

                    pixels[y * size + x] = c;
                }
            }

            _scopeOverlayTex.SetPixels(pixels);
            _scopeOverlayTex.Apply();
        }

        private void OnGUI()
        {
            if (GameOpeningMenu.IsMenuOpen || Cursor.lockState != CursorLockMode.Locked) return;

            float sw = Screen.width;
            float sh = Screen.height;
            float cx = sw * 0.5f;
            float cy = sh * 0.5f;

            if (showCrosshair)
            {
                if (_adsBlend >= 0.42f && !isThirdPerson)
                {
                    EnsureScopeOverlayTexture();

                    float alpha = Mathf.Clamp01((_adsBlend - 0.40f) / 0.25f);
                    float scopeDiameter = Mathf.Min(sw, sh) * 0.92f;
                    float halfD = scopeDiameter * 0.5f;
                    Rect scopeRect = new Rect(cx - halfD, cy - halfD, scopeDiameter, scopeDiameter);

                    GUI.color = new Color(0.01f, 0.01f, 0.015f, 0.96f * alpha);
                    if (scopeRect.xMin > 0f)
                        GUI.DrawTexture(new Rect(0f, 0f, scopeRect.xMin, sh), Texture2D.whiteTexture);
                    if (scopeRect.xMax < sw)
                        GUI.DrawTexture(new Rect(scopeRect.xMax, 0f, sw - scopeRect.xMax, sh), Texture2D.whiteTexture);
                    if (scopeRect.yMin > 0f)
                        GUI.DrawTexture(new Rect(scopeRect.xMin, 0f, scopeRect.width, scopeRect.yMin), Texture2D.whiteTexture);
                    if (scopeRect.yMax < sh)
                        GUI.DrawTexture(new Rect(scopeRect.xMin, scopeRect.yMax, scopeRect.width, sh - scopeRect.yMax), Texture2D.whiteTexture);

                    GUI.color = new Color(1f, 1f, 1f, alpha);
                    GUI.DrawTexture(scopeRect, _scopeOverlayTex);

                    float lensRadius = halfD * 0.78f;
                    float gap = 14f;

                    GUI.color = new Color(0.05f, 0.05f, 0.05f, 0.88f * alpha);
                    GUI.DrawTexture(new Rect(cx - lensRadius, cy - 0.75f, lensRadius - gap, 1.5f), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(cx + gap, cy - 0.75f, lensRadius - gap, 1.5f), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(cx - 0.75f, cy + gap, 1.5f, lensRadius - gap), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(cx - 0.5f, cy - lensRadius * 0.65f, 1f, lensRadius * 0.65f - gap), Texture2D.whiteTexture);

                    for (int i = 1; i <= 4; i++)
                    {
                        float tickY = cy + gap + i * (lensRadius * 0.14f);
                        float tickHalfW = Mathf.Max(3f, 10f - i * 1.5f);
                        GUI.DrawTexture(new Rect(cx - tickHalfW, tickY - 0.75f, tickHalfW * 2f, 1.5f), Texture2D.whiteTexture);

                        float sideTickX = cx + gap + i * (lensRadius * 0.14f);
                        GUI.DrawTexture(new Rect(sideTickX - 0.5f, cy - 4f, 1f, 8f), Texture2D.whiteTexture);
                        float leftTickX = cx - gap - i * (lensRadius * 0.14f);
                        GUI.DrawTexture(new Rect(leftTickX - 0.5f, cy - 4f, 1f, 8f), Texture2D.whiteTexture);
                    }

                    GUI.color = new Color(1f, 0.12f, 0.12f, 0.98f * alpha);
                    GUI.DrawTexture(new Rect(cx - 2.5f, cy - 2.5f, 5f, 5f), Texture2D.whiteTexture);
                    GUI.color = new Color(1f, 0.35f, 0.25f, 0.45f * alpha);
                    GUI.DrawTexture(new Rect(cx - 5f, cy - 5f, 10f, 10f), Texture2D.whiteTexture);

                    float mag = hipFov / Mathf.Max(10f, adsFov);
                    GUI.color = new Color(0.3f, 0.95f, 0.55f, 0.85f * alpha);
                    GUI.Label(new Rect(cx + lensRadius * 0.32f, cy + lensRadius * 0.45f, 140f, 26f), $"BRAVO4  {mag:F1}x");
                }
                else
                {
                    float moveSpread = new Vector2(_cc.velocity.x, _cc.velocity.z).magnitude * 0.9f + (_recoilOffsetPos.magnitude * 180f);
                    TacticalUiSkin.DrawMinimalCrosshair(cx, cy, moveSpread, 1f - _adsBlend);
                }
            }

            DrawPlayerHealthBarHud(sw, sh, cx, cy);
            DrawTacticalAmmoHud(sw, sh, cx, cy);
            GUI.color = Color.white;
        }

        private void DrawPlayerHealthBarHud(float sw, float sh, float cx, float cy)
        {
            // 1. 피격 시 부드러운 방사형 붉은 비네트 효과
            float dmgElapsed = Time.time - _lastDamageTime;
            if (dmgElapsed >= 0f && dmgElapsed < 0.45f)
            {
                float flashAlpha = (1f - (dmgElapsed / 0.45f)) * 0.50f;
                TacticalUiSkin.DrawVignette(sw, sh, new Color(0.85f, 0.08f, 0.08f, flashAlpha));
            }

            // 저체력(1~2칸) 상시 은은한 위험 비네트
            if (!isDead && currentHealth <= 2)
            {
                float pulse = 0.16f + Mathf.Sin(Time.time * 4.5f) * 0.06f;
                TacticalUiSkin.DrawVignette(sw, sh, new Color(0.75f, 0.06f, 0.06f, pulse));
            }

            // 1-B. 피격 방향 인디케이터 (화면 중앙 크로스헤어 주변에 공격자 방향 실시간 추적 표시)
            if (!isDead && _damageIndicators.Count > 0)
            {
                float arcDiameter = Mathf.Clamp(Mathf.Min(sw, sh) * 0.28f, 160f, 260f);
                Vector3 fwd = new Vector3(transform.forward.x, 0f, transform.forward.z);
                Vector3 right = new Vector3(transform.right.x, 0f, transform.right.z);
                if (fwd.sqrMagnitude > 0.001f) fwd.Normalize();
                if (right.sqrMagnitude > 0.001f) right.Normalize();

                for (int i = _damageIndicators.Count - 1; i >= 0; i--)
                {
                    DamageIndicator ind = _damageIndicators[i];
                    float age = Time.time - ind.hitTime;
                    if (age >= ind.duration)
                    {
                        _damageIndicators.RemoveAt(i);
                        continue;
                    }

                    Vector3 toAttacker = ind.attackerWorldPos - transform.position;
                    Vector3 flatToAttacker = new Vector3(toAttacker.x, 0f, toAttacker.z);
                    if (flatToAttacker.sqrMagnitude < 0.001f) continue;
                    flatToAttacker.Normalize();

                    float fwdDot = Vector3.Dot(fwd, flatToAttacker);
                    float rightDot = Vector3.Dot(right, flatToAttacker);
                    float angleDeg = Mathf.Atan2(rightDot, fwdDot) * Mathf.Rad2Deg;

                    float norm = age / ind.duration;
                    float alpha = (1f - norm) * (1f - norm * 0.35f) * 0.92f;
                    // 직격 직후 살짝 커졌다가 안착하는 타격감
                    float popScale = 1f + Mathf.Clamp01(1f - age / 0.14f) * 0.10f;
                    TacticalUiSkin.DrawDamageDirectionArc(cx, cy, arcDiameter * popScale, angleDeg, alpha);
                }
            }

            // 2. 좌하단 깔끔한 다크 글래스 단일 체력바
            float targetFill = isDead ? 0f : Mathf.Clamp(currentHealth + _regenProgress, 0f, maxHealth);
            _smoothHealthFill = Mathf.MoveTowards(_smoothHealthFill, targetFill, Time.deltaTime * 10f);
            float hpRatio = Mathf.Clamp01(_smoothHealthFill / Mathf.Max(1, maxHealth));

            float barPanelW = 216f;
            float barPanelH = 48f;
            float bx = 26f;
            float by = sh - barPanelH - 24f;

            Color hpColor = TacticalUiSkin.AccentMint;
            if (currentHealth <= 2) hpColor = TacticalUiSkin.AccentCoral;
            else if (currentHealth <= 4) hpColor = TacticalUiSkin.AccentAmber;

            Color rimCol = currentHealth <= 2
                ? new Color(hpColor.r, hpColor.g, hpColor.b, 0.45f)
                : TacticalUiSkin.RimSubtle;
            TacticalUiSkin.DrawGlassPanel(new Rect(bx, by, barPanelW, barPanelH), TacticalUiSkin.GlassDark, rimCol);

            // 미니멀 메디컬 크로스 아이콘(+)
            GUI.color = hpColor;
            GUI.DrawTexture(new Rect(bx + 14f, by + 13f, 8f, 2.2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(bx + 16.9f, by + 10.1f, 2.2f, 8f), Texture2D.whiteTexture);
            GUI.color = Color.white;

            GUIStyle titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            TacticalUiSkin.DrawShadowLabel(new Rect(bx + 28f, by + 5f, 60f, 18f), "HEALTH", titleStyle, TacticalUiSkin.TextMuted);

            GUIStyle hpNumStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleRight
            };
            string hpText = isDead ? "0 / 6" : $"{currentHealth} / {maxHealth}";
            TacticalUiSkin.DrawShadowLabel(new Rect(bx + barPanelW - 88f, by + 4f, 74f, 20f), hpText, hpNumStyle, hpColor);

            // 부드러운 단일 둥근 체력바
            Rect barRect = new Rect(bx + 14f, by + 29f, barPanelW - 28f, 7f);
            TacticalUiSkin.DrawProgressBar(barRect, hpRatio, hpColor, new Color(1f, 1f, 1f, 0.11f));

            if (!isDead && currentHealth < maxHealth)
            {
                GUIStyle regenStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 11,
                    alignment = TextAnchor.MiddleLeft
                };
                float waitLeft = healthRegenDelay - (Time.time - _lastDamageTime);
                if (waitLeft > 0f)
                {
                    TacticalUiSkin.DrawShadowLabel(new Rect(bx + 6f, by - 20f, barPanelW, 18f),
                        $"회복 대기 {waitLeft:F1}s", regenStyle, TacticalUiSkin.TextMuted);
                }
                else
                {
                    TacticalUiSkin.DrawShadowLabel(new Rect(bx + 6f, by - 20f, barPanelW, 18f),
                        "체력 회복 중", regenStyle, TacticalUiSkin.AccentMint);
                }
            }

            // 3. 사망(6발 피격) 시 미니멀 시네마틱 오버레이
            if (isDead)
            {
                GUI.color = new Color(0.02f, 0.01f, 0.015f, 0.65f);
                GUI.DrawTexture(new Rect(0f, 0f, sw, sh), Texture2D.whiteTexture);
                TacticalUiSkin.DrawVignette(sw, sh, new Color(0.55f, 0.04f, 0.04f, 0.72f));

                float cardW = Mathf.Min(460f, sw * 0.80f);
                float cardH = 176f;
                Rect card = new Rect(cx - cardW * 0.5f, cy - cardH * 0.5f, cardW, cardH);
                TacticalUiSkin.DrawGlassPanel(card, TacticalUiSkin.GlassDeep, new Color(0.92f, 0.30f, 0.30f, 0.45f));

                GUIStyle deadStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 38,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
                TacticalUiSkin.DrawShadowLabel(new Rect(card.x, card.y + 22f, card.width, 48f), "KIA", deadStyle, TacticalUiSkin.AccentCoral);

                GUIStyle subStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 14,
                    alignment = TextAnchor.MiddleCenter
                };
                TacticalUiSkin.DrawShadowLabel(new Rect(card.x, card.y + 74f, card.width, 24f),
                    "작전 중 전사  —  6발 피격", subStyle, TacticalUiSkin.TextPrimary);

                GUI.color = new Color(1f, 1f, 1f, 0.10f);
                GUI.DrawTexture(new Rect(card.x + 36f, card.y + 110f, card.width - 72f, 1f), Texture2D.whiteTexture);
                GUI.color = Color.white;

                GUIStyle hintStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 12,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
                TacticalUiSkin.DrawShadowLabel(new Rect(card.x, card.y + 124f, card.width, 24f),
                    "[R] / [Enter]  재시작    ·    [ESC]  메뉴", hintStyle, TacticalUiSkin.AccentAmber);
            }
        }

        private void DrawTacticalAmmoHud(float sw, float sh, float cx, float cy)
        {
            // 우하단 미니멀 다크 글래스 컴팩트 잔탄 카드
            float panelW = 152f;
            float panelH = 48f;
            float px = sw - panelW - 26f;
            float py = sh - panelH - 24f;

            Color statusColor = TacticalUiSkin.TextPrimary;
            Color barColor = TacticalUiSkin.AccentMint;
            if (currentAmmo == 0)
            {
                statusColor = TacticalUiSkin.AccentCoral;
                barColor = TacticalUiSkin.AccentCoral;
            }
            else if (currentAmmo <= 8)
            {
                statusColor = TacticalUiSkin.AccentAmber;
                barColor = TacticalUiSkin.AccentAmber;
            }

            Color rimCol = currentAmmo <= 8
                ? new Color(barColor.r, barColor.g, barColor.b, 0.40f)
                : TacticalUiSkin.RimSubtle;
            TacticalUiSkin.DrawGlassPanel(new Rect(px, py, panelW, panelH), TacticalUiSkin.GlassDark, rimCol);

            GUIStyle weaponStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            TacticalUiSkin.DrawShadowLabel(new Rect(px + 12f, py + 7f, 56f, 16f), "SCAR-L", weaponStyle, TacticalUiSkin.TextMuted);

            GUIStyle ammoStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleRight
            };
            string ammoText = _isReloading ? "RELOAD" : $"{currentAmmo:00}";
            TacticalUiSkin.DrawShadowLabel(new Rect(px + 54f, py + 4f, _isReloading ? 86f : 56f, 22f), ammoText, ammoStyle, statusColor);

            if (!_isReloading)
            {
                GUIStyle maxStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 11,
                    alignment = TextAnchor.MiddleLeft
                };
                TacticalUiSkin.DrawShadowLabel(new Rect(px + 112f, py + 7f, 32f, 18f), $"/ {magazineSize}", maxStyle, TacticalUiSkin.TextMuted);
            }

            // 얇은 둥근 탄약 바
            float ammoRatio = Mathf.Clamp01((float)currentAmmo / Mathf.Max(1, magazineSize));
            TacticalUiSkin.DrawProgressBar(new Rect(px + 12f, py + 31f, panelW - 24f, 5f), ammoRatio, barColor, new Color(1f, 1f, 1f, 0.10f));

            if (!_isReloading && currentAmmo <= 0)
            {
                Rect warnPill = new Rect(cx - 64f, cy + 36f, 128f, 24f);
                TacticalUiSkin.DrawPill(warnPill, new Color(0.08f, 0.02f, 0.02f, 0.80f));
                GUIStyle warnStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                TacticalUiSkin.DrawShadowLabel(warnPill, "[R] 재장전", warnStyle, TacticalUiSkin.AccentCoral);
            }
        }
    }
}
