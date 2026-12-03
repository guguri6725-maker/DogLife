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
            var profile = ValleyCharacterProfile.Load();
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
            if (equipButton) equipButton.interactable = false;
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

        void RefreshCards()
        {
            if (ownTab) ownTab.SetEmphasis(!inherited);
            if (inheritedTab) inheritedTab.SetEmphasis(inherited);
            if (cards == null || cards.Length == 0) return;
            selected = Mathf.Clamp(selected, 0, cards.Length - 1);
            for (int i = 0; i < cards.Length; i++)
            {
                var card = cards[i];
                if (card == null) continue;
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
