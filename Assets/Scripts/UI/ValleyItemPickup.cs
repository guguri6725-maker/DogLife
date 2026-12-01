using UnityEngine;

namespace DogLife
{
    [DefaultExecutionOrder(100)]
    // F 그림과 크기·투명도는 Hierarchy에 저장하고 여기서는 대상과 화면 위치만 갱신합니다.
    public sealed class ValleyItemPickup : MonoBehaviour
    {
        public ValleyInventory inventoryUI;
        public Camera viewCamera;
        public Canvas promptCanvas;
        public RectTransform prompt;
        public KeyCode pickupKey = KeyCode.F;
        [Min(.1f)] public float pickupDistance = 2.2f;
        [Min(.1f)] public float maximumHeightDifference = 1.25f;
        public Vector2 screenOffset = new Vector2(0, 26);
        public LayerMask obstacleMask = ~0;
        public ValleyWorldItem Target { get; private set; }
        readonly RaycastHit[] hits = new RaycastHit[32];

        bool CanInteract => inventoryUI && inventoryUI.inventory && inventoryUI.health && !inventoryUI.health.Dead
            && Time.timeScale > 0 && !ValleyInventory.BlocksInput && !SkillWindow.BlocksGameplayInput
            && !GameSettingsWindow.BlocksGameplayInput && !EconomyWindow.BlocksInput
            && !StoryBook.BlocksInput && !BossCinematicUI.Hidden && !SeasonLoadingScreen.IsLoading
            && !BossMemoryPickup.InputConsumed;

        void Awake() { HidePrompt(); }
        void Update()
        {
            if (Input.GetKeyDown(pickupKey)) TryPickup();
        }
        void LateUpdate()
        {
            Target = FindTarget();
            if (!prompt || !promptCanvas || !Target) { HidePrompt(); return; }
            var uiCamera = promptCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : promptCanvas.worldCamera;
            Vector2 screen = viewCamera.WorldToScreenPoint(Target.PromptPosition);
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)prompt.parent,
                screen, uiCamera, out var local)) { HidePrompt(); return; }
            prompt.anchoredPosition = local + screenOffset;
            if (!prompt.gameObject.activeSelf) prompt.gameObject.SetActive(true);
        }
        public bool TryPickup()
        {
            // 누르는 순간 다시 거리와 가림을 확인해 이전 프레임의 대상을 원격 획득하지 않습니다.
            Target = FindTarget();
            if (!Target || !inventoryUI.TryReceiveWorldItem(Target)) return false;
            if (!Target || !Target.Available) { Target = null; HidePrompt(); }
            return true;
        }
        ValleyWorldItem FindTarget()
        {
            if (!CanInteract || !viewCamera) return null;
            var player = inventoryUI.inventory.transform;
            float maximumDistance = pickupDistance * pickupDistance;
            float bestAimDistance = float.PositiveInfinity, bestWorldDistance = float.PositiveInfinity;
            // 잠긴 커서는 중앙 십자, 풀린 커서는 마우스 위치를 기준으로 가까운 아이템을 고릅니다.
            Vector2 cursor = Cursor.lockState == CursorLockMode.Locked
                ? viewCamera.pixelRect.center : (Vector2)Input.mousePosition;
            ValleyWorldItem nearest = null;
            foreach (var item in ValleyWorldItem.ActiveItems)
            {
                if (!item || !item.Available) continue;
                Vector3 delta = item.transform.position - player.position;
                if (Mathf.Abs(delta.y) > maximumHeightDifference) continue;
                delta.y = 0;
                float distance = delta.sqrMagnitude;
                if (distance > maximumDistance) continue;
                var anchor = item.PromptPosition;
                var viewport = viewCamera.WorldToViewportPoint(anchor);
                if (viewport.z <= 0 || viewport.x < .02f || viewport.x > .98f || viewport.y < .03f || viewport.y > .94f) continue;
                Vector2 itemScreen = viewCamera.WorldToScreenPoint(item.AimPosition);
                float aimDistance = (itemScreen - cursor).sqrMagnitude;
                // 줍기 거리 안에서는 조준점 거리가 우선이고, 같은 위치에 겹쳤을 때만 몸과의 거리를 비교합니다.
                if (aimDistance > bestAimDistance
                    || (Mathf.Approximately(aimDistance, bestAimDistance) && distance >= bestWorldDistance)) continue;
                if (Obstructed(player.position + Vector3.up * .65f, anchor, player, item)
                    || Obstructed(viewCamera.transform.position, anchor, player, item)) continue;
                bestAimDistance = aimDistance; bestWorldDistance = distance; nearest = item;
            }
            return nearest;
        }
        bool Obstructed(Vector3 from, Vector3 to, Transform player, ValleyWorldItem item)
        {
            // 벽 너머 아이템은 표시하지 않으며 플레이어 자신의 충돌체는 제외합니다.
            Vector3 delta = to - from;
            float length = delta.magnitude;
            if (length < .05f) return false;
            int count = Physics.RaycastNonAlloc(from, delta / length, hits, length - .04f,
                obstacleMask, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return true;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i].collider;
                if (!hit || hit.transform.IsChildOf(player) || hit.transform.IsChildOf(item.transform)) continue;
                if (hit.GetComponentInParent<ValleyWorldItem>()) continue;
                return true;
            }
            return false;
        }
        void HidePrompt() { if (prompt && prompt.gameObject.activeSelf) prompt.gameObject.SetActive(false); }
        void OnDisable() { Target = null; HidePrompt(); }
    }
}
