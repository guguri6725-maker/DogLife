using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DogLife
{
    [DisallowMultipleComponent]
    public sealed class ValleySplitBlades : MonoBehaviour
    {
        [SerializeField, Min(.1f)] float splitInterval = 1f;
        [SerializeField, Range(.2f, 1)] float summonedSize = .55f;
        [SerializeField, Min(1)] float speed = 23, range = 45;
        [SerializeField, Min(0)] float degreesPerSecond = 22, damagePerBlade = 8;
        [SerializeField] GameObject swordPrefab;
        [SerializeField] Material trailMaterial;
        [SerializeField] ValleyWhirlwindPreview whirlwindPreview;
        [SerializeField, Tooltip("Point of the blade in the sword mesh's local coordinates.")]
        Vector3 meshTip;
        const int Capacity = 4;
        const double ShotInterval = .2;
        const float SplitRelease = .26f;
        const float Radius = .09f;
        static readonly Color ImpactColor = new Color(1, .73f, .4f);

        PlayerSpiritVisual spirit;
        PlayerWeapons weapons;
        BasicWeaponCombat basicAttack;
        CombatHealth health;
        ValleyPotionUse potion;
        ValleyNetworkActor actor;
        ValleyActiveSkills soloSkills;
        internal ValleyActiveSkills EquippedSkills => ValleyNetworkRules.Active
            ? (actor && actor.Ready ? actor.ActiveSkills : default)
            : soloSkills;
        readonly ValleySplitBladeVisual[] formation = new ValleySplitBladeVisual[Capacity];
        readonly Stack<ValleySplitBladeVisual> pool = new Stack<ValleySplitBladeVisual>();
        readonly List<Flight> flights = new List<Flight>();
        readonly List<PendingBlade> pending = new List<PendingBlade>(Capacity);
        readonly RaycastHit[] hitBuffer = new RaycastHit[32];
        MeshFilter model;
        Material[] resting, splitting;
        Material fadedBone;
        ParticleSystem embers;
        ValleySplitThread splitThread;
        float started, showEquippedAt, initialSize;
        int sounded;
        bool charging, awaitingVolley;
        internal bool OwnsSwordVisual => charging || (!basicAttack.IsAttacking && (pending.Count > 0 || Time.time < showEquippedAt));
        internal float EquippedSize => showEquippedAt > 0
            ? Mathf.SmoothStep(summonedSize, 1, (Time.time - showEquippedAt) / .28f) : 1;
        Vector3 MouseForward
        {
            get
            {
                if (weapons.aimCamera) return weapons.WeaponAimRay.direction;
                if (actor && actor.Ready && actor.AimForward.sqrMagnitude > .001f) return actor.AimForward;
                return weapons.AimDirection;
            }
        }
        internal Vector3 MouseHeading => HorizontalHeading(MouseForward);
        internal int ReadyCount => charging ? CountAt(Time.time - started) : 0;
        internal int CountAt(float elapsed) => Mathf.Clamp(1 + Mathf.FloorToInt(elapsed / splitInterval), 1, Capacity);

        sealed class Flight
        {
            public ValleySplitBladeVisual blade;
            public Vector3 position, direction, aimOffset;
            public float remaining, trailEnds;
            public CombatHealth target;
            public int volley, index;
            public bool hasHit;
            public Vector3 hitPoint, hitNormal;
        }

        struct PendingBlade
        {
            public Flight flight;
            public int corner;
            public double fireAt;
            public Vector3 point, forward;
        }

        static Vector3 HorizontalHeading(Vector3 direction)
        {
            direction.y = 0;
            return direction.sqrMagnitude > .000001f ? direction.normalized : Vector3.forward;
        }

        void Awake()
        {
            spirit = GetComponent<PlayerSpiritVisual>();
            weapons = GetComponent<PlayerWeapons>();
            health = GetComponent<CombatHealth>();
            basicAttack = GetComponent<BasicWeaponCombat>();
            potion = GetComponent<ValleyPotionUse>();
            actor = GetComponentInParent<ValleyNetworkActor>();
            if (!ValleyNetworkRules.Active) soloSkills = ValleyActiveSkills.Load(ValleyCharacterProfile.Load());
        }

        internal bool CanBegin()
        {
            if (EquippedSkills.SlotOf(ValleyActiveSkill.SplitBlades) < 0 || !isActiveAndEnabled || !spirit || !spirit.isActiveAndEnabled || !swordPrefab || health.Dead
                || gameObject.scene.name == "ValleyLobby" || basicAttack.IsAttacking || (potion && potion.IsHolding)
                || weapons.BarkCasting || (whirlwindPreview && whirlwindPreview.IsPlaying)) return false;
            if (ValleyNetworkRules.Active)
            {
                if (!actor || !actor.Ready || actor.ReturningToLobby) return false;
                return ValleyCharacterCatalog.Shared.characters[actor.CharacterKind].id == "shiba";
            }
            return true;
        }

        // Called by the weapon input owner so a firing click cannot also start a combo.
        internal bool HandleInput()
        {
            if (!isActiveAndEnabled || Time.timeScale <= 0 || ValleyInventory.BlocksInput || GameSettingsWindow.BlocksGameplayInput
                || EconomyWindow.BlocksInput || StoryBook.BlocksInput || BossCinematicUI.Hidden || SeasonLoadingScreen.IsLoading) return false;
            int slot = EquippedSkills.SlotOf(ValleyActiveSkill.SplitBlades);
            bool key = ValleyActiveSkills.Pressed(slot);
            if (awaitingVolley) return true;
            if (charging)
            {
                if (key || Input.GetMouseButtonDown(0))
                {
                    Ray ray = weapons.WeaponAimRay;
                    if (ValleyNetworkRules.Active)
                    {
                        awaitingVolley = true;
                        actor.FireSplitBlades(ray, ReadyCount);
                    }
                    else ShootRay(ray, ReadyCount);
                }
                return true;
            }
            if (!key || !CanBegin()) return false;
            Begin(0);
            if (ValleyNetworkRules.Active) actor.StartSplitBlades(slot);
            return true;
        }

        internal void Begin(float elapsed)
        {
            if (charging) return;
            initialSize = pending.Count > 0 ? summonedSize : EquippedSize;
            charging = true;
            started = Time.time - elapsed;
            sounded = CountAt(elapsed);
            spirit.StowSword();
            DrawFormation();
        }

        ValleySplitBladeVisual TakeBlade()
        {
            if (pool.Count > 0) return pool.Pop();
            if (!model)
            {
                model = swordPrefab.GetComponentInChildren<MeshFilter>(true);
                resting = model.GetComponent<MeshRenderer>().sharedMaterials;
                fadedBone = new Material(resting[0]);
                fadedBone.SetOverrideTag("RenderType", "Transparent");
                fadedBone.SetFloat("_Mode", 2);
                fadedBone.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                fadedBone.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                fadedBone.SetInt("_ZWrite", 0);
                fadedBone.EnableKeyword("_ALPHABLEND_ON");
                fadedBone.renderQueue = (int)RenderQueue.Transparent;
                splitting = (Material[])resting.Clone();
                splitting[0] = fadedBone;
            }
            return new ValleySplitBladeVisual(transform, model, meshTip, resting, splitting,
                trailMaterial ? trailMaterial : spirit.GrainMaterial);
        }

        Vector3 Corner(int index, Vector3 heading)
        {
            Vector3 topRight = SpiritFlyingSword.RestCentre(spirit, heading);
            Vector3 right = Vector3.Cross(Vector3.up, heading);
            Vector3 p = topRight;
            if (index == 1 || index == 2)
                p -= right * (2 * Vector3.Dot(topRight - spirit.SwordCentre, right));
            if (index >= 2)
            {
                p.y = Mathf.Max(spirit.SwordFloor + .38f, p.y - .85f);
                p -= heading * .52f;
            }
            return p;
        }

        void DrawFormation()
        {
            float age = Time.time - started;
            float settle = Mathf.SmoothStep(0, 1, age / .24f);
            float stage = Mathf.Clamp(age / splitInterval, 0, Capacity - 1);
            int parent = Mathf.FloorToInt(stage);
            float phase = stage - parent;
            Vector3 forward = MouseForward;
            Vector3 heading = HorizontalHeading(forward);
            var rotation = SpiritFlyingSword.RestPose(heading);
            // PlayerWeapons also receives the replicated world-space aim point on remote avatars.
            Vector3 point = weapons.AimPoint;
            Vector3 from = Corner(parent, heading), to = Corner(Mathf.Min(parent + 1, Capacity - 1), heading);
            Vector3 separation = (to - from).normalized;
            float gather = Mathf.SmoothStep(0, 1, phase / SplitRelease)
                * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(SplitRelease, .65f, phase)));
            for (int i = 0; i <= parent; i++)
            {
                formation[i] ??= TakeBlade();
                Vector3 position = Corner(i, heading);
                float compression = i == parent ? gather : 0;
                formation[i].SetSize(i == 0 ? Mathf.Lerp(initialSize, summonedSize, settle) : summonedSize);
                formation[i].Aim(position, ShotDirection(position, point, forward), rotation, i == 0 ? settle : 1);
                formation[i].Blur(compression * .85f, separation, false);
            }
            if (parent + 1 < Capacity && phase > SplitRelease)
            {
                float u = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(SplitRelease, 1, phase));
                Vector3 right = Vector3.Cross(Vector3.up, heading);
                Vector3 arc = parent == 2 ? -heading * .85f
                    : parent == 1 ? -right * .26f : Vector3.up * .28f;
                var child = formation[parent + 1] ??= TakeBlade();
                Vector3 position = Vector3.Lerp(from, to, u) + arc * (4 * u * (1 - u));
                child.SetSize(summonedSize);
                child.Aim(position, ShotDirection(position, point, forward), rotation);
                child.Blur(1 - u, separation, true);
                splitThread ??= new ValleySplitThread(transform, trailMaterial ? trailMaterial : spirit.GrainMaterial);
                var source = formation[parent];
                splitThread.Draw(Vector3.Lerp(source.Centre, source.Tip, .45f),
                    Vector3.Lerp(child.Centre, child.Tip, .45f), heading, u);
            }
            else splitThread?.Hide();
            if (parent + 1 > sounded)
            {
                sounded = parent + 1;
                for (int i = 0; i < 6; i++) spirit.EmitSwordCharge(formation[parent].Tip);
                GameAudio.Play("Synthesis_Material_Add", from, .34f, .85f + parent * .13f);
            }
        }

        internal void ResolveAim(Ray ray, out Vector3 point, out CombatHealth target)
        {
            point = ray.GetPoint(100);
            target = null;
            if (!FirstHit(ray, 100, 0, out var hit)) return;
            point = hit.point;
            var candidate = hit.collider.GetComponentInParent<CombatHealth>();
            if (ValleyNetworkRules.CanHit(candidate, this) && !candidate.Dead) target = candidate;
        }

        void ShootRay(Ray ray, int count)
        {
            ResolveAim(ray, out var point, out var target);
            Launch(count, point, ray.direction, target, target ? target.transform.InverseTransformPoint(point) : Vector3.zero);
        }

        static Vector3 ShotDirection(Vector3 origin, Vector3 point, Vector3 forward)
        {
            Vector3 delta = point - origin;
            return Vector3.Dot(delta, forward) > 0 && delta.sqrMagnitude > .000001f ? delta.normalized : forward;
        }

        internal void Launch(int count, Vector3 point, Vector3 forward, CombatHealth target, Vector3 aimOffset, int volley = 0)
        {
            // Commit the count and aim once. The remaining blades follow the player's position until their turn.
            double volleyStart = Time.timeAsDouble;
            for (int i = 0; i < Mathf.Clamp(count, 1, Capacity); i++)
            {
                var blade = formation[i] ?? TakeBlade();
                formation[i] = null;
                blade.Blur(0, Vector3.zero, false);
                blade.SetSize(summonedSize);
                pending.Add(new PendingBlade {
                    flight = new Flight { blade = blade, remaining = range, target = target, aimOffset = aimOffset, volley = volley, index = i },
                    corner = i, fireAt = volleyStart + ShotInterval * i, point = point, forward = forward
                });
            }
            ClearCharge();
            UpdatePendingBlades();
        }

        void UpdatePendingBlades()
        {
            for (int i = 0; i < pending.Count;)
            {
                var shot = pending[i];
                var heading = HorizontalHeading(shot.forward);
                var position = Corner(shot.corner, heading);
                float untilShot = (float)(shot.fireAt - Time.timeAsDouble);
                bool fire = untilShot <= .000001f;
                // The next hilt draws back briefly without delaying its scheduled release.
                float draw = Mathf.SmoothStep(0, 1, 1 - untilShot / .12f);
                if (shot.corner > 0) position -= ShotDirection(position, shot.point, shot.forward) * (.2f * draw);
                if (fire) position = weapons.SafeLaunchOrigin(position);
                var direction = ShotDirection(position, shot.point, shot.forward);
                var flight = shot.flight;
                flight.blade.Aim(position, direction, SpiritFlyingSword.RestPose(heading));
                if (!fire) { i++; continue; }

                pending.RemoveAt(i);
                flight.position = position;
                flight.direction = direction;
                flight.blade.BeginFlight();
                EmitBurst(flight.blade.Heel, -direction, false);
                flights.Add(flight);
                GameAudio.Play("SwordAttack", position, .65f, 1.05f + .08f * shot.corner);
                showEquippedAt = Time.time + .18f;
            }
        }

        void CancelPendingBlades()
        {
            foreach (var shot in pending) Recycle(shot.flight.blade);
            pending.Clear();
        }

        bool FirstHit(Ray ray, float distance, float radius, out RaycastHit closest)
        {
            int n = radius > 0
                ? Physics.SphereCastNonAlloc(ray, radius, hitBuffer, distance, ~0, QueryTriggerInteraction.Collide)
                : Physics.RaycastNonAlloc(ray, hitBuffer, distance, ~0, QueryTriggerInteraction.Collide);
            var hits = hitBuffer;
            if (n == hits.Length)
            {
                hits = radius > 0 ? Physics.SphereCastAll(ray, radius, distance, ~0, QueryTriggerInteraction.Collide)
                    : Physics.RaycastAll(ray, distance, ~0, QueryTriggerInteraction.Collide);
                n = hits.Length;
            }
            closest = default;
            float best = float.PositiveInfinity;
            for (int i = 0; i < n; i++)
            {
                var hit = hits[i];
                if (hit.distance >= best || hit.collider.transform.IsChildOf(transform) || !MonsterHurtbox.Accepts(hit.collider)) continue;
                closest = hit;
                best = hit.distance;
            }
            return best < float.PositiveInfinity;
        }

        void LateUpdate()
        {
            if (ValleyNetworkRules.Active && actor && actor.Ready) actor.SyncSplitCharge(this);
            if (charging)
            {
                if (health.Dead || !spirit.isActiveAndEnabled || (potion && potion.IsHolding)) ClearCharge();
                else DrawFormation();
            }
            if (pending.Count > 0)
            {
                if (health.Dead || !spirit.isActiveAndEnabled || (actor && actor.Ready && actor.ReturningToLobby))
                    CancelPendingBlades();
                else UpdatePendingBlades();
            }
            for (int i = flights.Count - 1; i >= 0; i--)
            {
                var flight = flights[i];
                if (flight.trailEnds == 0)
                {
                    if (Advance(flight, Time.deltaTime)) continue;
                    flight.trailEnds = Time.time + flight.blade.FinishFlight();
                }
                if (Time.time < flight.trailEnds) continue;
                Recycle(flight.blade);
                flights.RemoveAt(i);
            }
        }

        bool Advance(Flight flight, float dt)
        {
            if (flight.hasHit)
            {
                HitEffect(flight, flight.hitPoint, flight.hitNormal);
                return false;
            }
            if (flight.target && flight.target.isActiveAndEnabled && !flight.target.Dead)
            {
                var desired = (flight.target.transform.TransformPoint(flight.aimOffset) - flight.position).normalized;
                if (Vector3.Dot(flight.direction, desired) > .8f)
                    flight.direction = Vector3.RotateTowards(flight.direction, desired, degreesPerSecond * Mathf.Deg2Rad * dt, 0);
                else flight.target = null;
            }
            float distance = Mathf.Min(speed * dt, flight.remaining);
            if (distance > 0 && (flight.volley == 0 || actor.HasStateAuthority) &&
                FirstHit(new Ray(flight.position, flight.direction), distance, Radius, out var hit))
            {
                var target = hit.collider.GetComponentInParent<CombatHealth>();
                if (ValleyNetworkRules.CanHit(target, this) && !target.Dead && ValleyNetworkRules.CanDamage)
                    CombatFeedback.DealDamage(target, damagePerBlade, hit.point, flight.direction, .6f, transform,
                        ImpactColor, rangedHit: true, hitSlow: false);
                HitEffect(flight, hit.point, hit.normal);
                if (flight.volley != 0) actor.ReportSplitHit(flight.volley, flight.index, hit.point, hit.normal);
                return false;
            }
            flight.position += flight.direction * distance;
            flight.blade.Aim(flight.position, flight.direction);
            flight.remaining -= distance;
            return flight.remaining > 0;
        }

        void HitEffect(Flight flight, Vector3 point, Vector3 normal)
        {
            flight.blade.Aim(point, flight.direction);
            EmitBurst(point + normal * .035f, normal, true);
        }

        internal void ReceiveHit(int volley, int index, Vector3 point, Vector3 normal)
        {
            // A host hit can arrive while a later blade is still in its local launch queue.
            foreach (var shot in pending)
                if (MarkHit(shot.flight, volley, index, point, normal)) return;
            foreach (var flight in flights)
                if (flight.trailEnds == 0 && MarkHit(flight, volley, index, point, normal)) return;
            EmitBurst(point + normal * .035f, normal, true);
        }

        static bool MarkHit(Flight flight, int volley, int index, Vector3 point, Vector3 normal)
        {
            if (flight.volley != volley || flight.index != index) return false;
            flight.hasHit = true;
            flight.hitPoint = point;
            flight.hitNormal = normal;
            return true;
        }

        void EmitBurst(Vector3 origin, Vector3 normal, bool impact)
        {
            if (!embers) embers = SpiritFloatingBow.CreateDust("Split sword embers", transform, spirit.GrainMaterial, true);
            var side = Vector3.Cross(normal, Mathf.Abs(normal.y) < .9f ? Vector3.up : Vector3.right).normalized;
            var up = Vector3.Cross(normal, side);
            int count = impact ? 14 : 10;
            for (int i = 0; i < count; i++)
            {
                float angle = (i + Random.Range(-.18f, .18f)) * (2 * Mathf.PI / count);
                Vector3 radial = side * Mathf.Cos(angle) + up * Mathf.Sin(angle);
                embers.Emit(new ParticleSystem.EmitParams {
                    position = origin + radial * (impact ? .04f : .12f),
                    velocity = radial * Random.Range(.8f, 2.1f) + normal * (impact ? Random.Range(.8f, 2.8f) : .45f),
                    startLifetime = Random.Range(.12f, .24f), startSize = Random.Range(.045f, .09f),
                    startColor = (i & 1) == 0 ? SpiritFloatingBow.Honey : SpiritFloatingBow.Coral
                }, 1);
            }
        }

        void Recycle(ValleySplitBladeVisual blade) { blade.Hide(); pool.Push(blade); }
        internal void ClearCharge()
        {
            splitThread?.Hide();
            charging = awaitingVolley = false;
            for (int i = 0; i < Capacity; i++)
            {
                if (formation[i] == null) continue;
                Recycle(formation[i]);
                formation[i] = null;
            }
        }

        void OnDisable()
        {
            ClearCharge();
            CancelPendingBlades();
            foreach (var flight in flights) Recycle(flight.blade);
            flights.Clear();
            if (embers) embers.Clear();
            showEquippedAt = 0;
        }
        void OnDestroy() { if (fadedBone) Destroy(fadedBone); }
    }
}
