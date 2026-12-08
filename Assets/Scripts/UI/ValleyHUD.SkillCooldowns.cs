using UnityEngine;
using UnityEngine.UI;

namespace DogLife
{
    public sealed partial class ValleyHUD
    {
        [Header("장착 스킬 쿨타임 — Hierarchy 참조")]
        public Image qCooldownFill, eCooldownFill;
        public Text qCooldownValue, eCooldownValue;
        ValleyWhirlwindPreview cooldownWhirlwind;
        ValleyBarkAnimationPreview cooldownBark;
        ValleyFurySkill cooldownFury;
        ValleyBambooCageSkill cooldownCage;
        ValleyBambooShove cooldownShove;
        ValleyAxeHook cooldownHook;

        void InitializeSkillCooldowns()
        {
            if (!motor) return;
            cooldownWhirlwind = motor.GetComponent<ValleyWhirlwindPreview>();
            cooldownBark = motor.GetComponent<ValleyBarkAnimationPreview>();
            cooldownFury = motor.GetComponent<ValleyFurySkill>();
            cooldownCage = motor.GetComponent<ValleyBambooCageSkill>();
            cooldownShove = motor.GetComponent<ValleyBambooShove>();
            cooldownHook = motor.GetComponent<ValleyAxeHook>();
        }

        void UpdateSkillCooldowns()
        {
            // 아이콘과 동일한 Q/E 배치를 읽어 스킬을 다른 칸에 장착해도 함께 이동합니다.
            var skills = splitBlades ? splitBlades.EquippedSkills : default;
            PaintCooldown(skills.q, qCooldownFill, qCooldownValue);
            PaintCooldown(skills.e, eCooldownFill, eCooldownValue);
        }

        void PaintCooldown(ValleyActiveSkill skill, Image fill, Text value)
        {
            float remaining = 0, duration = 0;
            switch (skill)
            {
                case ValleyActiveSkill.SplitBlades:
                    if (splitBlades) { remaining = splitBlades.CooldownRemaining; duration = splitBlades.Cooldown; }
                    break;
                case ValleyActiveSkill.Whirlwind:
                    if (cooldownWhirlwind) { remaining = cooldownWhirlwind.CooldownRemaining; duration = cooldownWhirlwind.cooldown; }
                    break;
                case ValleyActiveSkill.DefiantBark:
                    if (cooldownBark) { remaining = cooldownBark.CooldownRemaining; duration = cooldownBark.cooldown; }
                    break;
                case ValleyActiveSkill.Fury:
                    if (cooldownFury) { remaining = cooldownFury.CooldownRemaining; duration = cooldownFury.cooldown; }
                    break;
                case ValleyActiveSkill.BambooCage:
                    if (cooldownCage) { remaining = cooldownCage.CooldownRemaining; duration = cooldownCage.cooldown; }
                    break;
                case ValleyActiveSkill.BambooShove:
                    if (cooldownShove) { remaining = cooldownShove.CooldownRemaining; duration = cooldownShove.cooldown; }
                    break;
                case ValleyActiveSkill.AxeHook:
                    if (cooldownHook) { remaining = cooldownHook.CooldownRemaining; duration = cooldownHook.cooldown; }
                    break;
            }
            bool cooling = skill != ValleyActiveSkill.None && remaining > 0 && duration > 0;
            if (fill)
            {
                fill.enabled = cooling;
                // 반시계 채움의 남은 비율을 줄이면 12시부터 시계방향으로 막이 걷힙니다.
                fill.fillAmount = cooling ? Mathf.Clamp01(remaining / duration) : 0;
            }
            if (value)
            {
                value.enabled = cooling;
                string label = cooling ? Mathf.CeilToInt(remaining).ToString() : "";
                if (value.text != label) value.text = label;
            }
        }
    }
}
