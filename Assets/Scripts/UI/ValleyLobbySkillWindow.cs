using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DogLife
{
    // 로비 스킬 시안: 모든 카드·버튼·참조는 Hierarchy와 Inspector에서 제작합니다.
    [DisallowMultipleComponent]
    public sealed class ValleyLobbySkillWindow : MonoBehaviour
    {
        public const int CharacterMaxLevel = 20;
        [Serializable] public sealed class SkillCard
        {
            public Text levelLabel;
            public ValleyLobbyButtonFeedback feedback;
            public ValleyActiveSkill skill;
            public ValleyActiveSkill pandaSkill;
            public Text nameLabel;
            public GameObject shibaArtwork;
            public Image pandaArtwork;
            [Min(2)] public int previewLevel = 2;
        }

        public RectTransform layout;
        public GameObject[] lobbyContent;
        public Camera previewCamera;
        public MeshRenderer previewModel;
        public RawImage previewImage;
        public GameObject previewStage;
        public Text characterName, collectionName, maxLevel, resetLevel;
        public Text currentSkillLevel, inheritedSkillLevel;
        public ValleyLobbyButtonFeedback ownTab, inheritedTab;
        public SkillCard[] cards;
        public GameObject ownSkillContent;
        public ValleyInheritedSkillCollection inheritedCollection;
        public Button rebirthButton, equipButton;
        public Text equipLabel, qSlotLabel, eSlotLabel;
        public GameObject splitBladeTitle, whirlwindTitle, barkTitle, furyTitle;
        public Image qSlotIcon, eSlotIcon, currentPreviewIcon, inheritedPreviewIcon;
        public Sprite whirlwindIcon, barkIcon;
        public Sprite swordEnhancementIcon;
        public Sprite axeEnhancementIcon;
        public Sprite bambooCageIcon, bambooShoveIcon, axeHookIcon;
        public Sprite summonHeadbuttIcon, furyIcon;
        ValleyCharacterProfile profile;
        ValleyActiveSkills equipped;
        int selectedSlot;
        bool[] previousVisibility;
        MaterialPropertyBlock previewTint;
        bool opened, inherited;
        int selected;
        float nextPreview;
        static ValleyLobbySkillWindow active;
        static int consumedEscapeFrame = -1;
        public static bool IsOpen => active && active.opened;
        public static bool BlocksSettingsShortcut => IsOpen || consumedEscapeFrame == Time.frameCount;

        public void Open()
        {
            if (opened || GameSettingsWindow.IsOpen || ValleyCustomLobbyWindow.IsOpen) return;
            previousVisibility = new bool[lobbyContent.Length];
            for (int i = 0; i < lobbyContent.Length; i++)
            {
                if (!lobbyContent[i]) continue;
                previousVisibility[i] = lobbyContent[i].activeSelf;
                lobbyContent[i].SetActive(false);
            }
            opened = true;
            active = this;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            RefreshCharacter();
            ShowOwnSkills();
            Fit();
            nextPreview = 0;
            ClearSelection();
        }

        void RefreshCharacter()
        {
            profile = ValleyCharacterProfile.Load();
            equipped = ValleyActiveSkills.Load(profile);
            bool showSplit = profile != null && ValleyActiveSkills.Available(ValleyActiveSkill.SplitBlades, profile.characterId);
            if (splitBladeTitle) splitBladeTitle.SetActive(showSplit);
            // 준비된 고유 스킬 이름만 현재 캐릭터 카드에 표시합니다.
            if (whirlwindTitle) whirlwindTitle.SetActive(profile != null
                && ValleyActiveSkills.Available(ValleyActiveSkill.Whirlwind, profile.characterId));
            if (barkTitle) barkTitle.SetActive(profile != null
                && ValleyActiveSkills.Available(ValleyActiveSkill.DefiantBark, profile.characterId));
            if (furyTitle) furyTitle.SetActive(profile != null
                && ValleyActiveSkills.Available(ValleyActiveSkill.Fury, profile.characterId));
            bool hasCharacter = profile != null;
            var catalog = ValleyCharacterCatalog.Shared;
            string displayName = hasCharacter && catalog && catalog.characters.Length > 0
                ? catalog.characters[catalog.IndexOf(profile.characterId)].displayName : "캐릭터 없음";
            if (characterName) characterName.text = displayName;
            if (collectionName) collectionName.text = hasCharacter ? displayName : "";
            if (previewImage) previewImage.enabled = hasCharacter;
            if (previewModel)
            {
                previewModel.enabled = hasCharacter;
                if (hasCharacter)
                {
                    if (previewTint == null) previewTint = new MaterialPropertyBlock();
                    ValleyCharacterProfile.ApplySaved(previewModel, previewTint);
                }
            }
            if (previewStage) previewStage.SetActive(hasCharacter);
            // 최고 레벨 아래에는 진행 바 없이 상한 숫자만 표시합니다.
            if (maxLevel) maxLevel.text = CharacterMaxLevel.ToString();
            if (resetLevel) resetLevel.text = "Lv." + CharacterMaxLevel + "  →  Lv.1";
            // 스킬/경험치 저장 시스템 연결 전에는 시안이 실제 캐릭터나 저장 데이터를 변경하지 않습니다.
            if (rebirthButton) rebirthButton.interactable = false;
        }

        public void ShowOwnSkills()
        {
            inherited = false;
            if (inheritedCollection) inheritedCollection.gameObject.SetActive(false);
            if (ownSkillContent) ownSkillContent.SetActive(true);
            RefreshCards();
            ClearSelection();
        }
        public void ShowInheritedSkills()
        {
            inherited = true;
            if (ownSkillContent) ownSkillContent.SetActive(false);
            if (inheritedCollection)
            {
                inheritedCollection.gameObject.SetActive(true);
                inheritedCollection.Show();
            }
            RefreshCards();
            ClearSelection();
        }
        public void SelectSkill(int index)
        {
            if (cards == null || index < 0 || index >= cards.Length) return;
            selected = index;
            RefreshCards();
            ClearSelection();
        }

        public void SelectActiveSlot(int slot)
        {
            if (slot != 0 && slot != 1) return;
            selectedSlot = slot;
            RefreshEquip();
            ClearSelection();
        }

        ValleyActiveSkill SelectedSkill => !inherited && cards != null && selected >= 0 && selected < cards.Length
            && cards[selected] != null ? CardSkill(cards[selected]) : ValleyActiveSkill.None;
        ValleyActiveSkill CardSkill(SkillCard card) => profile != null && profile.characterId == "panda"
            ? card.pandaSkill : card.skill;

        public void EquipSelected()
        {
            if (profile == null || !ValleyActiveSkills.Available(SelectedSkill, profile.characterId)) return;
            var skill = SelectedSkill;
            equipped.Assign(selectedSlot, equipped.At(selectedSlot) == skill ? ValleyActiveSkill.None : skill);
            equipped.Save(profile);
            RefreshEquip();
            ClearSelection();
        }

        void RefreshEquip()
        {
            string key = selectedSlot == 0 ? "Q" : "E";
            bool available = profile != null && ValleyActiveSkills.Available(SelectedSkill, profile.characterId);
            if (equipButton) equipButton.interactable = available;
            if (equipLabel) equipLabel.text = available && equipped.At(selectedSlot) == SelectedSkill ? key + "에서 해제" : key + "에 장착";
            PaintSlot(qSlotLabel, qSlotIcon, "Q", equipped.q, selectedSlot == 0);
            PaintSlot(eSlotLabel, eSlotIcon, "E", equipped.e, selectedSlot == 1);
        }

        void PaintSlot(Text label, Image icon, string key, ValleyActiveSkill skill, bool chosen)
        {
            bool illustrated = PaintIcon(icon, skill);
            if (!label) return;
            // 키는 기존 칸 아래 배지에 남기고 그림 위에는 이름을 겹치지 않습니다.
            label.text = illustrated ? "" : key + "\n" + (skill == ValleyActiveSkill.None ? "빈 칸" : ValleyActiveSkills.Label(skill));
            label.color = chosen ? new Color(1f, .85f, .53f) : new Color(.84f, .80f, .74f);
        }

        bool PaintIcon(Image icon, ValleyActiveSkill skill)
        {
            if (!icon) return false;
            var sprite = skill == ValleyActiveSkill.Whirlwind ? whirlwindIcon
                : skill == ValleyActiveSkill.SplitBlades ? summonHeadbuttIcon
                : skill == ValleyActiveSkill.DefiantBark ? (profile != null && profile.characterId == "panda" ? axeEnhancementIcon : swordEnhancementIcon)
                : skill == ValleyActiveSkill.BambooCage ? bambooCageIcon
                : skill == ValleyActiveSkill.BambooShove ? bambooShoveIcon
                : skill == ValleyActiveSkill.AxeHook ? axeHookIcon
                : skill == ValleyActiveSkill.Fury ? furyIcon : null;
            bool visible = sprite;
            icon.sprite = sprite;
            // 새 분풀이 그림에 붉은 효과가 포함되어 있어 원본 색으로 표시합니다.
            icon.color = Color.white;
            icon.enabled = visible;
            return visible;
        }

        void RefreshCards()
        {
            RefreshEquip();
            // 환생 미리보기에도 현재 선택한 스킬의 그림을 보여줍니다.
            PaintIcon(currentPreviewIcon, SelectedSkill);
            PaintIcon(inheritedPreviewIcon, SelectedSkill);
            if (ownTab) ownTab.SetEmphasis(!inherited);
            if (inheritedTab) inheritedTab.SetEmphasis(inherited);
            if (cards == null || cards.Length == 0) return;
            selected = Mathf.Clamp(selected, 0, cards.Length - 1);
            for (int i = 0; i < cards.Length; i++)
            {
                var card = cards[i];
                if (card == null) continue;
                // 같은 로비 카드의 버튼을 유지하면서 캐릭터별 고유 스킬로 전환합니다.
                var skill = CardSkill(card);
                // 판다 카드도 장착 칸과 같은 그림을 쓰고 이름은 그림 위에 겹치지 않습니다.
                bool panda = profile != null && profile.characterId == "panda";
                bool illustrated = panda && PaintIcon(card.pandaArtwork, skill);
                if (card.pandaArtwork) card.pandaArtwork.gameObject.SetActive(illustrated);
                if (card.nameLabel)
                {
                    card.nameLabel.gameObject.SetActive(panda && !illustrated && skill != ValleyActiveSkill.None);
                    card.nameLabel.text = skill == ValleyActiveSkill.DefiantBark ? "도끼 강화" : ValleyActiveSkills.Label(skill);
                }
                if (card.shibaArtwork) card.shibaArtwork.SetActive(profile != null && profile.characterId != "panda");
                // 빈 스킬 그림과 예시 레벨은 미리보기용이며 실제 습득 목록에 저장하지 않습니다.
                int level = Mathf.Max(2, card.previewLevel);
                // 고유 목록과 전승 목록은 별개이며, 현재 캐릭터의 레벨만 낮춰 재사용하지 않습니다.
                if (card.levelLabel) card.levelLabel.text = "Lv." + level;
                if (card.feedback) card.feedback.SetEmphasis(i == selected);
            }
            int current = Mathf.Max(2, cards[selected].previewLevel);
            if (currentSkillLevel) currentSkillLevel.text = "Lv." + current;
            if (inheritedSkillLevel) inheritedSkillLevel.text = "Lv." + (current - 1);
        }

        void OnRectTransformDimensionsChange() { if (opened) Fit(); }
        void Fit()
        {
            if (!layout) return;
            var viewport = ((RectTransform)transform).rect.size;
            var size = layout.sizeDelta;
            layout.localScale = Vector3.one * Mathf.Min(1, viewport.x * .98f / size.x, viewport.y * .98f / size.y);
        }

        void Update()
        {
            if (!opened) return;
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                consumedEscapeFrame = Time.frameCount;
                Close();
                return;
            }
            // 인벤토리와 상호 배타적으로 사용하는 미리보기 카메라는 열린 화면에서만 렌더링합니다.
            if (previewCamera && previewImage && previewImage.enabled && Time.unscaledTime >= nextPreview)
            {
                nextPreview = Time.unscaledTime + 1f / 30;
                previewCamera.Render();
            }
        }

        public void Close() { if (opened) gameObject.SetActive(false); }
        static void ClearSelection() { if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null); }
        void OnDisable()
        {
            if (!opened) return;
            opened = false;
            if (active == this) active = null;
            if (previewStage) previewStage.SetActive(false);
            for (int i = 0; i < lobbyContent.Length; i++)
                if (lobbyContent[i]) lobbyContent[i].SetActive(previousVisibility[i]);
            ClearSelection();
        }
    }
}
