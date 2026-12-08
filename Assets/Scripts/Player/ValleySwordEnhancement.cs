using System.Collections.Generic;
using UnityEngine;

namespace DogLife
{
    // 검·도끼 강화의 잔량과 무기 오라를 제어합니다. 입자는 Inspector에서 연결합니다.
    [DisallowMultipleComponent, DefaultExecutionOrder(450)]
    public sealed class ValleySwordEnhancement : MonoBehaviour
    {
        public CombatHealth health;
        public PlayerInventory inventory;
        public Transform whirlwindSword;
        public ParticleSystem glints;
        [Min(.1f)] public float duration = 8;
        [Range(0, 2)] public float damageBonus = .2f;
        [ColorUsage(true, true)] public Color auraColor = new Color(1.5f, .72f, .15f, 1);
        readonly List<MeshRenderer> candidates = new List<MeshRenderer>();
        readonly List<MeshRenderer> swords = new List<MeshRenderer>();
        MaterialPropertyBlock properties;
        ValleyNetworkActor actor;
        float expires, nextScan, nextGlint, preparation, previousRemaining;
        bool releaseBurstPending;
        static readonly int AmountId = Shader.PropertyToID("_SwordEnhancement");
        static readonly int TintId = Shader.PropertyToID("_SwordEnhancementColor");
        // 기존 스킬 ID와 네트워크 타이머를 유지하고, 장착한 근접 무기로 효과를 공유합니다.
        static bool Supports(InventoryWeapon weapon) => weapon
            && (weapon.weaponCategory == InventoryWeapon.WeaponCategory.Sword
                || weapon.weaponCategory == InventoryWeapon.WeaponCategory.Axe);
        public bool HasEnhanceableWeapon => inventory && Supports(inventory.EquippedWeapon);
        public float Remaining => !isActiveAndEnabled || !health || health.Dead ? 0
            : ValleyNetworkRules.Active ? (actor && actor.Ready ? actor.SwordEnhancementRemaining : 0)
            : Mathf.Max(0, expires - Time.time);
        internal float VisualStrength => HasEnhanceableWeapon ? Mathf.Clamp01(Remaining / .25f) : 0;

        void Awake() { actor = GetComponentInParent<ValleyNetworkActor>(); }
        public void Grant()
        {
            if (!ValleyNetworkRules.CanDamage || !health || health.Dead || !HasEnhanceableWeapon) return;
            if (ValleyNetworkRules.Active && actor) actor.GrantSwordEnhancement(duration);
            else expires = Time.time + duration;
            preparation = 0;
        }
        internal void Prepare(float progress) { preparation = Mathf.Clamp01(progress) * .45f; }
        internal void CancelPreparation() { preparation = 0; }

        // 검·도끼 명중만 증폭합니다. 활·소환체·폭발 피해에는 적용하지 않습니다.
        internal static bool ScaleDamage(Transform attacker, InventoryWeapon weapon, CombatHealth target,
            ref float damage, ref bool fullDamage)
        {
            if (!Supports(weapon)) return false;
            var skill = attacker ? attacker.GetComponentInParent<ValleySwordEnhancement>() : null;
            if (!skill || skill.Remaining <= 0) return false;
            if (target.player && !fullDamage) { damage = 1; fullDamage = true; }
            damage *= 1 + skill.damageBonus;
            return true;
        }
        void Scan()
        {
            GetComponentsInChildren(true, candidates);
            foreach (var renderer in candidates)
            {
                // 장착 무기와 회전 검의 오라만 선택해 캐릭터 모델은 건드리지 않습니다.
                bool sword = renderer.GetComponentInParent<SpiritFlyingSword>()
                    || renderer.GetComponentInParent<ValleyFloatingAxe>()
                    || (whirlwindSword && renderer.transform.IsChildOf(whirlwindSword));
                if (!sword || swords.Contains(renderer)) continue;
                foreach (var material in renderer.sharedMaterials)
                    if (material && material.HasProperty(AmountId)) { swords.Add(renderer); break; }
            }
            swords.RemoveAll(r => !r);
        }
        void SetAura(MeshRenderer renderer, float amount, float brightness = 1)
        {
            properties ??= new MaterialPropertyBlock();
            renderer.GetPropertyBlock(properties);
            // 분풀이 색상과 기존 검의 페이드 값은 보존하고 독립된 오라 값만 갱신합니다.
            properties.SetFloat(AmountId, amount);
            properties.SetColor(TintId, new Color(auraColor.r * brightness, auraColor.g * brightness,
                auraColor.b * brightness, auraColor.a));
            renderer.SetPropertyBlock(properties);
        }
        void LateUpdate()
        {
            if (!health || health.Dead) { Clear(); return; }
            float remaining = Remaining;
            // 동기화된 지속시간이 시작되면 모든 화면에서 발동 섬광을 한 번 재생합니다.
            if (remaining > 0 && previousRemaining <= 0) releaseBurstPending = true;
            if (remaining <= 0) releaseBurstPending = false;
            previousRemaining = remaining;
            float ignition = remaining > 0 ? Mathf.Clamp01(1 - (duration - remaining) / .3f) : 0;
            float shimmer = .5f + .5f * Mathf.Sin(Time.time * 5.5f);
            float amount = HasEnhanceableWeapon ? Mathf.Max(preparation,
                Mathf.Clamp01((duration - remaining) / .13f) * Mathf.Clamp01(remaining / .3f)) : 0;
            if ((remaining > 0 || preparation > 0) && Time.time >= nextScan)
            { Scan(); nextScan = Time.time + .1f; }
            MeshRenderer visibleSword = null;
            foreach (var sword in swords)
            {
                if (!sword) continue;
                bool visible = sword.enabled && sword.gameObject.activeInHierarchy && !sword.forceRenderingOff;
                // 윤곽은 얇게 유지하면서 금빛 밝기가 부드럽게 맥동하도록 합니다.
                SetAura(sword, visible ? amount : 0, 1.08f + shimmer * .16f + ignition * .4f);
                if (visible) visibleSword = sword;
            }
            if (!glints || !visibleSword || amount <= .05f) return;
            if (releaseBurstPending)
            {
                EmitGlints(visibleSword, Mathf.Max(.9f, amount), true);
                releaseBurstPending = false;
            }
            if (Time.time < nextGlint) return;
            nextGlint = Time.time + .03f;
            EmitGlints(visibleSword, amount, false);
        }
        void EmitGlints(MeshRenderer sword, float amount, bool burst)
        {
            var mesh = sword.GetComponent<MeshFilter>();
            if (!mesh || !mesh.sharedMesh) return;
            var bounds = mesh.sharedMesh.bounds;
            var blade = sword.transform;
            bool axe = sword.GetComponentInParent<ValleyFloatingAxe>();
            int count = burst ? 18 : 2;
            // 칼을 따라 감기는 두 갈래 불티와 발동 순간 퍼지는 짧은 섬광을 겹칩니다.
            for (int i = 0; i < count; i++)
            {
                float phase = burst ? i * Mathf.PI * 2 / count : Time.time * 12 + i * Mathf.PI;
                var radial = blade.right * Mathf.Cos(phase) + blade.forward * Mathf.Sin(phase);
                var tangent = blade.forward * Mathf.Cos(phase) - blade.right * Mathf.Sin(phase);
                var local = bounds.center + Vector3.up * Random.Range(-bounds.extents.y * .55f, bounds.extents.y);
                // 도끼는 손잡이 대신 넓은 머리와 날에 불티가 모이도록 배치합니다.
                if (axe) local = new Vector3(Mathf.Lerp(bounds.min.x, bounds.center.x, Random.value),
                    Mathf.Lerp(bounds.min.y, bounds.max.y, Random.Range(.65f, .98f)), bounds.center.z);
                var tint = Color.Lerp(auraColor, new Color(1, .95f, .66f, 1), Random.Range(.15f, .6f));
                var emit = new ParticleSystem.EmitParams {
                    position = blade.TransformPoint(local) + radial * Random.Range(.035f, .065f),
                    velocity = burst ? radial * Random.Range(.55f, .95f) + blade.up * .2f
                        : blade.up * .4f + tangent * .32f + radial * .12f,
                    startSize = Random.Range(burst ? .035f : .026f, burst ? .06f : .045f) * amount,
                    startLifetime = Random.Range(.28f, burst ? .55f : .48f), startColor = tint
                };
                glints.Emit(emit, 1);
            }
        }
        public void Clear()
        {
            expires = preparation = previousRemaining = 0;
            releaseBurstPending = false;
            foreach (var sword in swords) if (sword) SetAura(sword, 0);
            if (glints) glints.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
        void OnDisable() { Clear(); }
    }
}
