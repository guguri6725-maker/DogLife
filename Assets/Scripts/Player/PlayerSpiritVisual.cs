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

        PlayerMotor motor;
        Rigidbody body;
        CapsuleCollider capsule;
        BasicWeaponCombat combat;
        CombatFeedback feedback;
        PlayerInventory inventory;
        CombatHealth health;
        MaterialPropertyBlock particleProperties;
        Material swordSweep;
        SpiritFlyingSword flyingSword;
        static readonly int Motion = Shader.PropertyToID("_Motion");
        static readonly int Response = Shader.PropertyToID("_Response");
        static readonly int Glide = Shader.PropertyToID("_Glide");
        static readonly int DashPath = Shader.PropertyToID("_DashPath");
        static readonly int StrikePath = Shader.PropertyToID("_StrikePath");
        const float StrikeHold = .055f, StrikeReturn = .24f;
        const float GatherDuration = .34f;
        Bounds restingBounds;
        Vector3 dashOrigin;
        float dashStarted = float.NegativeInfinity, dashEnds, airborne;
        Vector3 lastPosition, smoothVelocity, strikeDirection, trailAnchor;
        float strikeTime = float.NegativeInfinity;
        float strikeDistance, windup, deathFade;
        bool boundsExpanded;
        int groundLayers;

        void Awake()
        {
            restingBounds = particleBody.localBounds;
            motor = GetComponent<PlayerMotor>();
            body = GetComponent<Rigidbody>();
            capsule = GetComponent<CapsuleCollider>();
            combat = GetComponent<BasicWeaponCombat>();
            feedback = GetComponent<CombatFeedback>();
            inventory = GetComponent<PlayerInventory>();
            health = GetComponent<CombatHealth>();
            groundLayers = motor.groundMask.value | 1;
        }

        void OnEnable()
        {
            particleProperties = new MaterialPropertyBlock();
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

        void OnDisable()
        {
            if (combat.SpiritBow) combat.Cancel();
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
            if (!combat.GuidedSword) StowSword();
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
            float gather = Mathf.Clamp01((now - dashEnds) / GatherDuration);
            if (gather >= 1 || health && health.Dead)
            {
                EndDashVisual();
                return Vector4.zero;
            }

            float releaseTime = Mathf.Clamp(motor.dashDuration * .29f, .02f, .07f);
            float release = Mathf.SmoothStep(0, 1, (Mathf.Min(now, dashEnds) - dashStarted) / releaseTime);
            scatter = release * (1 - Mathf.SmoothStep(0, 1, gather));
            // Follow the actual dash through collisions and height changes. Continuing to walk
            // during recovery draws the last grains into the player's current position.
            var travelled = Vector3.ClampMagnitude(feet - dashOrigin, 3f);
            var path = particleBody.transform.InverseTransformVector(travelled);
            return new Vector4(path.x, path.y, path.z, gather);
        }

        void OnStrike(Vector3 direction, float meleeReach)
        {
            if (combat.GuidedSword || combat.SpiritBow) return;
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
        internal float SwordFloor => capsule.bounds.min.y;

        internal SpiritSwordCut Cut(Vector3 direction, float reach, int stage, bool second)
            => new SpiritSwordCut(capsule.bounds, direction, reach, stage, second);

        internal void PrepareSword(float reach, int stage, float windupTime)
        {
            if (!flyingSword)
            {
                var prefab = Resources.Load<GameObject>("VFX/SpiritFlyingSword");
                if (!prefab) return;
                flyingSword = Instantiate(prefab, transform).GetComponent<SpiritFlyingSword>();
            }
            flyingSword.Prepare(this, reach, stage, windupTime);
        }

        internal void StowSword()
        {
            if (flyingSword) flyingSword.Stow();
        }

        internal void ReleaseSword()
        {
            if (flyingSword) flyingSword.Release();
        }

        // The line also defines the hit volume. Change only its rendering and sample its world-space arc.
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

        void OnContact(Vector3 point, Vector3 direction)
        {
            EmitSparks(point, -direction.normalized);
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
            var flatVelocity = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
            smoothVelocity = Vector3.Lerp(smoothVelocity, flatVelocity, 1f - Mathf.Exp(-Time.deltaTime * 16f));
            float speed = Mathf.Clamp01(smoothVelocity.magnitude / Mathf.Max(.1f, motor.moveSpeed));
            bool interrupted = motor.IsDashing || motor.IsKnockedBack || health && health.Dead;
            if (interrupted) strikeTime = float.NegativeInfinity;
            if (feedback && feedback.IsStopped && !float.IsNegativeInfinity(strikeTime))
                strikeTime = Mathf.Min(Time.time, strikeTime + Time.deltaTime);
            float age = Time.time - strikeTime;
            float recovery = Mathf.Clamp01((age - StrikeHold) / StrikeReturn);
            float preparation = interrupted || combat.GuidedSword || combat.SpiritBow || age < .025f ? 0 : combat.StrikePreparation;
            if (preparation > 0)
                windup = Mathf.Max(windup, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.18f, .91f, preparation)));
            else
                windup = Mathf.MoveTowards(windup, 0, Time.deltaTime * 12f);
            // Launch on the actual strike frame. Keep a few grains at the caster's position.
            float extension = (1 - Mathf.SmoothStep(0, 1, recovery)) * (1 - windup);
            var position = feetCenter - motor.Facing * (.075f * windup);
            if (health && health.Dead) deathFade = Mathf.MoveTowards(deathFade, 1, Time.unscaledDeltaTime * .9f);
            else deathFade = 0;
            var motion = particleBody.transform.parent;
            motion.position = position;
            var facing = Vector3.ProjectOnPlane(motor.Facing, Vector3.up);
            if (facing.sqrMagnitude > .001f)
                motion.rotation = Quaternion.Slerp(motion.rotation, Quaternion.LookRotation(facing),
                    1f - Mathf.Exp(-14f * Time.deltaTime));
            // Let the crest follow the body's displacement after a turn, stop or strike.
            trailAnchor = Vector3.Lerp(trailAnchor, position, 1f - Mathf.Exp(-6.5f * Time.deltaTime));
            var lag = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(trailAnchor - position, Vector3.up), .46f);
            var localLag = motion.InverseTransformDirection(lag);
            float size = 1f - .24f * deathFade;
            motion.localScale = new Vector3(size, size * (motor.Crouching ? .66f : 1), size);

            airborne = Mathf.MoveTowards(airborne, motor.Grounded ? 0f : 1f, Time.deltaTime * 8f);
            var dashPath = UpdateDashPath(feetCenter, out var scatter);
            scatter *= 1 - windup;
            var localVelocity = motion.InverseTransformDirection(smoothVelocity);
            var glide = Vector3.ClampMagnitude(localVelocity / Mathf.Max(.1f, motor.moveSpeed), 1f);
            var dashDirection = motion.InverseTransformDirection(motor.DashDirection);
            particleBody.GetPropertyBlock(particleProperties);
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


