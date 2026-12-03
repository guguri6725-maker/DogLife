using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace DogLife
{
    // 상단 UI와 창 참조는 Hierarchy/Inspector에서 연결하고, 현재 열린 창만 강조합니다.
    [DisallowMultipleComponent]
    public sealed class ValleyLobbyHeader : MonoBehaviour
    {
        [Serializable] public sealed class Tab
        {
            public ValleyLobbyButtonFeedback feedback;
            public GameObject[] windows;
        }

        public Tab[] tabs;
        public ValleyLobbyButtonFeedback settingsFeedback;
        public ValleyLobbyButtonFeedback homeFeedback;
        public ValleyCharacterRoster roster;
        public ValleyShopWindow shop;
        public ValleyCustomLobbyWindow custom;
        public ValleyLobbyInventoryWindow inventory;
        public ValleyLobbySkillWindow skills;
        public Text goldAmount;
        [SerializeField, Min(0)] int displayedGold;

        void OnEnable() { SetGoldAmount(displayedGold); }

        // LOBBY 버튼은 Inspector에서 연결하며, 각 창의 닫기 동작으로 카메라와 로비 표시를 복원합니다.
        public void ReturnToLobby()
        {
            if (GameSettingsWindow.IsOpen)
            {
                GameSettingsWindow.Instance.Close();
                if (GameSettingsWindow.IsOpen) return;
            }
            if (custom && ValleyCustomLobbyWindow.IsOpen) custom.Close();
            if (inventory) inventory.Close();
            if (skills) skills.Close();
            if (shop) shop.Close();
            if (roster) roster.Close();
            if (UnityEngine.EventSystems.EventSystem.current)
                UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
        }

        // 나중에 로비 재화 시스템에서 표시값을 전달합니다. 이 UI는 골드를 소비하거나 저장하지 않습니다.
        public void SetGoldAmount(int amount)
        {
            displayedGold = Mathf.Max(0, amount);
            if (goldAmount) goldAmount.text = displayedGold.ToString("N0", CultureInfo.InvariantCulture);
        }

        void LateUpdate()
        {
            bool settingsOpen = GameSettingsWindow.IsOpen;
            bool anyOpen = settingsOpen || ValleyCustomLobbyWindow.IsOpen;
            if (tabs != null)
                foreach (var tab in tabs)
                {
                    bool selected = false;
                    if (!settingsOpen && tab.windows != null)
                        foreach (var window in tab.windows)
                            if (window && window.activeInHierarchy) { selected = true; break; }
                    anyOpen |= selected;
                    if (tab.feedback) tab.feedback.SetEmphasis(selected);
                }
            if (settingsFeedback) settingsFeedback.SetEmphasis(settingsOpen);
            if (homeFeedback) homeFeedback.SetEmphasis(!anyOpen);
        }

        void OnDisable()
        {
            if (tabs != null)
                foreach (var tab in tabs)
                    if (tab.feedback) tab.feedback.SetEmphasis(false);
            if (settingsFeedback) settingsFeedback.SetEmphasis(false);
            if (homeFeedback) homeFeedback.SetEmphasis(false);
        }
    }
}
