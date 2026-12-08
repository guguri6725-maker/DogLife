using System.Collections.Generic;
using UnityEngine;

namespace DogLife
{
    public sealed partial class ValleyWhirlwindPreview
    {
        [Header("회전 검 적중")]
        [SerializeField, Min(.05f)] float hitRadius = .22f;
        [SerializeField, Min(0)] float damageScale = 1f;
        readonly Collider[] hitBuffer = new Collider[64];
        readonly HashSet<CombatHealth> bladeContacts = new HashSet<CombatHealth>();
        readonly HashSet<CombatHealth> sampleContacts = new HashSet<CombatHealth>();
        InventoryWeapon castWeapon;
        Vector3 previousDamageCentre;
        float castDamage;
        static readonly Color HitTint = new Color(1, .85f, .58f);

        void BeginDamage()
        {
            castWeapon = inventory.EquippedWeapon;
            castDamage = castWeapon.damage * damageScale
                * (castPreview.combat ? castPreview.combat.KarmaDamageMultiplier : 1);
            previousDamageCentre = OrbitCentre;
            bladeContacts.Clear();
            sampleContacts.Clear();
        }

        void UpdateDamage(float previousElapsed)
        {
            Vector3 previousCentre = previousDamageCentre, centre = OrbitCentre;
            previousDamageCentre = centre;
            float launch = castDuration * .75f, finish = castDuration + spinDuration;
            if (!castWeapon || !ValleyNetworkRules.CanDamage || elapsed <= previousElapsed
                || elapsed < launch || previousElapsed >= finish) return;

            float from = Mathf.Max(previousElapsed, launch), to = Mathf.Min(elapsed, finish);
            Vector3 start = Vector3.Lerp(previousCentre, centre, Mathf.InverseLerp(previousElapsed, elapsed, from));
            Vector3 end = Vector3.Lerp(previousCentre, centre, Mathf.InverseLerp(previousElapsed, elapsed, to));
            float first = SweepAngle(from - launch), last = SweepAngle(to - launch);
            float radius = Mathf.Max(.05f, hitRadius);
            float bladeLength = Scaled(tipLocal - gripLocal).magnitude;
            // 회전과 이동을 함께 잘게 나눠 빠른 검 끝이나 대시가 적 사이를 건너뛰지 않게 합니다.
            // 순간이동만 이전 위치와 연결하지 않습니다. 일반 대시의 프레임 이동은 그대로 추적합니다.
            if ((end - start).sqrMagnitude > 144f) start = end;
            float travel = (last - first) * Mathf.Deg2Rad * (gripRadius + bladeLength) + Vector3.Distance(start, end);
            int steps = Mathf.Max(1, Mathf.CeilToInt(travel / (radius * .6f)));
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps, angle = Mathf.Lerp(first, last, t);
                Vector3 origin = Vector3.Lerp(start, end, t);
                Vector3 outward = Radial(120 + angle);
                Vector3 grip = origin + outward * gripRadius;
                Vector3 tip = grip + OutwardRotation(outward) * Scaled(tipLocal - gripLocal);
                DamageBlade(origin, grip, tip, radius);
            }
        }

        void DamageBlade(Vector3 origin, Vector3 grip, Vector3 tip, float radius)
        {
            sampleContacts.Clear();
            int count = Physics.OverlapCapsuleNonAlloc(grip, tip, radius, hitBuffer, ~0, QueryTriggerInteraction.Collide);
            var hits = count == hitBuffer.Length
                ? Physics.OverlapCapsule(grip, tip, radius, ~0, QueryTriggerInteraction.Collide) : hitBuffer;
            if (hits != hitBuffer) count = hits.Length;
            for (int i = 0; i < count; i++)
            {
                var collider = hits[i];
                if (!MonsterHurtbox.Accepts(collider)) continue;
                var target = collider.GetComponentInParent<CombatHealth>();
                if (!ValleyNetworkRules.CanHit(target, this) || target == castPreview.health || target.Dead) continue;
                Vector3 segment = tip - grip;
                float t = Mathf.Clamp01(Vector3.Dot(collider.bounds.center - grip, segment) / Mathf.Max(.0001f, segment.sqrMagnitude));
                Vector3 onBlade = grip + segment * t;
                Vector3 contact = collider.ClosestPoint(onBlade);
                if ((contact - onBlade).sqrMagnitude < .000001f) contact = collider.ClosestPoint(origin);
                Vector3 direction = contact - origin;
                // 기본 검 공격과 같은 장애물 레이어를 검사해 벽 너머의 적을 맞히지 않습니다.
                if (direction.sqrMagnitude > .0001f
                    && Physics.Raycast(origin, direction.normalized, out var wall, direction.magnitude, 1 << 8, QueryTriggerInteraction.Ignore)
                    && wall.collider.GetComponentInParent<CombatHealth>() != target) continue;

                // 같은 적의 여러 콜라이더와 연속 접촉은 한 번만 처리하고, 떨어졌다 다시 닿으면 재타격합니다.
                // 벽에 막힌 콜라이더가 같은 적의 노출된 다른 콜라이더까지 막지 않게 합니다.
                if (!sampleContacts.Add(target) || bladeContacts.Contains(target)) continue;

                // 실제 명중은 기본 검과 같은 카메라 반동을 사용하며, 연타 간격은 PlayerCamera가 제한합니다.
                if (!CombatFeedback.DealDamage(target, castDamage, contact, direction, .7f, transform,
                    HitTint, hitSlow: false, cameraFeedback: true, weapon: castWeapon)) continue;
                GameAudio.WeaponHit(castWeapon, contact);
                if (ValleyNetworkRules.Active && actor && actor.HasStateAuthority) actor.ReportWhirlwindHit(contact);
                if (target.Dead)
                {
                    var karma = GetComponent<PlayerKarma>();
                    if (karma) karma.RecordDefeat(target, castWeapon);
                }
            }
            // 매 세부 궤적에서 접촉 종료를 반영해 한 프레임 안에 빠르게 재접촉해도 놓치지 않습니다.
            bladeContacts.Clear();
            bladeContacts.UnionWith(sampleContacts);
        }

        void EndDamage()
        {
            castWeapon = null;
            bladeContacts.Clear();
            sampleContacts.Clear();
        }

        internal void ReplayHitSound(Vector3 point)
        {
            if (inventory) GameAudio.WeaponHit(castWeapon ? castWeapon : inventory.EquippedWeapon, point);
        }
    }
}
