using System;
using Fusion;
using UnityEngine;

namespace DogLife
{
    public enum ValleyActiveSkill { None, SplitBlades, Whirlwind, DefiantBark, Fury, BambooCage, BambooShove, AxeHook }

    [Serializable]
    public struct ValleyActiveSkills : INetworkStruct
    {
        public ValleyActiveSkill q, e;

        public ValleyActiveSkill At(int slot) => slot == 0 ? q : slot == 1 ? e : ValleyActiveSkill.None;
        public int SlotOf(ValleyActiveSkill skill) => skill == ValleyActiveSkill.None ? -1 : q == skill ? 0 : e == skill ? 1 : -1;
        public static bool Available(ValleyActiveSkill skill, string characterId) =>
            ((skill == ValleyActiveSkill.SplitBlades || skill == ValleyActiveSkill.Whirlwind || skill == ValleyActiveSkill.DefiantBark || skill == ValleyActiveSkill.Fury)
            && (characterId == "shiba" || string.IsNullOrEmpty(characterId)))
            || ((skill == ValleyActiveSkill.BambooCage || skill == ValleyActiveSkill.BambooShove
                || skill == ValleyActiveSkill.DefiantBark || skill == ValleyActiveSkill.AxeHook) && characterId == "panda");
        public static string Label(ValleyActiveSkill skill) => skill == ValleyActiveSkill.SplitBlades ? "소환 박치기"
            : skill == ValleyActiveSkill.Whirlwind ? "휠윈드" : skill == ValleyActiveSkill.DefiantBark ? "무기 강화"
            : skill == ValleyActiveSkill.Fury ? "분풀이" : skill == ValleyActiveSkill.BambooCage ? "대나무 감옥"
            : skill == ValleyActiveSkill.BambooShove ? "대나무 밀쳐내기" : skill == ValleyActiveSkill.AxeHook ? "포획 도끼" : "";
        public static bool Pressed(int slot) => slot == 0 ? Input.GetKeyDown(KeyCode.Q) : slot == 1 && Input.GetKeyDown(KeyCode.E);

        public void Assign(int slot, ValleyActiveSkill skill)
        {
            if (slot != 0 && slot != 1) return;
            if (slot == 0)
            {
                if (skill != ValleyActiveSkill.None && e == skill) e = q;
                q = skill;
            }
            else
            {
                if (skill != ValleyActiveSkill.None && q == skill) q = e;
                e = skill;
            }
        }

        public ValleyActiveSkills ForCharacter(string characterId) => new ValleyActiveSkills {
            q = Available(q, characterId) ? q : ValleyActiveSkill.None,
            e = e != q && Available(e, characterId) ? e : ValleyActiveSkill.None
        };

        static string Key(string id) => "SpringValley.ActiveSkills.v1." + id;
        public static ValleyActiveSkills Load(ValleyCharacterProfile profile)
        {
            if (profile == null || string.IsNullOrEmpty(profile.inventoryId)) return default;
            string json = PlayerPrefs.GetString(Key(profile.inventoryId), "");
            if (json.Length == 0) return default;
            try { return JsonUtility.FromJson<ValleyActiveSkills>(json).ForCharacter(profile.characterId); }
            catch (ArgumentException) { return default; }
        }

        public void Save(ValleyCharacterProfile profile)
        {
            if (profile == null) return;
            if (string.IsNullOrEmpty(profile.inventoryId)) profile.Save();
            PlayerPrefs.SetString(Key(profile.inventoryId), JsonUtility.ToJson(ForCharacter(profile.characterId)));
            PlayerPrefs.Save();
        }

        public static void Forget(string id) { if (!string.IsNullOrEmpty(id)) PlayerPrefs.DeleteKey(Key(id)); }
    }
}
