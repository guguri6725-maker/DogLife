using UnityEngine;
namespace DogLife
{
    [RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider))]
    // 카메라 기준 이동, 고정 높이 점프, 웅크리기와 대시를 처리합니다.
    public sealed partial class PlayerMotor : MonoBehaviour
    {
        public float moveSpeed = 4, dashSpeed = 12;
        [Range(.1f, 1f), Tooltip("달리기 속도 대비 기본 걷기 속도 비율")]
        public float walkSpeedMultiplier = .5f;
        [Min(.1f), Tooltip("Space를 한 번 눌렀을 때 도약하는 높이. 누른 시간과 관계없습니다.")]
        public float jumpHeight = 1.1f;
        public bool SprintHeld { get; set; }
        public bool IsSprinting => SprintHeld && !Crouching && !IsDashing && !IsKnockedBack && !AttackMovementLocked && MoveInput.sqrMagnitude > .01f;
        public float dashDuration = .22f, dashCooldown = 5;
        // 이동 시간과 독립적으로 대시 시작부터 피해를 막는 시간을 설정합니다.
        [Min(0), Tooltip("대시 시작부터 무적이 유지되는 시간(초). 0이면 대시 무적을 사용하지 않습니다.")]
        public float dashInvulnerabilityDuration = .22f;
        public LayerMask groundMask = 1 << 8;
        public Transform visualRoot, movementCamera;
        public float visualYawOffset = -90;
        public bool readInput = true;
        [SerializeField] bool useValleyControls;
        internal bool UsesValleyControls => useValleyControls;
        Vector3 replicatedVelocity;
        internal Vector3 LocomotionVelocity => body.isKinematic ? replicatedVelocity : body.linearVelocity;
        public Vector2 MoveInput { get; set; }
        public bool Grounded { get; private set; }
        public Vector3 GroundNormal { get; private set; } = Vector3.up;
        public bool Crouching { get; private set; }
        public bool IsDashing => Time.time < dashUntil;
        public Vector3 DashDirection => dashDirection;
        // 짧은 대쉬도 튜토리얼에서 프레임 간 누락 없이 확인합니다.
        public event System.Action Dashed;
        public bool IsDashInvulnerable => isActiveAndEnabled && Time.time < dashInvulnerableUntil;
        public float DashRemaining => Mathf.Max(0, nextDash - Time.time);
        public Vector3 Facing { get; private set; } = Vector3.right;
        public Vector3 MoveDirection {
            get {
                var f = movementCamera ? Vector3.ProjectOnPlane(movementCamera.forward, Vector3.up).normalized : Vector3.forward;
                return Vector3.ClampMagnitude(f * MoveInput.y + Vector3.Cross(Vector3.up, f) * MoveInput.x, 1);
            }
        }
        Rigidbody body;
        PlayerWaterMovement waterMovement;
        BasicWeaponCombat attackCombo;
        ShibaParticleAnimation barkPose;
        [SerializeField] ValleyAxeHook axeHook;
        // SpringValley 짖기 동작이 실제 재생되는 동안만 잠급니다. 종료·취소·비활성화 시 즉시 해제됩니다.
        internal bool BarkMovementLocked => useValleyControls && Grounded && !IsKnockedBack
            && ((barkPose && barkPose.isActiveAndEnabled && barkPose.IsBarking)
                || (axeHook && axeHook.IsCasting));
        // 적의 공격 감지 상태와 플레이어의 자세 잠금 조건을 분리합니다.
        public bool AttackLocked => attackCombo && attackCombo.IsAttacking && !attackCombo.IsCharging;
        bool AttackPostureLocked => attackCombo && attackCombo.LocksPosture;
        public bool AttackMovementLocked => attackCombo && attackCombo.LocksMovement;
        CapsuleCollider capsule;
        [Header("경사와 낮은 턱")]
        [Range(10, 79), Tooltip("이 각도보다 가파른 면은 벽처럼 취급합니다.")] public float maximumSlopeAngle = 75;
        [Range(0, .5f), Tooltip("점프 없이 밟고 올라갈 수 있는 턱 높이")] public float maximumStepHeight = .3f;
        float GroundNormalY => useValleyControls ? Mathf.Cos(maximumSlopeAngle * Mathf.Deg2Rad) : .55f;
        readonly System.Collections.Generic.List<Vector3> wallNormals = new System.Collections.Generic.List<Vector3>();
        float dashUntil, nextDash, standingHeight;
        float dashInvulnerableUntil;
        bool suppressCrouchUntilRelease;
        Vector3 knockbackVelocity;
        float knockbackUntil, knockbackDuration;
        public bool IsKnockedBack => Time.time < knockbackUntil;
        float movementSlowUntil,movementSlowMultiplier=1;
        float barkSlowUntil, barkSlowMultiplier = 1;
        public float MovementSlowMultiplier=>Mathf.Min(Time.time<movementSlowUntil?movementSlowMultiplier:1,
            Time.time<barkSlowUntil?barkSlowMultiplier:1);
        // 짖음의 네트워크 잔량만 교체하여 다른 무기의 감속과 서로 지우지 않습니다.
        internal void SetBarkMovementSlow(float multiplier, float duration)
        { barkSlowMultiplier = Mathf.Clamp(multiplier, .1f, 1); barkSlowUntil = Time.time + Mathf.Max(0, duration); }
        public void ApplyMovementSlow(float multiplier,float duration)
        {
            // 얼음검은 일반 이동만 감속합니다. 대시 속도/시간/쿨타임은 변경하지 않습니다.
            movementSlowMultiplier=Mathf.Min(Time.time<movementSlowUntil?movementSlowMultiplier:1,Mathf.Clamp(multiplier,.1f,1));
            movementSlowUntil=Mathf.Max(movementSlowUntil,Time.time+Mathf.Max(0,duration));
        }
        public void ApplyKnockback(Vector3 direction,float speed,float lift,float duration)
        {
            CancelMeleeApproach();
            if(!isActiveAndEnabled||body.isKinematic)return;
            direction=Vector3.ProjectOnPlane(direction,Vector3.up).normalized;
            knockbackVelocity=direction*Mathf.Max(0,speed);knockbackDuration=Mathf.Max(.02f,duration);
            knockbackUntil=Time.time+knockbackDuration;dashUntil=0;ClearJumpInput();
            var v=body.linearVelocity;v.y=Mathf.Max(v.y,lift);body.linearVelocity=v;
        }
        Vector3 dashDirection, spawn, standingCenter, visualScale, visualPosition;
        void Awake() {
            attackCombo = GetComponent<BasicWeaponCombat>();
            body = GetComponent<Rigidbody>(); capsule = GetComponent<CapsuleCollider>();
            body.constraints = RigidbodyConstraints.FreezeRotation;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            if(!GetComponent<PlayerMovementAudio>())gameObject.AddComponent<PlayerMovementAudio>();
            spawn = transform.position; standingHeight = capsule.height; standingCenter = capsule.center;
            if (visualRoot) { visualScale = visualRoot.localScale; visualPosition = visualRoot.localPosition; }
        }
        void Update() {
            if (!useValleyControls) { ReadCampaignInput(); return; }
            if (!ValleyNetworkRules.Local(this) || GetComponent<CombatHealth>().Dead) return;
            if (!waterMovement) waterMovement = GetComponent<PlayerWaterMovement>();
            if (SkillWindow.BlocksMovementInput) { MoveInput = Vector2.zero; SprintHeld = false; ReleaseJump(); return; }
            if (BarkMovementLocked) { MoveInput = Vector2.zero; ClearJumpInput(); return; }
            if (!readInput) return;
            // 소지품을 조작하는 커서는 자유롭게 두면서 키보드 이동은 계속 받습니다.
            if (Cursor.lockState != CursorLockMode.Locked && !ValleyInventory.IsOpen && !ValleyCorpseWindow.IsOpen) { MoveInput = Vector2.zero; SprintHeld = false; ReleaseJump(); return; }
            MoveInput = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            // 도끼처럼 이동이 잠긴 공격도 뒤로 입력하면 접근 보정부터 취소합니다.
            if(approachCollider&&Vector3.Dot(MoveDirection,approachDirection)<-.05f)CancelMeleeApproach();
            bool crouchHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C);
            if (!crouchHeld) suppressCrouchUntilRelease = false;
            // 기본 이동은 Inspector의 속도를 사용하고 Shift는 누른 순간 한 번 대시합니다.
            SprintHeld = false;
            if (Input.GetKeyDown(KeyCode.LeftShift) || Input.GetKeyDown(KeyCode.RightShift)) RequestDash();
            if (AttackMovementLocked) { MoveInput = Vector2.zero; ClearJumpInput(); return; }
            SetCrouching(crouchHeld && !suppressCrouchUntilRelease);
            // 누르고 있는 시간은 점프 높이·재발동에 영향을 주지 않으며 우클릭은 사용하지 않습니다.
            if (Input.GetKeyDown(KeyCode.Space)) RequestJump();
            if (waterMovement) waterMovement.AscendHeld = false;
        }
        public void RequestJump()
        {
            if (!useValleyControls) { RequestCampaignJump(); return; }
            var health = GetComponent<CombatHealth>();
            if (!isActiveAndEnabled || !body || body.isKinematic || SkillWindow.BlocksMovementInput ||
                (health && health.Dead) || !Grounded || IsDashing || IsKnockedBack || IsMantling ||
                AttackPostureLocked || AttackMovementLocked || BarkMovementLocked || (waterMovement && waterMovement.Submerged)) return;
            if (!StandForAction()) return;
            CancelMeleeApproach(); stepExpires = 0;
            // 중력과 목표 높이로 초기 속도만 정합니다. 키를 떼도 상승 속도를 잘라내지 않습니다.
            var velocity = body.linearVelocity;
            velocity.y = Mathf.Sqrt(2 * Mathf.Max(.01f, -Physics.gravity.y) * jumpHeight);
            body.linearVelocity = velocity;
            Grounded = false;
        }
        public void ReleaseJump() { jumpHeld=false; if(waterMovement)waterMovement.AscendHeld=false; }
        public bool RequestDash() {
            var health=GetComponent<CombatHealth>();
            if (!isActiveAndEnabled || (useValleyControls ? SkillWindow.BlocksMovementInput : SkillWindow.BlocksGameplayInput) || (health&&health.Dead) || IsKnockedBack || IsMantling || BarkMovementLocked) return false;
            // 대시는 현재 자세를 유지합니다. 앉기 키를 떼기 전까지 낮은 몸통과 자세로 이동합니다.
            if (Time.time < nextDash) return false;
            // 대시가 실제 발동할 때 타격 슬로만 해제합니다. 재발동 시각은 유지합니다.
            CombatFeedback.CancelGlobalHitSlow();
            CancelMeleeApproach();
            dashDirection = MoveDirection.sqrMagnitude > .01f ? MoveDirection.normalized : Facing;
            if(attackCombo)attackCombo.CancelForDash();
            var feedback=GetComponent<CombatFeedback>();if(feedback)feedback.CancelHitStop();
            GameAudio.Play("Roll",transform.position,.75f);
            dashUntil = Time.time + dashDuration;
            dashInvulnerableUntil = Time.time + Mathf.Max(0, dashInvulnerabilityDuration);
            nextDash = Time.time + dashCooldown; Dashed?.Invoke(); return true;
        }
        bool StandForAction()
        {
            // 머리 위 공간을 먼저 확인하고, 앉기 키를 계속 눌러도 바로 다시 앉지 않게 합니다.
            if (Crouching && !SetCrouching(false)) return false;
            suppressCrouchUntilRelease = true;
            return true;
        }
        public void Face(Vector3 direction) {
            // 앞발을 짚은 동안 조준 입력이 바뀌어도 몸이 접촉점에서 비틀리지 않습니다.
            if (IsMantling || BarkMovementLocked || attackCombo&&attackCombo.LocksFacing) return;
            FaceForAttack(direction);
        }
        // 타격 시점에는 전투 코드가 판정과 동일한 방향으로 맞춥니다.
        internal void FaceForAttack(Vector3 direction) {
            direction.y = 0; if (direction.sqrMagnitude < .001f) return;
            Facing = direction.normalized;
            // 활 조준 보정은 몸 전체에 적용하여 상체와 골반이 과하게 비틀리지 않게 합니다.
            if (visualRoot) visualRoot.rotation = Quaternion.LookRotation(Facing) * Quaternion.Euler(0, visualYawOffset + (attackCombo ? attackCombo.VisualYawOffset : 0), 0);
        }
        public bool SetCrouching(bool value) {
            // 공격 중 자세 잠금은 유지하고, 대시로 공격을 취소한 뒤에는 앉기 입력을 그대로 받습니다.
            if (AttackPostureLocked || BarkMovementLocked) return false;
            if (value == Crouching) return true;
            // 머리 위가 막혀 있으면 일어나지 않습니다.
            if (!value) {
                var top = transform.TransformPoint(standingCenter + Vector3.up * (standingHeight / 2 - capsule.radius));
                if (Physics.CheckCapsule(top - Vector3.up * standingHeight * .4f, top, capsule.radius * .9f, groundMask, QueryTriggerInteraction.Ignore)) return false;
            }
            Crouching = value; capsule.height = standingHeight * (value ? .6f : 1);
            capsule.center = standingCenter - Vector3.up * (standingHeight - capsule.height) / 2;
            if (visualRoot) {
                visualRoot.localScale = Vector3.Scale(visualScale, new Vector3(1, value ? .65f : 1, 1));
                visualRoot.localPosition = visualPosition - Vector3.up * (value ? standingHeight * .16f : 0);
            }
            return true;
        }
        // 벽의 수평 방향만 사용하여 이동이 위쪽 속도로 바뀌지 않도록 합니다.
        void RememberWall(Vector3 normal) {
            if (Mathf.Abs(normal.y) >= GroundNormalY) return;
            normal.y = 0;
            if (normal.sqrMagnitude > .001f) wallNormals.Add(normal.normalized);
        }
        void OnCollisionEnter(Collision collision) { RememberContacts(collision); }
        void OnCollisionStay(Collision collision) { RememberContacts(collision); }
        void RememberContacts(Collision collision) {
            // 이미 벽에 붙어 있을 때도 다음 물리 프레임에서 밀어붙이지 않습니다.
            for (int i = 0; i < collision.contactCount; i++) RememberWall(collision.GetContact(i).normal);
        }
        Vector3 LimitWallMovement(Vector3 horizontal) {
            // 실제 몸통으로 이동 구간을 검사하므로 웅크리기와 대시에도 대응합니다.
            for (int pass = 0; pass < 3 && horizontal.sqrMagnitude > .0001f; pass++) {
                var hits = body.SweepTestAll(horizontal.normalized,
                    horizontal.magnitude * Time.fixedDeltaTime + .02f, QueryTriggerInteraction.Ignore);
                foreach (var hit in hits) {
                    if (!hit.collider || hit.collider.attachedRigidbody == body ||
                        Physics.GetIgnoreLayerCollision(gameObject.layer, hit.collider.gameObject.layer) ||
                        Physics.GetIgnoreCollision(capsule, hit.collider)) continue;
                    RememberWall(hit.normal);
                }
                var before = horizontal;
                foreach (var normal in wallNormals) {
                    float intoWall = Vector3.Dot(horizontal, normal);
                    if (intoWall < 0) horizontal -= normal * intoWall;
                }
                if ((before - horizontal).sqrMagnitude < .000001f) break;
            }
            // 여러 벽이 만나는 모서리에서는 다른 벽 안쪽으로 다시 밀리지 않게 멈춥니다.
            foreach (var normal in wallNormals)
                if (Vector3.Dot(horizontal, normal) < -.001f) { horizontal = Vector3.zero; break; }
            wallNormals.Clear();
            return horizontal;
        }
        bool IsGroundCollider(Collider candidate) {
            // Default 레이어의 구조물도 받치지만 자신과 전투 캐릭터는 발판으로 사용하지 않습니다.
            return candidate && candidate.attachedRigidbody != body &&
                !candidate.transform.IsChildOf(transform) && !candidate.GetComponentInParent<CombatHealth>() &&
                !Physics.GetIgnoreLayerCollision(gameObject.layer, candidate.gameObject.layer) &&
                !Physics.GetIgnoreCollision(capsule, candidate);
        }
        bool CheckGround(Vector3 origin) {
            // 경사 이동과 외부 넉백의 접지 여부를 지면 법선으로 확인합니다.
            GroundNormal = Vector3.up;
            // 가까운 옆면이 먼저 검출되어도 그 아래의 평평한 지지면을 계속 확인합니다.
            foreach (var hit in Physics.SphereCastAll(origin, capsule.radius * .85f, Vector3.down,
                .22f, groundMask.value | 1, QueryTriggerInteraction.Ignore))
                if (hit.normal.y > GroundNormalY && IsGroundCollider(hit.collider) &&
                    Vector3.Dot(body.linearVelocity, hit.normal) < .6f) {
                    GroundNormal = hit.normal;
                    return true;
                }
            return false;
        }
        void FixedUpdate() {
            if (!useValleyControls) { StepCampaignMovement(); return; }
            if (!ValleyNetworkRules.Local(this) || body.isKinematic) return;
            // 캡슐 하단에서 지면을 검사하고 수직 벽은 바닥에서 제외합니다.
            var b = capsule.bounds;
            var origin = new Vector3(b.center.x, b.min.y + capsule.radius + .08f, b.center.z);
            Grounded = CheckGround(origin);
            // 입력만 지우면 경사·얼음의 잔속도가 남을 수 있으므로 물리 이동도 함께 멈춥니다.
            if (BarkMovementLocked)
            {
                MoveInput = Vector2.zero;
                wallNormals.Clear();
                body.linearVelocity = Vector3.zero;
                return;
            }
            if(UpdateMantle())return;
            var travelDirection = IsDashing ? dashDirection : MoveDirection;
            var horizontal = travelDirection * (IsDashing ? dashSpeed : moveSpeed * (IsSprinting ? 1 : walkSpeedMultiplier) * (Crouching ? .5f : 1));
            if(!IsDashing){horizontal*=MovementSlowMultiplier;if(TryGetComponent<RelicCombatEffects>(out var relicEffects))horizontal*=relicEffects.MovementMultiplier;}
            if (TryGetComponent<BubbleDebuff>(out var bubbleDebuff))
                horizontal *= IsDashing ? bubbleDebuff.RollMultiplier : bubbleDebuff.MoveMultiplier;
            if(Grounded&&!IsDashing&&!IsKnockedBack&&!AttackMovementLocked)
                horizontal=WinterIcePatch.ApplySurface(new Vector3(b.center.x,b.min.y,b.center.z),body.linearVelocity,horizontal,Time.fixedDeltaTime);
            if (AttackMovementLocked) horizontal = Vector3.zero;
            if(IsKnockedBack)horizontal=knockbackVelocity*Mathf.Clamp01((knockbackUntil-Time.time)/knockbackDuration);
            horizontal=ResolveMeleeApproach(horizontal);
            if (attackCombo && attackCombo.HeavyRunning && !IsKnockedBack && Grounded)
            {
                // 강공격 전진도 기존 물리 이동과 벽·지면 검사를 거칩니다.
                horizontal = attackCombo.HeavyLungeVelocity;
                float travel = horizontal.magnitude * Time.fixedDeltaTime;
                if (travel > 0 && (!HeavyLungePathClear(horizontal.normalized, travel)
                    || !ApproachSupported(horizontal.normalized, travel))) horizontal = Vector3.zero;
            }
            float stepLift = ResolveStep(horizontal);
            horizontal = LimitWallMovement(horizontal);
            var velocity = new Vector3(horizontal.x, body.linearVelocity.y, horizontal.z);
            // 완만한 경사는 접선 방향으로 이동하여 오르막의 감속과 내리막의 들뜸을 줄입니다.
            if (Grounded && !IsKnockedBack && !(waterMovement && waterMovement.Submerged))
                velocity = Vector3.ProjectOnPlane(horizontal, GroundNormal).normalized * horizontal.magnitude;
            if (stepLift > 0) velocity.y = stepLift;
            if(waterMovement && waterMovement.Submerged) velocity=waterMovement.ResolveVelocity(velocity);
            body.linearVelocity = velocity;
            if (!IsKnockedBack && !(attackCombo && attackCombo.IsAttacking)) Face(travelDirection);
            if (body.position.y < -12) Respawn();
        }
        public void Respawn() { CancelMeleeApproach();if(waterMovement)waterMovement.Leave(); dashInvulnerableUntil=0;movementSlowUntil=0;knockbackUntil=0;wallNormals.Clear(); ClearJumpInput(); body.position = spawn; body.linearVelocity = Vector3.zero; }
        public void SetRespawnPoint(Vector3 point) { spawn = point; }
        // 원격 몸체의 걷기·대시 연출만 갱신하고 물리는 소유자에서 실행합니다.
        public void ApplyNetworkPose(Vector3 facing, Vector2 move, Vector3 velocity, int flags, float cooldown)
        {
            replicatedVelocity = velocity;
            MoveInput = move; Grounded = (flags & 1) != 0; SetCrouching((flags & 4) != 0);
            bool wasDashing = IsDashing; dashDirection = facing; dashUntil = (flags & 2) != 0 ? Time.time + .1f : 0;
            dashInvulnerableUntil = dashUntil; nextDash = Time.time + cooldown;
            if (!wasDashing && IsDashing) { if (attackCombo) attackCombo.CancelForDash(); Dashed?.Invoke(); }
            FaceForAttack(facing);
        }
        public void StopForAttack()
        {
            dashUntil = 0; MoveInput = Vector2.zero; ClearJumpInput();
            if (body && !body.isKinematic) body.linearVelocity = new Vector3(0, body.linearVelocity.y, 0);
        }
        internal void StopForBarkPose(ShibaParticleAnimation pose)
        {
            if (!useValleyControls) return;
            barkPose = pose;
            CancelMeleeApproach();
            StopForAttack();
        }
        void ClearJumpInput() {
            if (!useValleyControls) { jumpHeld = jumping = jumpReleased = false; jumpBuffer = 0; lastGrounded = -10; return; }
            SprintHeld = false; stepExpires = 0; CancelMantle(); ReleaseJump();
        }
        void OnDisable() { barkPose=null;CancelMeleeApproach();dashInvulnerableUntil=0;movementSlowUntil=0;knockbackUntil=0;wallNormals.Clear(); MoveInput = Vector2.zero; ClearJumpInput(); }
    }
}

