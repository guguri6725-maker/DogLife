using UnityEngine;

namespace DogLife
{
    // 출전 캐릭터를 고정합니다. 씬이 바뀌거나 관전 대상이 바뀌어도 다른 캐릭터에 저장하지 않습니다.
    public static class ValleyLoadoutSession
    {
        public static string CharacterId { get; private set; }
        public static string ConfirmedBag { get; private set; }
        public static bool Finalized { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() { CharacterId = ConfirmedBag = null; Finalized = false; }

        public static string Begin()
        {
            Reset();
            var profile = ValleyCharacterProfile.Load();
            if (profile == null) return null;
            if (string.IsNullOrEmpty(profile.inventoryId)) { profile.EnsureInventoryId(); profile.Save(); }
            CharacterId = profile.inventoryId;
            return ValleyInventory.ReadSavedLobbyBag(CharacterId);
        }
        public static void Confirm(string json)
        {
            if (!Finalized && !string.IsNullOrEmpty(json)) ConfirmedBag = json;
        }
        public static void Commit(string finalBag = null)
        {
            if (Finalized) return;
            if (!string.IsNullOrEmpty(finalBag)) ConfirmedBag = finalBag;
            if (string.IsNullOrEmpty(ConfirmedBag)) return;
            ValleyInventory.WriteSavedLobbyBag(CharacterId, ConfirmedBag);
            Finalized = true;
        }
    }
}
