using System.Collections.Generic;
using UnityEngine;

namespace DogLife
{
    public sealed partial class ValleyBambooShove
    {
        readonly Collider[] overlaps = new Collider[64];
        readonly HashSet<CombatHealth> struck = new HashSet<CombatHealth>();
        float FindTravelLimit(Vector3 origin, Vector3 forward)
        {
            float distance = reach;
            // 가로 대나무 자체도 벽과 감옥을 통과하지 않습니다. 캐릭터는 타격 대상으로 남깁니다.
            foreach (var hit in Physics.BoxCastAll(origin, new Vector3(width * .5f, .19f, .16f),
                forward, Quaternion.LookRotation(forward), reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform.IsChildOf(transform)) continue;
                var hp = hit.collider.GetComponentInParent<CombatHealth>();
                if (hp && !hp.GetComponent<ValleyBambooCage>()) continue;
                distance = Mathf.Min(distance, Mathf.Max(.4f, hit.distance - .025f));
            }
            return distance;
        }
        void Sweep(float from, float to)
        {
            if (!ValleyNetworkRules.CanDamage) return;
            to = Mathf.Min(to, maximumTravel); from = Mathf.Min(from, to);
            var center = releaseOrigin + direction * ((from + to) * .5f);
            var half = new Vector3(width * .5f, .78f, (to - from) * .5f + .18f);
            var rotation = Quaternion.LookRotation(direction);
            int count = Physics.OverlapBoxNonAlloc(center, half, overlaps, rotation,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            var hits = count == overlaps.Length ? Physics.OverlapBox(center, half, rotation,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide) : overlaps;
            if (hits != overlaps) count = hits.Length;
            for (int i = 0; i < count; i++)
            {
                var collider = hits[i];
                if (!MonsterHurtbox.Accepts(collider)) continue;
                var target = collider.GetComponentInParent<CombatHealth>();
                if (!target || target == state.health || target.GetComponent<ValleyBambooCage>()
                    || struck.Contains(target) || !ValleyNetworkRules.CanHit(target, this)) continue;
                var point = collider.ClosestPoint(center);
                if (Occluded(target, point)) continue;
                struck.Add(target);
                bool accepted = false;
                System.Action<float, Vector3> receive = (amount, contact) => accepted = true;
                target.HitReceived += receive;
                try
                {
                    CombatFeedback.DealDamage(target, damage, point, direction, 1.05f, transform,
                        new Color(.72f, .81f, .42f), useFullPlayerDamage: true, hitSlow: false, cameraFeedback: false);
                }
                finally { target.HitReceived -= receive; }
                // 회피·무적은 밀치기도 막고, 흡수 보호막에 막힌 유효한 타격은 밀치기를 유지합니다.
                if (!accepted) continue;
                LastHitCount++;
                if (!target.Dead && !IsBoss(target))
                {
                    var targetActor = ValleyNetworkRules.Actor(target);
                    var motor = target.GetComponent<PlayerMotor>();
                    if (ValleyNetworkRules.Active && targetActor) targetActor.ApplyBambooPush(direction, pushDistance, pushSeconds);
                    else if (motor) motor.ApplyKnockback(direction, 2 * pushDistance / pushSeconds, 0, pushSeconds);
                    else
                    {
                        var receiver = target.GetComponent<ValleyShoveReceiver>();
                        if (receiver) receiver.Push(direction, pushDistance, pushSeconds);
                    }
                }
                ShowImpact(point);
                if (ValleyNetworkRules.Active && actor && actor.HasStateAuthority) actor.ReportBambooShoveHit(point);
            }
        }
        bool Occluded(CombatHealth target, Vector3 point)
        {
            var delta = point - releaseOrigin;
            if (delta.sqrMagnitude < .001f) return false;
            foreach (var hit in Physics.RaycastAll(releaseOrigin, delta.normalized, delta.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform.IsChildOf(transform)) continue;
                var hp = hit.collider.GetComponentInParent<CombatHealth>();
                if (hp == target || (hp && !hp.GetComponent<ValleyBambooCage>())) continue;
                return true;
            }
            return false;
        }
        static bool IsBoss(CombatHealth target) => target.GetComponent<ForestGuardianEncounter>()
            || target.GetComponent<SpringBoarBoss>() || target.GetComponent<SpringBoarPhaseTwo>()
            || target.GetComponent<KrakenBoss>() || target.GetComponent<KrakenPhaseTwo>()
            || target.GetComponent<HarvestReaperBoss>() || target.GetComponent<FrozenKnightBoss>();
        void ShowImpact(Vector3 point)
        {
            EmitImpactBurst(point);
            if (impactLeaves)
            {
                var emit = new ParticleSystem.EmitParams { position = point };
                impactLeaves.Emit(emit, 7);
            }
            // 여러 명을 맞혀도 카메라 반동과 충격음은 한 시전에 한 번만 재생합니다.
            if (impactShown) return;
            impactShown = true;
            if (impactAudio) impactAudio.Play();
            var camera = weapons.aimCamera ? weapons.aimCamera.GetComponent<PlayerCamera>() : null;
            if (camera) camera.WeaponContact(transform, 1.15f);
        }
        internal void ReplayNetworkImpact(Vector3 point) { ShowImpact(point); }
    }
}
