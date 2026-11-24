using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kinemation.SightsAligner
{
    [Serializable]
    public struct DynamicBone
    {
        public Transform target;
        public Transform hintTarget;
        public GameObject obj;

        public void Retarget()
        {
            if (target == null || obj == null)
            {
                return;
            }

            obj.transform.position = target.position;
            obj.transform.rotation = target.rotation;
        }
    }

    /// <summary>
    /// Kinemation Procedural Animation & SightsAligner Component:
    /// - 상황별(Idle, Walk, Sprint/Run, Crouch, Jump/Land, Lean Q/E, Aim ADS, Shoot, Reload) 전신 본 애니메이션
    /// - AnimToolkitLib(SolveTwoBoneIK, RotateInBoneSpace, MoveInBoneSpace, Glerp) 기반 양손 총기/부착물 실제 파지(손가락 굽힘 포함) 및 재장전 IK
    /// </summary>
    public class CoreAnimComponent : MonoBehaviour
    {
        [Header("Rig")]
        [Tooltip("Doesn't use Target and Hint")]
        [SerializeField] private DynamicBone masterDynamic;
        [SerializeField] private DynamicBone rightHand;
        [SerializeField] private DynamicBone leftHand;

        [Tooltip("Used for mesh space calculations")]
        [SerializeField] private Transform rootBone;

        [Header("Blending")]
        [Range(0f, 1f)]
        public float aimLayerAlphaLoc = 0.5f;
        [Range(0f, 1f)]
        public float aimLayerAlphaRot = 0.5f;

        [Header("Tools")]
        public GunAimData aimData;
        [SerializeField] private Transform aimTarget;
        [SerializeField] private Animator animator;
        public bool aiming;

        [Header("Kinemation Situational State Inputs")]
        public bool isMoving;
        public bool isRunning;
        public bool isCrouching;
        public bool isGrounded = true;
        public bool isReloading;
        public bool isThirdPerson;
        public bool hideHeadInFPP = true;
        public float moveSpeedNormalized;
        public Vector2 moveInput;
        public float leanAmount;
        public float cameraPitch;
        public float reloadProgress;
        public float shootRecoilImpulse;
        public float landImpulse;

        [Header("Weapon IK Grip References")]
        public Transform weaponRootTransform;
        public Transform rightHandGripTarget;
        public Transform leftHandGripTarget;
        public Transform magazineTransform;
        public Transform boltTransform;

        private Transform _hipsBone;
        private Transform _spineBone;
        private Transform _chestBone;
        private Transform _neckBone;
        private Transform _headBone;
        private Transform _leftUpperArmBone;
        private Transform _rightUpperArmBone;
        private Transform _leftThighBone;
        private Transform _leftShinBone;
        private Transform _leftFootBone;
        private Transform _rightThighBone;
        private Transform _rightShinBone;
        private Transform _rightFootBone;
        private Transform _leftElbowHint;
        private Transform _rightElbowHint;

        private readonly List<Transform> _fingerBones = new List<Transform>();
        private readonly List<Transform> _thumbBones = new List<Transform>();

        private struct BonePose
        {
            public Transform bone;
            public Vector3 localPos;
            public Quaternion localRot;
            public Vector3 localScale;
        }

        private readonly List<BonePose> _defaultBonePoses = new List<BonePose>();
        private bool _posesCached;

        private float _smoothAim;
        private (Vector3, Quaternion) _smoothAimPoint;
        private float _locomotionCycle;
        private float _smoothMoveWeight;
        private float _smoothRunWeight;
        private float _smoothCrouchWeight;
        private float _smoothAirWeight;
        private float _smoothLean;
        private float _smoothRecoil;
        private float _smoothLand;

        private void Awake()
        {
            SetupBones();
            CacheDefaultPoses();
        }

        public void SetSituationalState(
            bool moving,
            bool running,
            bool crouching,
            bool grounded,
            bool reloading,
            bool adsAiming,
            bool thirdPerson,
            float speedNorm,
            Vector2 inputDir,
            float lean,
            float pitch,
            float reloadNorm,
            float recoilPulse,
            float landingPulse)
        {
            isMoving = moving;
            isRunning = running;
            isCrouching = crouching;
            isGrounded = grounded;
            isReloading = reloading;
            aiming = adsAiming;
            isThirdPerson = thirdPerson;
            moveSpeedNormalized = speedNorm;
            moveInput = inputDir;
            leanAmount = lean;
            cameraPitch = pitch;
            reloadProgress = reloadNorm;
            shootRecoilImpulse = Mathf.Max(_smoothRecoil, recoilPulse);
            landImpulse = Mathf.Max(_smoothLand, landingPulse);

            if (animator != null && animator.runtimeAnimatorController != null && animator.gameObject.activeInHierarchy)
            {
                animator.SetFloat("Speed", moveSpeedNormalized);
                animator.SetBool("IsMoving", isMoving);
                animator.SetBool("IsRunning", isRunning && isMoving);
                animator.SetBool("IsCrouching", isCrouching);
                animator.SetBool("IsGrounded", isGrounded);
                animator.SetBool("IsAiming", aiming);
                animator.SetBool("IsReloading", isReloading);
                animator.SetFloat("Lean", leanAmount);
            }
        }

        public void TriggerAnimatorShoot()
        {
            _smoothRecoil = 1f;
            if (animator != null && animator.runtimeAnimatorController != null && animator.gameObject.activeInHierarchy)
            {
                animator.SetTrigger("Shoot");
            }
        }

        public void TriggerAnimatorReload()
        {
            if (animator != null && animator.runtimeAnimatorController != null && animator.gameObject.activeInHierarchy)
            {
                animator.SetTrigger("Reload");
            }
        }

        private void CacheDefaultPoses()
        {
            if (_posesCached) return;

            _defaultBonePoses.Clear();
            _fingerBones.Clear();
            _thumbBones.Clear();

            Transform[] allTransforms = transform.GetComponentsInChildren<Transform>(true);
            foreach (Transform t in allTransforms)
            {
                if (t == transform) continue;
                string lower = t.name.ToLower();
                if (lower.Contains("ik") || lower.Contains("hint")) continue;

                if (t.name.StartsWith("B-") || lower.Contains("spine") || lower.Contains("hips"))
                {
                    _defaultBonePoses.Add(new BonePose
                    {
                        bone = t,
                        localPos = t.localPosition,
                        localRot = t.localRotation,
                        localScale = t.localScale
                    });

                    if (lower.Contains("finger") || lower.Contains("pinky"))
                    {
                        _fingerBones.Add(t);
                    }
                    else if (lower.Contains("thumb"))
                    {
                        _thumbBones.Add(t);
                    }
                }
            }
            _posesCached = _defaultBonePoses.Count > 0;
        }

        private void RestoreDefaultPoses()
        {
            if (!_posesCached) CacheDefaultPoses();

            for (int i = 0; i < _defaultBonePoses.Count; i++)
            {
                BonePose bp = _defaultBonePoses[i];
                if (bp.bone != null)
                {
                    bp.bone.localPosition = bp.localPos;
                    bp.bone.localRotation = bp.localRot;
                    bp.bone.localScale = bp.localScale;
                }
            }
        }

        private void EnsureWeaponReferencesResolved()
        {
            if (weaponRootTransform == null)
            {
                Transform[] children = transform.GetComponentsInChildren<Transform>(true);
                foreach (Transform t in children)
                {
                    if (t.name == "SCAR_L" || t.name == "Enemy_SCAR_L" || t.name == "SCAR_L_FPS")
                    {
                        weaponRootTransform = t;
                        break;
                    }
                }
            }

            if (weaponRootTransform != null)
            {
                if (leftHandGripTarget == null)
                {
                    Transform rvg = weaponRootTransform.Find("RVG_point");
                    if (rvg != null) leftHandGripTarget = rvg;
                }
                if (magazineTransform == null)
                {
                    Transform magPt = weaponRootTransform.Find("MAGAZINE_point");
                    if (magPt != null)
                    {
                        magazineTransform = magPt.childCount > 0 ? magPt.GetChild(0) : magPt;
                    }
                }
                if (boltTransform == null)
                {
                    Transform rootJ = weaponRootTransform.Find("joint_SCARL_00");
                    if (rootJ != null) boltTransform = rootJ.Find("joint_SCARL_01");
                }
            }
        }

        private void Retarget()
        {
            if (masterDynamic.obj != null && aimData.pivotPoint != null)
            {
                masterDynamic.obj.transform.position = aimData.pivotPoint.position;
                masterDynamic.obj.transform.rotation = aimData.pivotPoint.rotation;
            }

            rightHand.Retarget();
            leftHand.Retarget();
        }

        private void ApplyProceduralLayer()
        {
            if (masterDynamic.obj == null || aimData.pivotPoint == null) return;

            var masterTransform = masterDynamic.obj.transform;
            float speed = aimData.aimSpeed > 0.01f ? aimData.aimSpeed : 12f;
            _smoothAim = AnimToolkitLib.GlerpLayer(_smoothAim, aiming ? 1f : 0f, speed);

            Vector3 scopeAimLoc = Vector3.zero;
            Quaternion scopeAimRot = Quaternion.identity;

            if (aimData.aimPoint != null)
            {
                scopeAimRot = Quaternion.Inverse(aimData.pivotPoint.rotation) * aimData.aimPoint.rotation;
                scopeAimLoc = -aimData.pivotPoint.InverseTransformPoint(aimData.aimPoint.position);
            }

            if (!_smoothAimPoint.Item1.Equals(scopeAimLoc))
            {
                _smoothAimPoint.Item1 = AnimToolkitLib.Glerp(_smoothAimPoint.Item1, scopeAimLoc, speed);
            }

            if (!_smoothAimPoint.Item2.Equals(scopeAimRot))
            {
                _smoothAimPoint.Item2 = AnimToolkitLib.Glerp(_smoothAimPoint.Item2, scopeAimRot, speed);
            }

            Vector3 targetAimLoc = aimData.target != null ? aimData.target.aimLoc : Vector3.zero;
            Quaternion targetAimRot = aimData.target != null ? aimData.target.aimRot : Quaternion.identity;

            Vector3 addAimLoc = targetAimLoc;
            Quaternion addAimRot = targetAimRot * _smoothAimPoint.Item2;

            Vector3 baseLoc = masterTransform.position;
            Quaternion baseRot = masterTransform.rotation;

            AnimToolkitLib.MoveInBoneSpace(masterTransform, masterTransform, addAimLoc);
            masterTransform.rotation *= addAimRot;
            AnimToolkitLib.MoveInBoneSpace(masterTransform, masterTransform, _smoothAimPoint.Item1);

            addAimLoc = masterTransform.position;
            addAimRot = masterTransform.rotation;

            ApplyAiming(_smoothAimPoint.Item1, _smoothAimPoint.Item2);

            masterTransform.position = Vector3.Lerp(masterTransform.position, addAimLoc, aimLayerAlphaLoc);
            masterTransform.rotation = Quaternion.Slerp(masterTransform.rotation, addAimRot, aimLayerAlphaRot);

            masterTransform.position = Vector3.Lerp(baseLoc, masterTransform.position, _smoothAim);
            masterTransform.rotation = Quaternion.Slerp(baseRot, masterTransform.rotation, _smoothAim);
        }

        private void ApplyAiming(Vector3 loc, Quaternion rot)
        {
            if (masterDynamic.obj == null || aimTarget == null || rootBone == null) return;

            Vector3 offset = -loc;
            masterDynamic.obj.transform.position = aimTarget.position;
            masterDynamic.obj.transform.rotation = rootBone.rotation * rot;
            AnimToolkitLib.MoveInBoneSpace(masterDynamic.obj.transform, masterDynamic.obj.transform, -offset);
        }

        private void ApplySituationalBodyAnimation()
        {
            if (rootBone == null) rootBone = transform;
            Quaternion meshRot = transform.rotation;

            _smoothMoveWeight = AnimToolkitLib.Glerp(_smoothMoveWeight, (isMoving && isGrounded) ? Mathf.Clamp01(moveSpeedNormalized) : 0f, 10f);
            _smoothRunWeight = AnimToolkitLib.Glerp(_smoothRunWeight, (isMoving && isRunning && isGrounded && !isCrouching && !aiming) ? 1f : 0f, 9f);
            _smoothCrouchWeight = AnimToolkitLib.Glerp(_smoothCrouchWeight, isCrouching ? 1f : 0f, 10f);
            _smoothAirWeight = AnimToolkitLib.Glerp(_smoothAirWeight, !isGrounded ? 1f : 0f, 12f);
            _smoothLean = AnimToolkitLib.Glerp(_smoothLean, leanAmount, 10f);
            _smoothRecoil = AnimToolkitLib.Glerp(_smoothRecoil, 0f, 18f);
            _smoothLand = AnimToolkitLib.Glerp(_smoothLand, 0f, 10f);

            float cycleFreq = Mathf.Lerp(5.8f, 9.4f, _smoothRunWeight);
            if (_smoothCrouchWeight > 0.5f) cycleFreq = 4.4f;
            if (_smoothMoveWeight > 0.02f)
            {
                float dirSign = (moveInput.y < -0.1f) ? -1f : 1f;
                _locomotionCycle += Time.deltaTime * cycleFreq * dirSign;
            }
            else
            {
                _locomotionCycle = Mathf.Lerp(_locomotionCycle, Mathf.Round(_locomotionCycle / Mathf.PI) * Mathf.PI, Time.deltaTime * 6f);
            }

            float sinCycle = Mathf.Sin(_locomotionCycle);
            float cosCycle = Mathf.Cos(_locomotionCycle);
            float doubleCos = Mathf.Cos(_locomotionCycle * 2f);

            bool isFpp = !isThirdPerson && hideHeadInFPP;

            // 1. 골반(B-hips)
            // 1인칭(FPP)에서는 질주/보행 시 상체가 카메라와 겹치지 않도록 몸통을 뒤쪽으로 살짝 당겨 유지
            if (_hipsBone != null)
            {
                float crouchDropY = -0.34f * _smoothCrouchWeight;
                float walkBobY = Mathf.Abs(sinCycle) * 0.035f * _smoothMoveWeight * (1f + _smoothRunWeight * 0.5f);
                float landDropY = -0.10f * _smoothLand;
                float swayX = cosCycle * 0.022f * _smoothMoveWeight * (isFpp ? 0.35f : 1f);
                float fppBackZ = isFpp ? (-0.24f - 0.12f * _smoothRunWeight) : 0f;

                AnimToolkitLib.MoveInBoneSpace(transform, _hipsBone, new Vector3(swayX, crouchDropY + walkBobY + landDropY, fppBackZ));
                AnimToolkitLib.RotateInBoneSpace(meshRot, _hipsBone, new Vector3(
                    isFpp ? 0f : (_smoothRunWeight * 6f),
                    sinCycle * (isFpp ? 1.5f : 5f) * _smoothMoveWeight,
                    cosCycle * (isFpp ? 0.8f : 2.5f) * _smoothMoveWeight));
            }

            // 2. 다리 보행/질주/앉기/점프 애니메이션
            float strideAngle = Mathf.Lerp(28f, 48f, _smoothRunWeight) * _smoothMoveWeight;
            if (_smoothCrouchWeight > 0.1f) strideAngle *= 0.7f;

            float leftPhase = sinCycle;
            float leftLift = Mathf.Max(0f, cosCycle) * _smoothMoveWeight;
            float leftThighPitch = -leftPhase * strideAngle - 55f * _smoothCrouchWeight - 32f * _smoothAirWeight - 18f * _smoothLand;
            float leftShinPitch = (leftLift * Mathf.Lerp(38f, 68f, _smoothRunWeight)) + 72f * _smoothCrouchWeight + 48f * _smoothAirWeight + 28f * _smoothLand;
            float leftFootPitch = -leftThighPitch * 0.35f - 15f * _smoothCrouchWeight;

            float rightPhase = -sinCycle;
            float rightLift = Mathf.Max(0f, -cosCycle) * _smoothMoveWeight;
            float rightThighPitch = -rightPhase * strideAngle - 55f * _smoothCrouchWeight - 22f * _smoothAirWeight - 18f * _smoothLand;
            float rightShinPitch = (rightLift * Mathf.Lerp(38f, 68f, _smoothRunWeight)) + 72f * _smoothCrouchWeight + 38f * _smoothAirWeight + 28f * _smoothLand;
            float rightFootPitch = -rightThighPitch * 0.35f - 15f * _smoothCrouchWeight;

            float strafeRoll = -moveInput.x * 8f * _smoothMoveWeight;

            if (_leftThighBone != null)
                AnimToolkitLib.RotateInBoneSpace(meshRot, _leftThighBone, new Vector3(leftThighPitch, 0f, strafeRoll));
            if (_leftShinBone != null)
                AnimToolkitLib.RotateInBoneSpace(meshRot, _leftShinBone, new Vector3(leftShinPitch, 0f, 0f));
            if (_leftFootBone != null)
                AnimToolkitLib.RotateInBoneSpace(meshRot, _leftFootBone, new Vector3(leftFootPitch, 0f, 0f));

            if (_rightThighBone != null)
                AnimToolkitLib.RotateInBoneSpace(meshRot, _rightThighBone, new Vector3(rightThighPitch, 0f, strafeRoll));
            if (_rightShinBone != null)
                AnimToolkitLib.RotateInBoneSpace(meshRot, _rightShinBone, new Vector3(rightShinPitch, 0f, 0f));
            if (_rightFootBone != null)
                AnimToolkitLib.RotateInBoneSpace(meshRot, _rightFootBone, new Vector3(rightFootPitch, 0f, 0f));

            // 3. 척추(B-spine) & 흉부(B-chest)
            // 1인칭 질주 시 상체가 앞으로 숙여지며 카메라와 몸이 겹치는 현상을 막기 위해 FPP에서는 전방 숙임/비틀림 억제
            float breathPitch = Mathf.Sin(Time.time * 2.1f) * (isFpp ? 0.5f : 1.4f);
            float forwardLeanPitch = isFpp
                ? (5f * _smoothCrouchWeight)
                : (14f * _smoothCrouchWeight + 12f * _smoothRunWeight + doubleCos * 2f * _smoothMoveWeight);
            float recoilPitch = -7.5f * _smoothRecoil;
            float camPitchShare = isFpp ? 0f : Mathf.Clamp(cameraPitch, -45f, 45f) * 0.35f;
            float leanRoll = -_smoothLean * 11f;
            float counterYaw = isFpp ? 0f : (-sinCycle * 5.5f * _smoothMoveWeight);
            float chestRunTwist = isFpp ? 0f : (_smoothRunWeight * -10f);

            if (_spineBone != null)
            {
                AnimToolkitLib.RotateInBoneSpace(meshRot, _spineBone, new Vector3(
                    forwardLeanPitch * 0.5f + breathPitch * 0.5f + camPitchShare * 0.4f,
                    counterYaw * 0.5f,
                    leanRoll * 0.55f));
            }

            if (_chestBone != null)
            {
                AnimToolkitLib.RotateInBoneSpace(meshRot, _chestBone, new Vector3(
                    forwardLeanPitch * 0.5f + breathPitch * 0.5f + camPitchShare * 0.6f + recoilPitch,
                    counterYaw * 0.5f + chestRunTwist,
                    leanRoll * 0.45f));
            }

            // 4. 1인칭 시점에서는 카메라 시야를 가리지 않도록 머리/목 모두 축소, 3인칭에서는 전신 정상 표시
            if (_neckBone != null)
            {
                _neckBone.localScale = isFpp ? (Vector3.one * 0.0001f) : Vector3.one;
            }
            if (_headBone != null)
            {
                if (isFpp)
                {
                    _headBone.localScale = Vector3.one * 0.0001f;
                }
                else
                {
                    _headBone.localScale = Vector3.one;
                    AnimToolkitLib.RotateInBoneSpace(meshRot, _headBone, new Vector3(
                        Mathf.Clamp(cameraPitch, -40f, 40f) * 0.35f,
                        0f,
                        -_smoothLean * 4f));
                }
            }

            // 1인칭 시점에서는 팔 두께만 약간 슬림하게 조절하되 팔 길이(Y축)는 1.0으로 유지하여 그립 도달 보장
            Vector3 armScale = (!isThirdPerson && hideHeadInFPP) ? new Vector3(0.72f, 1.0f, 0.72f) : Vector3.one;
            if (_leftUpperArmBone != null) _leftUpperArmBone.localScale = armScale;
            if (_rightUpperArmBone != null) _rightUpperArmBone.localScale = armScale;
        }

        /// <summary>
        /// 총기 권총손잡이와 수직 그립(GRIP_2)을 실제로 움켜쥐도록 양손 손가락 마디(Finger 01~03, Thumb 01~03)를 손바닥 안쪽으로 굽힙니다.
        /// (HumanCharacterDummy_M 본 기준: 왼손(.L)은 -Z축 회전이 손바닥 안쪽 굽힘, 오른손(.R)은 +Z축 회전이 손바닥 안쪽 굽힘)
        /// </summary>
        private void ApplyFingerGripCurl()
        {
            Quaternion leftFingerCurl = Quaternion.Euler(8f, 0f, -58f);
            Quaternion rightFingerCurl = Quaternion.Euler(8f, 0f, 58f);

            for (int i = 0; i < _fingerBones.Count; i++)
            {
                Transform fb = _fingerBones[i];
                if (fb != null)
                {
                    bool isLeft = fb.name.EndsWith(".L") || fb.name.Contains(".L");
                    fb.localRotation *= isLeft ? leftFingerCurl : rightFingerCurl;
                }
            }

            Quaternion leftThumbCurl = Quaternion.Euler(22f, -18f, -32f);
            Quaternion rightThumbCurl = Quaternion.Euler(22f, 18f, 32f);

            for (int i = 0; i < _thumbBones.Count; i++)
            {
                Transform tb = _thumbBones[i];
                if (tb != null)
                {
                    bool isLeft = tb.name.EndsWith(".L") || tb.name.Contains(".L");
                    tb.localRotation *= isLeft ? leftThumbCurl : rightThumbCurl;
                }
            }
        }

        private void ApplyIK()
        {
            if (rightHand.target == null || leftHand.target == null) return;

            EnsureWeaponReferencesResolved();

            if (weaponRootTransform != null && rightHand.obj != null && leftHand.obj != null)
            {
                Vector3 wForward = weaponRootTransform.forward;
                Vector3 wRight = weaponRootTransform.right;
                Vector3 wUp = weaponRootTransform.up;

                // [오른손 IK] B-hand.R: +Y는 손가락 연장 방향, +Z는 엄지/검지 측면(위쪽), -X는 손바닥 면
                Vector3 rFingerDir = (wForward * 0.80f - wRight * 0.50f - wUp * 0.25f).normalized;
                Vector3 rThumbSide = Vector3.ProjectOnPlane(wUp * 0.90f + wForward * 0.25f, rFingerDir).normalized;
                Quaternion rHandRot = Quaternion.LookRotation(rThumbSide, rFingerDir);

                Vector3 pistolGripPos = weaponRootTransform.TransformPoint(new Vector3(0.012f, -0.065f, -0.015f));
                rightHand.obj.transform.position = pistolGripPos - rFingerDir * 0.085f + wRight * 0.025f;
                rightHand.obj.transform.rotation = rHandRot;

                // [왼손 IK] B-hand.L: +Y는 손가락 연장 방향, +Z는 엄지/검지 측면(위쪽), +X는 손바닥 면
                // 평상시에는 전방 수직 그립(GRIP_2)을 감싸 쥐고, 재장전(R) 시 탄창과 노리쇠를 따라 움직입니다.
                Vector3 lFingerDir = (wForward * 0.78f + wRight * 0.55f - wUp * 0.25f).normalized;
                Vector3 lThumbSide = Vector3.ProjectOnPlane(wUp * 0.90f + wForward * 0.30f, lFingerDir).normalized;
                Quaternion lHandRot = Quaternion.LookRotation(lThumbSide, lFingerDir);

                Vector3 foregripCenter = leftHandGripTarget != null
                    ? leftHandGripTarget.position - wUp * 0.055f
                    : weaponRootTransform.TransformPoint(new Vector3(0f, -0.035f, 0.31f));
                Vector3 gripWristPos = foregripCenter - lFingerDir * 0.085f - wRight * 0.025f;

                if (isReloading)
                {
                    Vector3 magPos = magazineTransform != null
                        ? magazineTransform.position - lFingerDir * 0.08f - wUp * 0.06f
                        : weaponRootTransform.TransformPoint(new Vector3(-0.03f, -0.10f, 0.10f));
                    Vector3 boltPos = boltTransform != null
                        ? boltTransform.position - lFingerDir * 0.08f - wRight * 0.04f
                        : weaponRootTransform.TransformPoint(new Vector3(-0.05f, 0.06f, 0.14f));

                    if (reloadProgress < 0.56f)
                    {
                        float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(reloadProgress / 0.15f));
                        leftHand.obj.transform.position = Vector3.Lerp(gripWristPos, magPos, t);
                        leftHand.obj.transform.rotation = lHandRot;
                    }
                    else if (reloadProgress < 0.86f)
                    {
                        float subT = (reloadProgress - 0.56f) / 0.30f;
                        float rackWeight = Mathf.Sin(subT * Mathf.PI);
                        leftHand.obj.transform.position = Vector3.Lerp(magPos, boltPos, rackWeight);
                        leftHand.obj.transform.rotation = lHandRot;
                    }
                    else
                    {
                        float t = Mathf.SmoothStep(0f, 1f, (reloadProgress - 0.86f) / 0.14f);
                        leftHand.obj.transform.position = Vector3.Lerp(boltPos, gripWristPos, t);
                        leftHand.obj.transform.rotation = lHandRot;
                    }
                }
                else
                {
                    leftHand.obj.transform.position = gripWristPos;
                    leftHand.obj.transform.rotation = lHandRot;
                }
            }

            // Kinemation Two-Bone IK 솔버 구동 (팔 길이가 모자라 손이 허공에 멈추는 현상 방지를 위해 어깨 도달 보정 포함)
            if (rightHand.target.parent != null && rightHand.target.parent.parent != null && rightHand.obj != null)
            {
                Transform lowerBone = rightHand.target.parent;
                Transform upperBone = lowerBone.parent;
                float len1 = Vector3.Distance(upperBone.position, lowerBone.position);
                float len2 = Vector3.Distance(lowerBone.position, rightHand.target.position);
                float maxReach = Mathf.Max(0.1f, len1 + len2 - 0.008f);
                Vector3 toTarget = rightHand.obj.transform.position - upperBone.position;
                if (toTarget.magnitude > maxReach)
                {
                    upperBone.position = rightHand.obj.transform.position - toTarget.normalized * maxReach;
                }

                Transform hint = _rightElbowHint != null ? _rightElbowHint : rightHand.hintTarget;
                AnimToolkitLib.SolveTwoBoneIK(
                    upperBone,
                    lowerBone,
                    rightHand.target,
                    rightHand.obj.transform,
                    hint,
                    1f,
                    1f,
                    hint != null ? 0.9f : 0f);
            }

            if (leftHand.target.parent != null && leftHand.target.parent.parent != null && leftHand.obj != null)
            {
                Transform lowerBone = leftHand.target.parent;
                Transform upperBone = lowerBone.parent;
                float len1 = Vector3.Distance(upperBone.position, lowerBone.position);
                float len2 = Vector3.Distance(lowerBone.position, leftHand.target.position);
                float maxReach = Mathf.Max(0.1f, len1 + len2 - 0.008f);
                Vector3 toTarget = leftHand.obj.transform.position - upperBone.position;
                if (toTarget.magnitude > maxReach)
                {
                    upperBone.position = leftHand.obj.transform.position - toTarget.normalized * maxReach;
                }

                Transform hint = _leftElbowHint != null ? _leftElbowHint : leftHand.hintTarget;
                AnimToolkitLib.SolveTwoBoneIK(
                    upperBone,
                    lowerBone,
                    leftHand.target,
                    leftHand.obj.transform,
                    hint,
                    1f,
                    1f,
                    hint != null ? 0.9f : 0f);
            }

            // 손가락을 굽혀 총기 손잡이와 수직 그립을 자연스럽게 감싸 쥐도록 처리
            ApplyFingerGripCurl();
        }

        public void EvaluateKinemationPose()
        {
            RestoreDefaultPoses();
            ApplySituationalBodyAnimation();
            Retarget();
            ApplyProceduralLayer();
            ApplyIK();
        }

        private void LateUpdate()
        {
            EvaluateKinemationPose();
        }

        public void CalculateAimData()
        {
            if (aimData.target == null || aimData.pivotPoint == null || aimTarget == null) return;

            var stateName = !string.IsNullOrEmpty(aimData.target.stateName)
                ? aimData.target.stateName
                : (aimData.target.staticPose != null ? aimData.target.staticPose.name : string.Empty);

            if (animator != null && !string.IsNullOrEmpty(stateName))
            {
                animator.Play(stateName);
                animator.Update(0f);
            }

            aimData.target.aimLoc = aimData.pivotPoint.InverseTransformPoint(aimTarget.position);
            aimData.target.aimRot = Quaternion.Inverse(aimData.pivotPoint.rotation) * aimTarget.rotation;
        }

        public void SetupBones()
        {
            if (rootBone == null)
            {
                var root = transform.Find("rootBone");
                if (root != null)
                {
                    rootBone = root.transform;
                }
                else
                {
                    var bone = new GameObject("rootBone");
                    bone.transform.SetParent(transform, false);
                    rootBone = bone.transform;
                    rootBone.localPosition = Vector3.zero;
                    rootBone.localRotation = Quaternion.identity;
                }
            }

            Transform rHint = rootBone.Find("RightElbowHint");
            if (rHint == null)
            {
                GameObject rhObj = new GameObject("RightElbowHint");
                rhObj.transform.SetParent(rootBone, false);
                rHint = rhObj.transform;
            }
            rHint.localPosition = new Vector3(0.45f, 1.02f, -0.22f);
            _rightElbowHint = rHint;

            Transform lHint = rootBone.Find("LeftElbowHint");
            if (lHint == null)
            {
                GameObject lhObj = new GameObject("LeftElbowHint");
                lhObj.transform.SetParent(rootBone, false);
                lHint = lhObj.transform;
            }
            lHint.localPosition = new Vector3(-0.45f, 0.98f, -0.18f);
            _leftElbowHint = lHint;

            // 중요: MasterIK, RightHandIK, LeftHandIK를 B-head가 아닌 rootBone 하위에 배치하여
            // 1인칭에서 B-head 스케일을 줄여도 양손 IK 타겟이 머리 쪽으로 끌려가지 않도록 보장합니다.
            if (masterDynamic.obj == null || masterDynamic.obj.transform.parent != rootBone)
            {
                Transform existingMaster = rootBone.Find("MasterIK");
                if (existingMaster != null)
                {
                    masterDynamic.obj = existingMaster.gameObject;
                }
                else
                {
                    if (masterDynamic.obj == null) masterDynamic.obj = new GameObject("MasterIK");
                    masterDynamic.obj.transform.SetParent(rootBone, false);
                    masterDynamic.obj.transform.localPosition = new Vector3(0f, 1.4f, 0.3f);
                    masterDynamic.obj.transform.localRotation = Quaternion.identity;
                }
            }

            if (rightHand.obj == null || rightHand.obj.transform.parent != masterDynamic.obj.transform)
            {
                Transform existingRh = masterDynamic.obj.transform.Find("RightHandIK");
                if (existingRh != null)
                {
                    rightHand.obj = existingRh.gameObject;
                }
                else
                {
                    if (rightHand.obj == null) rightHand.obj = new GameObject("RightHandIK");
                    rightHand.obj.transform.SetParent(masterDynamic.obj.transform, false);
                    rightHand.obj.transform.localPosition = Vector3.zero;
                }
            }

            if (leftHand.obj == null || leftHand.obj.transform.parent != masterDynamic.obj.transform)
            {
                Transform existingLh = masterDynamic.obj.transform.Find("LeftHandIK");
                if (existingLh != null)
                {
                    leftHand.obj = existingLh.gameObject;
                }
                else
                {
                    if (leftHand.obj == null) leftHand.obj = new GameObject("LeftHandIK");
                    leftHand.obj.transform.SetParent(masterDynamic.obj.transform, false);
                    leftHand.obj.transform.localPosition = Vector3.zero;
                }
            }

            var children = transform.GetComponentsInChildren<Transform>(true);
            bool foundRightHand = false;
            bool foundLeftHand = false;

            foreach (var bone in children)
            {
                string lower = bone.name.ToLower();
                if (lower.Contains("ik") || lower.Contains("hint"))
                {
                    continue;
                }

                if (_hipsBone == null && lower.Contains("hips")) _hipsBone = bone;
                else if (_spineBone == null && lower.Contains("spine")) _spineBone = bone;
                else if (_chestBone == null && lower.Contains("chest")) _chestBone = bone;
                else if (_neckBone == null && lower.Contains("neck")) _neckBone = bone;
                else if (_headBone == null && lower.Contains("head") && !lower.Contains("hitbox")) _headBone = bone;
                else if (_leftUpperArmBone == null && lower.Contains("upperarm.l")) _leftUpperArmBone = bone;
                else if (_rightUpperArmBone == null && lower.Contains("upperarm.r")) _rightUpperArmBone = bone;
                else if (_leftThighBone == null && lower.Contains("thigh.l")) _leftThighBone = bone;
                else if (_leftShinBone == null && lower.Contains("shin.l")) _leftShinBone = bone;
                else if (_leftFootBone == null && lower.Contains("foot.l")) _leftFootBone = bone;
                else if (_rightThighBone == null && lower.Contains("thigh.r")) _rightThighBone = bone;
                else if (_rightShinBone == null && lower.Contains("shin.r")) _rightShinBone = bone;
                else if (_rightFootBone == null && lower.Contains("foot.r")) _rightFootBone = bone;

                bool bMatches = lower.Contains("lefthand") || lower.Contains("hand_l")
                                                           || lower.Contains("hand l")
                                                           || lower.Contains("l hand")
                                                           || lower.Contains("l.hand")
                                                           || lower.Contains("hand.l");
                if (!foundLeftHand && bMatches)
                {
                    leftHand.target = bone;
                    leftHand.hintTarget = _leftElbowHint != null ? _leftElbowHint : bone.parent;
                    foundLeftHand = true;
                    continue;
                }

                bMatches = lower.Contains("righthand") || lower.Contains("hand_r")
                                                         || lower.Contains("hand r")
                                                         || lower.Contains("r hand")
                                                         || lower.Contains("r.hand")
                                                         || lower.Contains("hand.r");
                if (!foundRightHand && bMatches)
                {
                    rightHand.target = bone;
                    rightHand.hintTarget = _rightElbowHint != null ? _rightElbowHint : bone.parent;
                    foundRightHand = true;
                }
            }

            if (animator == null)
            {
                animator = GetComponent<Animator>();
            }
        }

        public void Init(GunAimData data, Transform aimPoint)
        {
            aimData = data;
            aimData.aimPoint = aimPoint;

            if (aimData.pivotPoint != null && aimData.aimPoint != null)
            {
                _smoothAimPoint.Item2 = Quaternion.Inverse(aimData.pivotPoint.rotation) * aimData.aimPoint.rotation;
                _smoothAimPoint.Item1 = -aimData.pivotPoint.InverseTransformPoint(aimData.aimPoint.position);
            }
        }
    }
}
