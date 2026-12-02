using System.Collections.Generic;
using UnityEngine;

namespace DogLife
{
    public sealed partial class ValleyInventory
    {
        public RectTransform possessionsPanel, corpseInventoryAnchor;
        public GameObject characterPanel;
        Vector2 normalPossessionsPosition;
        bool inspectionLayout, characterWasVisible;

        // 조사 중에는 Hierarchy에 지정한 왼쪽 위치로 내 소지품을 옮기고 캐릭터 정보는 접습니다.
        public void SetInspectionLayout(bool value)
        {
            if (inspectionLayout == value || !possessionsPanel || !corpseInventoryAnchor) return;
            inspectionLayout = value;
            if (value)
            {
                normalPossessionsPosition = possessionsPanel.anchoredPosition;
                characterWasVisible = characterPanel && characterPanel.activeSelf;
                if (characterPanel) characterPanel.SetActive(false);
                possessionsPanel.anchoredPosition = corpseInventoryAnchor.anchoredPosition;
            }
            else
            {
                possessionsPanel.anchoredPosition = normalPossessionsPosition;
                if (characterPanel) characterPanel.SetActive(characterWasVisible);
            }
        }
        public SoloPlayerCorpse.BagEntry[] CaptureCorpseEquipment()
        {
            Refresh();
            var equipment = new SoloPlayerCorpse.BagEntry[5];
            for (int i = 0; i < 2; i++)
                equipment[i] = new SoloPlayerCorpse.BagEntry { weapon = inventory.FindInstance(inventory.SlotInstanceId(i)) };
            for (int i = 0; i < 3; i++)
                equipment[i + 2] = new SoloPlayerCorpse.BagEntry { potions = PotionCountInSlot(i) };
            return equipment;
        }
        // 사망 순간 가방에 있던 것만 복사합니다. 장착 무기와 물약 슬롯은 제외합니다.
        public SoloPlayerCorpse.BagEntry[] CaptureCorpseBag()
        {
            Refresh();
            var contents = new List<SoloPlayerCorpse.BagEntry>();
            foreach (string id in ids)
                if (positions.TryGetValue(id, out var at))
                    contents.Add(new SoloPlayerCorpse.BagEntry {
                        weapon = inventory.FindInstance(id), potions = FindPotionStack(id)?.count ?? 0,
                        position = at, size = Footprint(id)
                    });
            return contents.ToArray();
        }
    }
}
