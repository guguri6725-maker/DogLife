using System.Collections.Generic;
using UnityEngine;

namespace DogLife
{
    // Hierarchy에 배치한 빛줄기를 움직이고, 각 플레이어의 무기에만 충전 색을 입힙니다.
    [DisallowMultipleComponent, DefaultExecutionOrder(430)]
    public sealed class ValleyFuryWeaponEnergy : MonoBehaviour
    {
        public ValleyFurySkill skill;
        public LineRenderer upperStream, lowerStream;
        const int Segments = 32;
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int AuraId = Shader.PropertyToID("_AuraColor");
        readonly List<WeaponTint> weapons = new List<WeaponTint>();
        readonly List<MeshRenderer> candidates = new List<MeshRenderer>();
        readonly Vector3[] points = new Vector3[Segments];
        MaterialPropertyBlock weaponProperties, streamProperties;
        float shownCharge, nextScan, pulseAt = -100;
        int lastHit;

        sealed class WeaponTint
        {
            public MeshRenderer renderer;
            public Color bone, aura;
            public bool hasBone, tinted;
        }

        void ScanWeapons()
        {
            // 검·활·휠윈드의 기존 표시 모델을 찾습니다. 이 효과에서 무기나 오브젝트를 생성하지 않습니다.
            skill.GetComponentsInChildren(true, candidates);
            foreach (var r in candidates)
            {
                if (r.GetComponentInParent<ValleyFurySkill>() != skill || weapons.Exists(w => w.renderer == r)) continue;
                var entry = new WeaponTint { renderer = r };
                bool hasAura = false;
                foreach (var material in r.sharedMaterials)
                {
                    if (!material) continue;
                    if (material.HasProperty(ColorId)) { entry.hasBone = true; entry.bone = material.GetColor(ColorId); }
                    if (material.HasProperty(AuraId)) { hasAura = true; entry.aura = material.GetColor(AuraId); }
                }
                if (hasAura) weapons.Add(entry);
            }
            weapons.RemoveAll(w => !w.renderer);
        }

        void TintWeapon(WeaponTint weapon, float amount)
        {
            var r = weapon.renderer;
            if (!r || amount <= 0 && !weapon.tinted) return;
            weaponProperties ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(weaponProperties);
            // 기존 페이드의 알파와 다른 효과의 프로퍼티는 보존하며 공유 머티리얼은 수정하지 않습니다.
            if (weapon.hasBone)
            {
                float alpha = weaponProperties.HasColor(ColorId) ? weaponProperties.GetColor(ColorId).a : weapon.bone.a;
                Color bone = Color.Lerp(weapon.bone, new Color(.60f, .07f, .035f, alpha), amount * .8f);
                bone.a = alpha; weaponProperties.SetColor(ColorId, bone);
            }
            float auraAlpha = weaponProperties.HasColor(AuraId) ? weaponProperties.GetColor(AuraId).a : weapon.aura.a;
            Color aura = Color.Lerp(weapon.aura, new Color(2.1f, .12f, .035f, auraAlpha), amount);
            aura.a = auraAlpha; weaponProperties.SetColor(AuraId, aura);
            r.SetPropertyBlock(weaponProperties);
            weapon.tinted = amount > 0;
        }

        void LateUpdate()
        {
            if (!skill || !skill.isActiveAndEnabled) { ResetVisuals(); return; }
            float charge = skill.Charge;
            if (skill.HitRevision != lastHit)
            { lastHit = skill.HitRevision; if (charge > 0 && skill.ShellRemaining > 0) pulseAt = Time.time; }
            // 피격 직후 빛이 무기에 닿는 동안 색이 부드럽게 한 단계 진해집니다.
            shownCharge = Mathf.MoveTowards(shownCharge, charge, Time.deltaTime * 1.6f);
            float tint = shownCharge * Mathf.Clamp01(skill.Remaining / .3f);
            if (charge > 0 && Time.time >= nextScan)
            { ScanWeapons(); nextScan = Time.time + .15f; }
            Renderer target = null;
            float closest = float.PositiveInfinity;
            foreach (var weapon in weapons)
            {
                var r = weapon.renderer;
                bool visible = r && r.enabled && r.gameObject.activeInHierarchy && !r.forceRenderingOff;
                TintWeapon(weapon, visible ? tint : 0);
                if (!visible) continue;
                float distance = (r.bounds.center - skill.transform.position).sqrMagnitude;
                if (distance < closest) { closest = distance; target = r; }
            }
            float pulse = Mathf.Clamp01(1 - (Time.time - pulseAt) / .75f);
            float flow = target && charge > 0 ? Mathf.Clamp01(skill.ShellRemaining / .25f) * (.22f + pulse * .78f) : 0;
            DrawStream(upperStream, target, flow, pulse, 1);
            DrawStream(lowerStream, target, flow * .8f, pulse, -1);
        }

        void DrawStream(LineRenderer line, Renderer target, float strength, float pulse, float side)
        {
            if (!line) return;
            line.enabled = strength > .001f;
            if (!line.enabled || !target) return;
            var centre = skill.transform.TransformPoint(skill.shellOffset);
            var end = target.bounds.center;
            var heading = Vector3.ProjectOnPlane(end - centre, Vector3.up).normalized;
            if (heading.sqrMagnitude < .01f) heading = skill.transform.right;
            var tangent = Vector3.Cross(Vector3.up, heading);
            float radius = skill.shellDiameter * .5f;
            var start = centre + (heading * .28f + Vector3.up * (.72f * side) + tangent * .38f).normalized * radius;
            var bend = (start + end) * .5f + tangent * (.28f * side) + Vector3.up * (.2f * side);
            for (int i = 0; i < Segments; i++)
            {
                float t = i / (Segments - 1f), back = 1 - t;
                points[i] = start * (back * back) + bend * (2 * back * t) + end * (t * t)
                    + tangent * (Mathf.Sin(t * 7 - Time.time * 4 + side) * Mathf.Sin(t * Mathf.PI) * .035f);
            }
            line.SetPositions(points);
            streamProperties ??= new MaterialPropertyBlock();
            streamProperties.SetFloat("_Strength", strength);
            streamProperties.SetFloat("_Charge", shownCharge);
            streamProperties.SetFloat("_FlowAge", Time.time + side * .13f);
            streamProperties.SetFloat("_Pulse", pulse);
            line.SetPropertyBlock(streamProperties);
        }

        void ResetVisuals()
        {
            if (upperStream) upperStream.enabled = false;
            if (lowerStream) lowerStream.enabled = false;
            foreach (var weapon in weapons) TintWeapon(weapon, 0);
            shownCharge = 0; pulseAt = -100;
        }
        void OnDisable() { ResetVisuals(); }
    }
}
