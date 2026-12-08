using UnityEngine;

namespace DogLife
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerMotor), typeof(Rigidbody), typeof(CapsuleCollider))]
    [DefaultExecutionOrder(300)]
    public sealed class PlayerSpiritVisual : MonoBehaviour
    {
        [SerializeField] MeshRenderer particleBody;
        [SerializeField] SpriteRenderer groundShadow;
        [SerializeField] ParticleSystem sparks;
        [SerializeField] SpiritGroundPulse groundPulse;
        [SerializeField] ValleyWhirlwindPreview whirlwindPreview;
        [SerializeField, Tooltip("SpringValley 솔로 테스트에서 저장된 캐릭터 대신 씬에 연결한 메시·재질·뼈대를 사용합니다.")]
        bool useSceneAppearance;
        [SerializeField, Tooltip("정령 활의 장전·비행에 함께 사용하는 화살 프리팹")]
        BowFlightVisual arrowVisual;
        internal BowFlightVisual ArrowVisual => arrowVisual;

        PlayerMotor motor;
        Rigidbody body;
        CapsuleCollider capsule;
        BasicWeaponCombat combat;
        CombatFeedback feedback;
        PlayerInventory inventory;
        CombatHealth health;
        ShibaParticleAnimation shibaAnimation;
        ValleyPotionUse potionUse;
        SoloPlayerCorpse soloCorpse;
        MaterialPropertyBlock particleProperties;
        Material swordSweep;
        SpiritFlyingSword flyingSword;
        ValleySplitBlades splitBlades;
        static readonly int Motion = Shader.PropertyToID("_Motion");
        static readonly int Response = Shader.PropertyToID("_Response");
        static readonly int Glide = Shader.PropertyToID("_Glide");
        static readonly int DashPath = Shader.PropertyToID("_DashPath");
        static readonly int DashSurfaceHidden = Shader.PropertyToID("_DashSurfaceHidden");
        static readonly int StrikePath = Shader.PropertyToID("_StrikePath");
        static readonly int HitFlash = Shader.PropertyToID("_HitFlash");
        const float StrikeHold = .055f, StrikeReturn = .24f;
        const float GatherDuration = .60f;
        Bounds restingBounds;
        Vector3 dashOrigin;
        Vector3 dashCarryVelocity;
        float dashStarted = float.NegativeInfinity, dashEnds, airborne;
        // 실제 대쉬 종료 후 짧게만 기다려 카메라 추적을 먼저 재개합니다.
        public bool HoldCameraForSpirit => isActiveAndEnabled && !(health && health.Dead)
            && dashCarryVelocity.sqrMagnitude < .04f
            && !float.IsNegativeInfinity(dashStarted) && Time.time < dashEnds + GatherDuration * .35f;
        Vector3 lastPosition, smoothVelocity, strikeDirection, trailAnchor;
        float strikeTime = float.NegativeInfinity;
        float strikeDistance, windup, deathFade;
        bool boundsExpanded;
        int groundLayers;

        void Awake()
        {
            particleProperties = new MaterialPropertyBlock();
            // 씬 테스트용 외형만 고정하며, 다른 씬과 멀티 플레이는 저장된 캐릭터를 사용합니다.
            bool sceneAppearance = useSceneAppearance && !ValleyNetworkRules.Active
                && gameObject.scene.path == "Assets/Scenes/SpringValley/SpringValley.unity";
            if (!sceneAppearance) ValleyCharacterProfile.ApplySaved(particleBody, particleProperties);
            restingBounds = particleBody.localBounds;
            motor = GetComponent<PlayerMotor>();
            splitBlades = GetComponent<ValleySplitBlades>();
            body = GetComponent<Rigidbody>();
            capsule = GetComponent<CapsuleCollider>();
            combat = GetComponent<BasicWeaponCombat>();
            feedback = GetComponent<CombatFeedback>();
            inventory = GetComponent<PlayerInventory>();
            health = GetComponent<CombatHealth>();
            shibaAnimation = GetComponent<ShibaParticleAnimation>();
            potionUse = GetComponent<ValleyPotionUse>();
            soloCorpse = GetComponent<SoloPlayerCorpse>();
            groundLayers = motor.groundMask.value | 1;
        }

        void OnEnable()
        {
            lastPosition = transform.position;
            trailAnchor = lastPosition;
            windup = 0;
            strikeTime = float.NegativeInfinity;
            smoothVelocity = Vector3.zero;
            deathFade = 0;
            combat.StrikePerformed += OnStrike;
            if (feedback) feedback.OutgoingContact += OnContact;
            inventory.Changed += HideHeldModel;
            HideHeldModel();
            particleBody.enabled = true;
            airborne = 0;
            motor.Dashed += OnDash;
        }

        internal void ApplyCharacter(int kind, Color color)
        {
            particleProperties ??= new MaterialPropertyBlock();
            ValleyCharacterCatalog.Shared.Apply(particleBody, kind, color, particleProperties);
        }

        void OnDisable()
        {
            if (combat.SpiritBow) combat.Cancel();
            combat.HideEquippedSpiritBow();
            combat.HideEquippedSpiritAxe();
            if (potionUse) potionUse.Deselect();
            StowSword();
            motor.Dashed -= OnDash;
            EndDashVisual();
            combat.StrikePerformed -= OnStrike;
            if (feedback) feedback.OutgoingContact -= OnContact;
            inventory.Changed -= HideHeldModel;
            particleBody.enabled = false;
            groundShadow.enabled = false;
            sparks.Clear();
        }

        void HideHeldModel()
        {
            if (!inventory.EquippedWeapon || inventory.EquippedWeapon.weaponCategory != InventoryWeapon.WeaponCategory.Sword)
                StowSword();
            // Keep the equipment object and its sockets available to projectile and inventory logic.
            var held = inventory.EquippedVisual;
            if (!held) return;
            foreach (var renderer in held.GetComponentsInChildren<Renderer>(true))
                renderer.forceRenderingOff = true;
        }

        void OnDash()
        {
            StowSword();
            strikeTime = float.NegativeInfinity;
            windup = 0;
            var bounds = capsule.bounds;
            dashOrigin = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            // 달리던 속도를 시각 효과에 이어 받아 출발점에 몸이 멈춰 보이지 않게 합니다.
            dashCarryVelocity = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
            dashStarted = Time.time;
            dashEnds = dashStarted + motor.dashDuration;
        }

        void EndDashVisual()
        {
            dashStarted = float.NegativeInfinity;
            particleBody.localBounds = restingBounds;
            boundsExpanded = false;
        }

        Vector4 UpdateDashPath(Vector3 feet, out float scatter)
        {
            scatter = 0;
            if (float.IsNegativeInfinity(dashStarted)) return Vector4.zero;
            float now = Time.time;
            if (!motor.IsDashing) dashEnds = Mathf.Min(dashEnds, now);
            // 이동 종료와 시각 효과를 분리해 출발도 도착과 같은 시간 동안 부위별로 해체합니다.
            float gatherStarts = Mathf.Max(dashEnds, dashStarted + GatherDuration);
            float gather = Mathf.Clamp01((now - gatherStarts) / GatherDuration);
            if (gather >= 1 || health && health.Dead)
            {
                EndDashVisual();
                return Vector4.zero;
            }

            float release = Mathf.SmoothStep(0, 1, (now - dashStarted) / GatherDuration);
            scatter = release * (1 - Mathf.SmoothStep(0, 1, gather));
            // Follow the actual dash through collisions and height changes. Continuing to walk
            // during recovery draws the last grains into the player's current position.
            var travelled = feet - dashOrigin;
            var carry = dashCarryVelocity * Mathf.Min(now - dashStarted, GatherDuration);
            travelled -= Vector3.ClampMagnitude(carry, travelled.magnitude * .65f);
            var path = particleBody.transform.InverseTransformVector(travelled);
            // 음수 구간은 출발·상승, 양수 구간은 도착·하강입니다.
            float flight = now < gatherStarts
                ? Mathf.Clamp01((now - dashStarted) / GatherDuration) - 1f
                : gather;
            return new Vector4(path.x, path.y, path.z, flight);
        }

        void OnStrike(Vector3 direction, float meleeReach)
        {
            if (combat.HeavyRunning || combat.GuidedSword || combat.GuidedAxe || combat.SpiritBow) return;
            if (!motor.IsDashing && !float.IsNegativeInfinity(dashStarted)) EndDashVisual();
            strikeDirection = direction.normalized;
            strikeTime = Time.time;
            windup = 0;
            float reach = meleeReach > 0 ? Mathf.Min(3f, meleeReach) : 1.48f;
            strikeDistance = LimitTravel(strikeDirection, reach, meleeReach > 0);
        }

        float LimitTravel(Vector3 direction, float reach, bool showContact)
        {
            // Only the surface effect uses this cast. Combat owns damage and movement.
            if (!Physics.SphereCast(capsule.bounds.center, .12f, direction, out var hit,
                reach + .3f, groundLayers, QueryTriggerInteraction.Ignore)
                || hit.collider.GetComponentInParent<CombatHealth>()) return reach;
            if (showContact) EmitSparks(hit.point, hit.normal);
            return Mathf.Clamp(hit.distance - .18f, 0, reach);
        }

        internal Material GrainMaterial => sparks.GetComponent<ParticleSystemRenderer>().sharedMaterial;
        internal Vector3 SwordCentre => capsule.bounds.center;
        internal Vector3 SwordFacing => motor.Facing;
        internal Vector3 RestingSwordFacing => splitBlades ? splitBlades.MouseHeading : SwordFacing;
        internal float RestingSwordSize => splitBlades ? splitBlades.EquippedSize : 1;
        internal float SwordFloor => capsule.bounds.min.y;

        internal SpiritSwordCut Cut(Vector3 direction, float reach, int stage, bool second)
            => new SpiritSwordCut(capsule.bounds, direction, reach, stage, second);

        bool EnsureSword()
        {
            if (!flyingSword)
            {
                var prefab = Resources.Load<GameObject>("VFX/SpiritFlyingSword");
                if (!prefab) return false;
                flyingSword = Instantiate(prefab, transform).GetComponent<SpiritFlyingSword>();
            }
            return flyingSword;
        }

        internal void PrepareSword(float reach, int stage, float windupTime)
        {
            if (!EnsureSword()) return;
            flyingSword.Prepare(this, reach, stage, windupTime);
        }

        // 강공격도 장착 중인 검을 그대로 사용합니다.
        internal SpiritFlyingSword AcquireHeavySword()
        {
            if (!EnsureSword()) return null;
            flyingSword.ShowEquipped(this);
            flyingSword.BeginHeavyPose();
            return flyingSword;
        }

        void UpdateEquippedWeapons()
        {
            // 공격에 쓰던 프리팹 한 개를 대기 중에도 재사용하며 교체·해제·사망 때 숨깁니다.
            var equipped = inventory.EquippedWeapon;
            bool showSword = equipped && equipped.weaponCategory == InventoryWeapon.WeaponCategory.Sword
                && !(shibaAnimation && shibaAnimation.IsBambooShoving)
                && !(whirlwindPreview && whirlwindPreview.IsPlaying)
                && !(splitBlades && splitBlades.OwnsSwordVisual)
                && !(potionUse && potionUse.IsHolding)
                && combat.isActiveAndEnabled && motor.isActiveAndEnabled
                && !motor.IsDashing && !motor.IsKnockedBack && !(health && health.Dead);
            if (showSword && EnsureSword()) flyingSword.ShowEquipped(this);
            else StowSword();
            combat.UpdateEquippedSpiritBow(this);
            combat.UpdateEquippedSpiritAxe(this);
        }

        internal void StowSword()
        {
            if (flyingSword) flyingSword.Stow();
        }

        internal void ReleaseSword()
        {
            if (flyingSword) flyingSword.Release();
        }

        // 생성한 리본의 실제 곡선과 단면을 PlayerWeapons의 판정에서도 사용합니다.
        internal static bool TryDrawSword(Component wielder, InventoryWeapon weapon, LineRenderer arc, int step, bool guided = false)
        {
            if (weapon.weaponCategory != InventoryWeapon.WeaponCategory.Sword ||
                !wielder.TryGetComponent<PlayerSpiritVisual>(out var spirit) || !spirit.isActiveAndEnabled)
                return false;
            if (!spirit.swordSweep) spirit.swordSweep = Resources.Load<Material>("VFX/SpiritSwordSweep");
            if (!spirit.swordSweep || arc.positionCount < 2) return false;

            var ribbon = SpiritSwordRibbon.Play(spirit, spirit.sparks, spirit.swordSweep, arc, step, guided);
            if (guided && spirit.flyingSword)
            {
                spirit.combat.GetFollowingSwordCut(out int next, out bool second, out float untilHit);
                spirit.flyingSword.Trace(ribbon, next, second, untilHit);
            }
            return true;
        }

        float lastFinisherFlash = float.NegativeInfinity;

        // 기존 영혼 입자를 재사용하며 바닥이 있을 때만 얇은 파동을 만듭니다.
        internal void EmitSwordGroundPulse(Vector3 tip, float radius)
        {
            if (motor.IsDashing || health && health.Dead) return;
            // 검 끝이 바닥 아래로 내려가도 플레이어 발 높이 위에서 지면을 찾습니다.
            var probe = tip;
            probe.y = Mathf.Max(tip.y, capsule.bounds.min.y) + 1f;
            if (!Physics.Raycast(probe, Vector3.down, out var floor,
                4f, groundLayers, QueryTriggerInteraction.Ignore)) return;
            var centre = floor.point + floor.normal * .14f;
            if (groundPulse) groundPulse.Play(floor.point, floor.normal, radius);
            var axis = Vector3.Cross(floor.normal, motor.Facing).normalized;
            if (axis.sqrMagnitude < .01f) axis = Vector3.Cross(floor.normal, Vector3.right).normalized;
            var other = Vector3.Cross(floor.normal, axis).normalized;
            sparks.Emit(new ParticleSystem.EmitParams {
                position = centre, velocity = Vector3.zero, startSize = .34f,
                startLifetime = .09f, startColor = new Color(1f,.91f,.69f)
            }, 1);
            // 짧게 끊어진 동심 파동이 0.28초 동안 바닥을 따라 퍼집니다.
            for (int i = 0; i < 56; i++)
            {
                if (i % 14 >= 11) continue;
                float angle = i * Mathf.PI * 2f / 56f;
                var radial = axis * Mathf.Cos(angle) + other * Mathf.Sin(angle);
                sparks.Emit(new ParticleSystem.EmitParams {
                    position = centre + radial * radius * .12f,
                    // 미세한 상승 속도로 짧은 수명 동안 중력에 묻히지 않게 합니다.
                    velocity = radial * radius * 3f + floor.normal * .25f,
                    startLifetime = Random.Range(.18f,.32f), startSize = Random.Range(.025f,.055f),
                    startColor = new Color(1f,.79f,.47f,.7f)
                }, 1);
            }
            for (int i = 0; i < 24; i++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                var radial = axis * Mathf.Cos(angle) + other * Mathf.Sin(angle);
                sparks.Emit(new ParticleSystem.EmitParams {
                    position = centre + radial * Random.Range(.08f, radius * .35f),
                    velocity = floor.normal * Random.Range(.55f,1.4f) + radial * Random.Range(.4f,1.3f),
                    startLifetime = Random.Range(.18f,.30f), startSize = Random.Range(.035f,.08f),
                    startColor = new Color(1f,.86f,.49f)
                }, 1);
            }
        }

        // 기존 입자 시스템을 재사용해 검 끝으로 모이는 영혼 빛을 만듭니다.
        internal void EmitSwordCharge(Vector3 tip)
        {
            var offset = Random.onUnitSphere * Random.Range(.35f, .8f);
            sparks.Emit(new ParticleSystem.EmitParams {
                position = tip + offset, velocity = -offset / .12f,
                startLifetime = .12f, startSize = .045f,
                startColor = new Color(1f, .79f, .35f, .9f)
            }, 1);
        }

        void OnContact(Vector3 point, Vector3 direction)
        {
            EmitSparks(point, -direction.normalized);
            if (!combat.SpiritSwordFinisher || Time.time - lastFinisherFlash < .10f) return;
            lastFinisherFlash = Time.time;
            // 실제 명중한 곳에서만 짧은 섬광과 부채꼴 파편을 방출합니다.
            sparks.Emit(new ParticleSystem.EmitParams {
                position = point, velocity = Vector3.zero, startLifetime = .085f,
                startSize = .65f, startColor = new Color(1f, .96f, .77f)
            }, 1);
            var forward = direction.sqrMagnitude > .001f ? direction.normalized : motor.Facing;
            var side = Vector3.Cross(Vector3.up, forward).normalized;
            for (int i = 0; i < 42; i++)
            {
                float angle = Random.Range(-1.15f, 1.15f);
                var velocity = (forward * Mathf.Cos(angle) + side * Mathf.Sin(angle)) * Random.Range(2f, 5f)
                    + Vector3.up * Random.Range(.3f, 2f);
                sparks.Emit(new ParticleSystem.EmitParams {
                    position = point, velocity = velocity, startLifetime = Random.Range(.16f,.34f),
                    startSize = Random.Range(.04f,.10f),
                    startColor = Color.Lerp(new Color(1f,.55f,.09f),new Color(1f,.95f,.74f),Random.value)
                }, 1);
            }
        }

        void EmitSparks(Vector3 point, Vector3 normal)
        {
            for (int i = 0; i < 12; i++)
            {
                var velocity = normal * Random.Range(.6f, 1.7f) + Random.insideUnitSphere * 1.25f + Vector3.up * .36f;
                var particle = new ParticleSystem.EmitParams { position = point + normal * .035f, velocity = velocity };
                sparks.Emit(particle, 1);
            }
        }

        void LateUpdate()
        {
            var bounds = capsule.bounds;
            var feetCenter = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            if ((transform.position - lastPosition).sqrMagnitude > 9f)
            {
                EndDashVisual();
                smoothVelocity = Vector3.zero;
                trailAnchor = feetCenter;
                windup = 0;
                strikeTime = float.NegativeInfinity;
            }
            lastPosition = transform.position;
            var flatVelocity = Vector3.ProjectOnPlane(motor.LocomotionVelocity, Vector3.up);
            smoothVelocity = Vector3.Lerp(smoothVelocity, flatVelocity, 1f - Mathf.Exp(-Time.deltaTime * 16f));
            float speed = Mathf.Clamp01(smoothVelocity.magnitude / Mathf.Max(.1f, motor.moveSpeed));
            bool interrupted = motor.IsDashing || motor.IsKnockedBack || health && health.Dead;
            if (interrupted) strikeTime = float.NegativeInfinity;
            if (feedback && feedback.IsStopped && !float.IsNegativeInfinity(strikeTime))
                strikeTime = Mathf.Min(Time.time, strikeTime + Time.deltaTime);
            float age = Time.time - strikeTime;
            float recovery = Mathf.Clamp01((age - StrikeHold) / StrikeReturn);
            float preparation = interrupted || combat.GuidedSword || combat.GuidedAxe || combat.SpiritBow || age < .025f ? 0 : combat.StrikePreparation;
            if (preparation > 0)
                windup = Mathf.Max(windup, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.18f, .91f, preparation)));
            else
                windup = Mathf.MoveTowards(windup, 0, Time.deltaTime * 12f);
            // Launch on the actual strike frame. Keep a few grains at the caster's position.
            float extension = (1 - Mathf.SmoothStep(0, 1, recovery)) * (1 - windup);
            var position = feetCenter - motor.Facing * (.075f * windup);
            if (health && health.Dead) deathFade = shibaAnimation ? shibaAnimation.DeathFade
                : Mathf.MoveTowards(deathFade, 1, Time.unscaledDeltaTime * .9f);
            else deathFade = 0;
            // 솔로 조사 가능한 시체는 사망 자세만 유지하고 소멸시키지 않습니다.
            if (soloCorpse && soloCorpse.Available) deathFade = 0;
            var motion = particleBody.transform.parent;
            motion.position = position;
            var facing = Vector3.ProjectOnPlane(motor.Facing, Vector3.up);
            if (facing.sqrMagnitude > .001f)
            {
                motion.rotation = Quaternion.Slerp(motion.rotation, Quaternion.LookRotation(facing),
                    1f - Mathf.Exp(-14f * Time.deltaTime));
            }
            // Let the crest follow the body's displacement after a turn, stop or strike.
            trailAnchor = Vector3.Lerp(trailAnchor, position, 1f - Mathf.Exp(-6.5f * Time.deltaTime));
            var lag = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(trailAnchor - position, Vector3.up), .46f);
            var localLag = motion.InverseTransformDirection(lag);
            float size = 1f - .24f * deathFade;
            // 실제 웅크리기 동작이 있으면 모델을 추가로 납작하게 만들지 않습니다.
            motion.localScale = new Vector3(size, size * (motor.Crouching && !shibaAnimation ? .66f : 1), size);

            airborne = Mathf.MoveTowards(airborne, motor.Grounded ? 0f : 1f, Time.deltaTime * 8f);
            var dashPath = UpdateDashPath(feetCenter, out var scatter);
            scatter *= 1 - windup;
            var localVelocity = motion.InverseTransformDirection(smoothVelocity);
            var glide = Vector3.ClampMagnitude(localVelocity / Mathf.Max(.1f, motor.moveSpeed), 1f);
            var dashDirection = motion.InverseTransformDirection(motor.DashDirection);
            particleBody.GetPropertyBlock(particleProperties);
            // 몸을 숨기지 않고 표면과 털에 동일한 짧은 피격 섬광을 전달합니다.
            particleProperties.SetFloat(HitFlash, health ? health.BodyHitFlash : 0);
            // 흩어지는 양에 맞춰 표면을 해체하고, 모일 때 같은 순서로 복원합니다.
            particleProperties.SetFloat(DashSurfaceHidden,
                scatter);
            if(shibaAnimation)shibaAnimation.Advance(particleProperties,localVelocity,motor.Grounded,
                motor.Crouching,motor.IsDashing,combat.IsAttacking||combat.IsCharging||(potionUse&&potionUse.IsDrinking),health&&health.Dead);
            var reach = extension > 0
                ? particleBody.transform.InverseTransformVector(strikeDirection * strikeDistance) : Vector3.zero;
            UpdateEffectBounds(dashPath, scatter, reach, extension);
            // Negative while the leading grains arrive, positive while the tail is returning.
            float strikePhase = age < StrikeHold ? age / StrikeHold - 1 : recovery;
            particleProperties.SetVector(StrikePath, new Vector4(reach.x, reach.y, reach.z, strikePhase));
            particleProperties.SetVector(Motion, new Vector4(speed, extension, scatter, deathFade));
            particleProperties.SetVector(Glide, new Vector4(glide.x, glide.z, dashDirection.x, dashDirection.z));
            particleProperties.SetVector(DashPath, dashPath);
            particleProperties.SetVector(Response, new Vector4(windup, airborne, localLag.x, localLag.z));
            particleBody.SetPropertyBlock(particleProperties);
            UpdateShadow(position + Vector3.up * .62f, scatter);
            UpdateEquippedWeapons();
            if (potionUse) potionUse.UpdatePresentation();
        }

        void UpdateEffectBounds(Vector3 dashPath, float scatter, Vector3 reach, float extension)
        {
            if (scatter <= 0 && extension <= 0)
            {
                if (boundsExpanded) particleBody.localBounds = restingBounds;
                boundsExpanded = false;
                return;
            }
            var bounds = restingBounds;
            bounds.Encapsulate(restingBounds.min - dashPath * scatter);
            bounds.Encapsulate(restingBounds.max - dashPath * scatter);
            bounds.Encapsulate(restingBounds.min + reach * extension);
            bounds.Encapsulate(restingBounds.max + reach * extension);
            // 넓게 퍼지는 영혼 입자가 화면 가장자리에서 잘리지 않도록 여유를 줍니다.
            bounds.Expand(scatter * 3.2f);
            particleBody.localBounds = bounds;
            boundsExpanded = true;
        }

        void UpdateShadow(Vector3 position, float scatter)
        {
            var start = position + Vector3.up * .35f;
            if (!Physics.Raycast(start, Vector3.down, out var ground, 9f, groundLayers, QueryTriggerInteraction.Ignore)
                || ground.normal.y < .45f)
            {
                groundShadow.enabled = false;
                return;
            }
            float height = Mathf.Max(0, ground.distance - .35f);
            groundShadow.enabled = true;
            groundShadow.transform.SetPositionAndRotation(ground.point + ground.normal * .025f,
                Quaternion.LookRotation(-ground.normal, Vector3.ProjectOnPlane(particleBody.transform.forward, ground.normal)));
            float scale = Mathf.Lerp(1f, .51f, Mathf.InverseLerp(.6f, 5, height));
            groundShadow.transform.localScale = new Vector3(scale * 1.10f, scale * 1.10f, 1);
            groundShadow.color = new Color(.105f, .071f, .054f,
                Mathf.Lerp(.49f, .10f, Mathf.InverseLerp(.6f, 6, height)) * (1 - deathFade) * (1 - .65f * scatter));
        }
    }
}


