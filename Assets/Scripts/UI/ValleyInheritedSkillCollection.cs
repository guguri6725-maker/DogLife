using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DogLife
{
    // 환생한 출처 캐릭터별 전승 목록 UI입니다. 행·필터·스크롤·이벤트는 Inspector에서 연결합니다.
    public sealed class ValleyInheritedSkillCollection : MonoBehaviour
    {
        [Serializable] public sealed class SourceGroup
        {
            public GameObject root, activeSection, passiveSection;
            public Text sourceLabel;
            public string sourceName;
            public bool rebirthCompleted;
            public bool example;
        }

        [Serializable] public sealed class Entry
        {
            public int sourceIndex;
            public bool passive;
            [Min(1)] public int inheritedLevel = 1;
            public Text levelLabel;
            public ValleyLobbyButtonFeedback feedback;
        }

        // 승인한 시안의 예시 데이터입니다. 실제 환생·스킬 저장 목록은 이후에 이 표시와 연결합니다.
        public SourceGroup[] sources;
        public Entry[] entries;
        public ValleyLobbyButtonFeedback[] filters;
        public ScrollRect scroll;
        public Text selectedSource, selectedLevel, detailHint;
        public GameObject detailCard, emptyState;
        int filter;
        int selected = -1;

        public void Show() { SetFilter(0); }

        public void SetFilter(int value)
        {
            filter = Mathf.Clamp(value, 0, 2);
            if (sources != null)
                for (int i = 0; i < sources.Length; i++)
                {
                    var source = sources[i];
                    if (source == null) continue;
                    bool active = HasEntries(i, false), passive = HasEntries(i, true);
                    if (source.root) source.root.SetActive(active || passive);
                    if (source.activeSection) source.activeSection.SetActive(active);
                    if (source.passiveSection) source.passiveSection.SetActive(passive);
                    if (source.sourceLabel)
                        source.sourceLabel.text = source.sourceName + (source.example ? " (예시)" : "");
                }
            if (filters != null)
                for (int i = 0; i < filters.Length; i++)
                    if (filters[i]) filters[i].SetEmphasis(i == filter);

            if (!Visible(selected))
            {
                selected = -1;
                if (entries != null)
                    for (int i = 0; i < entries.Length; i++)
                        if (Visible(i)) { selected = i; break; }
            }
            RefreshSelection();
            // 필터 변경 후 숨겨진 구역을 제외해 네이티브 LayoutGroup이 남은 카드를 가운데 정렬합니다.
            Canvas.ForceUpdateCanvases();
            if (scroll)
            {
                if (scroll.content) LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
                scroll.StopMovement();
                scroll.verticalNormalizedPosition = 1;
            }
            ClearFocus();
        }

        bool HasEntries(int source, bool passive)
        {
            if (entries == null) return false;
            for (int i = 0; i < entries.Length; i++)
                if (Visible(i) && entries[i].sourceIndex == source && entries[i].passive == passive) return true;
            return false;
        }

        bool Visible(int index)
        {
            if (entries == null || index < 0 || index >= entries.Length || entries[index] == null) return false;
            var entry = entries[index];
            if (sources == null || entry.sourceIndex < 0 || entry.sourceIndex >= sources.Length
                || sources[entry.sourceIndex] == null || !sources[entry.sourceIndex].rebirthCompleted) return false;
            return filter == 0 || (filter == 1 && !entry.passive) || (filter == 2 && entry.passive);
        }

        public void SelectSkill(int index)
        {
            if (!Visible(index)) return;
            selected = index;
            RefreshSelection();
            ClearFocus();
        }

        void RefreshSelection()
        {
            if (entries != null)
                for (int i = 0; i < entries.Length; i++)
                {
                    var entry = entries[i];
                    if (entry == null) continue;
                    // 전승된 시점의 레벨을 그대로 표시하며, 탭 이동마다 다시 1씩 차감하지 않습니다.
                    if (entry.levelLabel) entry.levelLabel.text = "Lv." + Mathf.Max(1, entry.inheritedLevel);
                    if (entry.feedback) entry.feedback.SetEmphasis(i == selected && Visible(i));
                }
            bool available = Visible(selected);
            if (emptyState) emptyState.SetActive(!available);
            if (detailCard) detailCard.SetActive(available);
            if (!available)
            {
                if (selectedSource) selectedSource.text = "";
                if (selectedLevel) selectedLevel.text = "";
                if (detailHint) detailHint.text = "";
                return;
            }
            var chosen = entries[selected];
            var source = sources[chosen.sourceIndex];
            if (selectedSource)
                selectedSource.text = source.sourceName + (source.example ? " (예시)" : "")
                    + " · " + (chosen.passive ? "패시브" : "액티브");
            if (selectedLevel) selectedLevel.text = "전승 Lv." + Mathf.Max(1, chosen.inheritedLevel);
            if (detailHint) detailHint.text = "다른 캐릭터도 장착할 수 있습니다";
        }

        static void ClearFocus() { if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null); }
    }
}
