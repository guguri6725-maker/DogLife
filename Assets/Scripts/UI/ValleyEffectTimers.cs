using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DogLife
{
    // 칸·아이콘·격자 배치는 Hierarchy에 두고 효과 잔량과 표시 순서만 갱신합니다.
    [DisallowMultipleComponent, DefaultExecutionOrder(500)]
    public sealed class ValleyEffectTimers : MonoBehaviour
    {
        public enum EffectKind { Healing, Shield, Fury, SwordEnhancement }
        [Serializable] public sealed class Entry
        {
            public EffectKind effect;
            public GameObject root;
            public Image sweep;
            [NonSerialized] internal bool visible;
            [NonSerialized] internal int order;
        }

        public CombatHealth health;
        public CombatShield shield;
        public ValleyFurySkill fury;
        public ValleySwordEnhancement swordEnhancement;
        public RunEconomy economy;
        public Entry[] entries;
        readonly List<Entry> visibleEntries = new List<Entry>();
        int nextOrder;

        void Awake() { HideAll(); }

        void LateUpdate()
        {
            if (entries == null) return;
            bool canShow = health && !health.Dead && ValleyNetworkRules.Local(this);
            bool layoutChanged = false;
            foreach (var entry in entries)
            {
                if (entry == null || !entry.root || !entry.sweep) continue;
                float remaining = canShow ? Remaining(entry.effect) : 0;
                bool visible = remaining > 0;
                if (visible != entry.visible)
                {
                    entry.visible = visible;
                    // 같은 효과를 갱신해서 시간이 늘어도 칸을 중복 생성하거나 순서를 바꾸지 않습니다.
                    if (visible) entry.order = nextOrder++;
                    entry.root.SetActive(visible);
                    layoutChanged = true;
                }
                // Inspector의 반시계 채움 + 남은 비율로, 투명한 막이 시계방향으로 걷힙니다.
                entry.sweep.fillAmount = visible ? Fraction(entry.effect, remaining) : 0;
            }
            if (!layoutChanged) return;
            visibleEntries.Clear();
            foreach (var entry in entries)
                if (entry != null && entry.visible) visibleEntries.Add(entry);
            visibleEntries.Sort((a, b) => a.order.CompareTo(b.order));
            for (int i = 0; i < visibleEntries.Count; i++)
                visibleEntries[i].root.transform.SetSiblingIndex(i);
            // LowerLeft 격자가 만료된 빈칸을 메우고 다음 줄을 위로 쌓습니다.
        }

        float Remaining(EffectKind effect) => effect == EffectKind.Healing
            ? (economy ? economy.HealingPotionEffectRemaining : 0)
            : effect == EffectKind.SwordEnhancement ? (swordEnhancement ? swordEnhancement.Remaining : 0)
            : effect == EffectKind.Fury ? (fury && fury.isActiveAndEnabled ? fury.EffectRemaining : 0)
            : (shield && shield.isActiveAndEnabled ? shield.Remaining : 0);

        float Fraction(EffectKind effect, float remaining)
        {
            if (effect == EffectKind.SwordEnhancement) return swordEnhancement
                ? Mathf.Clamp01(remaining / swordEnhancement.duration) : 0;
            if (effect == EffectKind.Fury) return fury ? Mathf.Clamp01(remaining / fury.TotalSeconds) : 0;
            if (effect == EffectKind.Healing)
                return economy ? 1 - economy.HealingPotionEffectProgress : 0;
            // 피해를 받아도 시간 비율은 유지하고, 보호막 체력이 소진되면 즉시 숨깁니다.
            float duration = remaining + Mathf.Max(0, Time.time - shield.GrantedAt);
            return Mathf.Clamp01(remaining / Mathf.Max(.001f, duration));
        }

        void HideAll()
        {
            if (entries == null) return;
            foreach (var entry in entries)
            {
                if (entry == null) continue;
                entry.visible = false;
                if (entry.root) entry.root.SetActive(false);
                if (entry.sweep) entry.sweep.fillAmount = 0;
            }
            nextOrder = 0;
            visibleEntries.Clear();
        }
        void OnDisable() { HideAll(); }
    }
}
