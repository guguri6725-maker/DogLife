using System;
using System.Globalization;
using UnityEngine;

namespace DogLife
{
    [CreateAssetMenu(menuName = "DogLife/Character Catalog")]
    public sealed class ValleyCharacterCatalog : ScriptableObject
    {
        [Serializable]
        public sealed class Character
        {
            public string id, displayName;
            public Sprite portrait;
            [Tooltip("Mesh compatible with the spirit's baked animation and material slots.")]
            public Mesh spiritMesh;
        }

        public Character[] characters;
        static ValleyCharacterCatalog shared;
        public static ValleyCharacterCatalog Shared => shared ? shared : shared = Resources.Load<ValleyCharacterCatalog>("ValleyCharacterCatalog");
        public int IndexOf(string id) => Mathf.Max(0, Array.FindIndex(characters, item => item.id == id));

        public void Apply(MeshRenderer body, int index, Color color, MaterialPropertyBlock block)
        {
            if (!body) return;
            var character = characters[Mathf.Clamp(index, 0, characters.Length - 1)];
            if (character.spiritMesh && body.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh != character.spiritMesh)
                filter.sharedMesh = character.spiritMesh;
            body.GetPropertyBlock(block);
            block.SetVector("_CoatTint", new Vector4(color.r, color.g, color.b, 1));
            body.SetPropertyBlock(block);
        }
    }

    [Serializable]
    public sealed class ValleyCharacterProfile
    {
        const string Key = "DogLife.Valley.Character.v1";
        public const string DraftHex = "D99152";
        public const string OriginalHex = "AB6630";
        public string name, characterId, hex;
        // 같은 종류·이름의 캐릭터도 서로 다른 소지품을 유지합니다.
        public string inventoryId;

        public void EnsureInventoryId() { if (string.IsNullOrEmpty(inventoryId)) inventoryId = Guid.NewGuid().ToString("N"); }

        public static bool TryColor(string text, out Color color)
        {
            color = Color.white;
            if (string.IsNullOrEmpty(text)) return false;
            if (text[0] == '#') text = text.Substring(1);
            return text.Length == 6 && int.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out _)
                && ColorUtility.TryParseHtmlString("#" + text, out color);
        }

        public static ValleyCharacterProfile Load()
        {
            if (!PlayerPrefs.HasKey(Key)) return null;
            try
            {
                var profile = JsonUtility.FromJson<ValleyCharacterProfile>(PlayerPrefs.GetString(Key));
                if (profile != null && !string.IsNullOrWhiteSpace(profile.name) && TryColor(profile.hex, out _)) return profile;
            }
            catch (ArgumentException) { }
            return null;
        }

        public void Save()
        {
            EnsureInventoryId();
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(this));
            PlayerPrefs.Save();
        }

        public static void ApplySaved(MeshRenderer body, MaterialPropertyBlock block)
        {
            var profile = Load();
            if (profile == null || !TryColor(profile.hex, out var color)) return;
            var catalog = ValleyCharacterCatalog.Shared;
            catalog.Apply(body, catalog.IndexOf(profile.characterId), color, block);
        }
    }
}
