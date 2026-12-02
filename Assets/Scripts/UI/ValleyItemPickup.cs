using UnityEngine;
using UnityEngine.UI;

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
        public ValleyCorpseWindow corpseWindow;
        public Image searchProgress, searchTrack;
        [Min(.1f)] public float corpseSearchDuration = 2;
        public KeyCode pickupKey = KeyCode.F;
        [Min(.1f)] public float pickupDistance = 2.2f;
        [Min(.1f)] public float maximumHeightDifference = 1.25f;
        public Vector2 screenOffset = new Vector2(0, 26);
        public LayerMask obstacleMask = ~0;
        public ValleyWorldItem Target { get; private set; }
        public SoloPlayerCorpse CorpseTarget { get; private set; }
        readonly RaycastHit[] hits = new RaycastHit[32];
        SoloPlayerCorpse searchingCorpse;
        static ValleyItemPickup activeSearch;
        public static bool BlocksAttack => (activeSearch && activeSearch.searchingCorpse) || ValleyCorpseWindow.BlocksInput;
        public static bool BlocksAttackFor(Component actor) => BlocksAttack && actor && ValleyInventory.Instance
            && ValleyInventory.Instance.inventory && actor.transform == ValleyInventory.Instance.inventory.transform;
        float searchElapsed;
        public float SearchProgress => searchingCorpse ? Mathf.Clamp01(searchElapsed / Mathf.Max(.1f, corpseSearchDuration)) : 0;

        bool CanInteract => inventoryUI && inventoryUI.inventory && inventoryUI.health && !inventoryUI.health.Dead
            && Time.timeScale > 0 && !ValleyInventory.BlocksInput && !SkillWindow.BlocksGameplayInput
            && !GameSettingsWindow.BlocksGameplayInput && !EconomyWindow.BlocksInput
            && !StoryBook.BlocksInput && !BossCinematicUI.Hidden && !SeasonLoadingScreen.IsLoading
            && !BossMemoryPickup.InputConsumed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSearch() { activeSearch = null; }
        void Awake() { CancelSearch(); HidePrompt(); }
        void Update()
        {
            AdvanceInteraction(Input.GetKeyDown(pickupKey), Time.unscaledDeltaTime);
        }
        // F 한 번으로 자동 조사하고, 다시 누르거나 조사 가능한 범위를 벗어나면 취소합니다.
        void AdvanceInteraction(bool pressed, float deltaTime)
        {
            if (searchingCorpse && (pressed || !CanInteract || !CanReachCorpse(searchingCorpse)))
            {
                CancelSearch();
                Target = FindTarget();
                return; // 취소한 입력으로 다른 대상을 바로 조사하거나 줍지 않습니다.
            }
            Target = FindTarget();
            if (!searchingCorpse && pressed)
            {
                if (CorpseTarget)
                {
                    if (ValleyNetworkRules.Active) ValleyNetworkActor.Local?.StartCorpseSearch(CorpseTarget);
                    searchingCorpse = CorpseTarget; searchElapsed = 0; activeSearch = this;
                    // 조사 시작 시 진행 중이던 공격·차징도 끊습니다.
                    var combat = inventoryUI.inventory.GetComponent<BasicWeaponCombat>();
                    if (combat) combat.Cancel();
                }
                else if (Target) TryPickup();
            }
            if (!searchingCorpse) return;
            searchElapsed += Mathf.Max(0, deltaTime);
            if (searchProgress) searchProgress.fillAmount = SearchProgress;
            if (searchElapsed >= Mathf.Max(.1f, corpseSearchDuration))
            {
                var corpse = searchingCorpse; CancelSearch(false);
                if (corpseWindow && corpseWindow.Open(corpse)) { CorpseTarget = null; HidePrompt(); }
                else if (ValleyNetworkRules.Active) ValleyNetworkActor.Local?.EndCorpseSearch();
            }
        }
        void CancelSearch(bool notify = true)
        {
            if (notify && searchingCorpse && ValleyNetworkRules.Active) ValleyNetworkActor.Local?.EndCorpseSearch();
            if (activeSearch == this) activeSearch = null;
            searchingCorpse = null; searchElapsed = 0;
            if (searchProgress) searchProgress.fillAmount = 0;
        }
        void LateUpdate()
        {
            Target = FindTarget();
            if (searchTrack) searchTrack.gameObject.SetActive(CorpseTarget);
            if (searchProgress) searchProgress.gameObject.SetActive(CorpseTarget);
            if (!prompt || !promptCanvas || (!Target && !CorpseTarget)) { HidePrompt(); return; }
            var uiCamera = promptCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : promptCanvas.worldCamera;
            Vector3 screen = viewCamera.WorldToScreenPoint(CorpseTarget ? CorpseTarget.PromptPosition : Target.PromptPosition);
            if (screen.z <= 0) { HidePrompt(); return; }
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)prompt.parent,
                screen, uiCamera, out var local)) { HidePrompt(); return; }
            prompt.anchoredPosition = local + screenOffset;
            if (!prompt.gameObject.activeSelf) prompt.gameObject.SetActive(true);
        }
        public bool TryPickup()
        {
            // 누르는 순간 다시 거리와 가림을 확인해 이전 프레임의 대상을 원격 획득하지 않습니다.
            Target = FindTarget();
            // 시체는 위의 2초 조사 경로를 통해서만 열고, 바닥 아이템은 기존 한 번 누르기를 유지합니다.
            if (CorpseTarget) return false;
            if (!Target || !inventoryUI.TryReceiveWorldItem(Target)) return false;
            if (!Target || !Target.Available) { Target = null; HidePrompt(); }
            return true;
        }
        ValleyWorldItem FindTarget()
        {
            CorpseTarget = null;
            if (!CanInteract || !viewCamera) return null;
            // 조사 중에는 조준점이 옮겨져도 처음 선택한 시체를 유지합니다.
            if (searchingCorpse)
            {
                if (CanReachCorpse(searchingCorpse)) CorpseTarget = searchingCorpse;
                return null;
            }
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
                var netDrop=item.GetComponent<ValleyNetworkDrop>(); if(ValleyNetworkRules.Active && (!netDrop || !netDrop.IsOwner(ValleyNetworkActor.Local)))continue;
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
                if (Obstructed(player.position + Vector3.up * .65f, anchor, player, item.transform)
                    || Obstructed(viewCamera.transform.position, anchor, player, item.transform)) continue;
                bestAimDistance = aimDistance; bestWorldDistance = distance; nearest = item;
            }
            // 아이템과 시체를 함께 비교하므로 F 한 번에 두 대상을 동시에 처리하지 않습니다.
            if (corpseWindow)
                foreach (var corpse in SoloPlayerCorpse.Active)
                {
                    if (!CanReachCorpse(corpse)) continue;
                    Vector3 viewport = viewCamera.WorldToViewportPoint(corpse.PromptPosition);
                    if (viewport.z <= 0 || viewport.x < .02f || viewport.x > .98f || viewport.y < .03f || viewport.y > .94f) continue;
                    float aim = ((Vector2)viewCamera.WorldToScreenPoint(corpse.PromptPosition) - cursor).sqrMagnitude;
                    if (aim >= bestAimDistance) continue;
                    bestAimDistance = aim; CorpseTarget = corpse; nearest = null;
                }
            return nearest;
        }
        public bool CanReachCorpse(SoloPlayerCorpse corpse, bool checkCamera = true)
        {
            if (!corpse || !corpse.Available || !inventoryUI || !inventoryUI.inventory || (checkCamera && !viewCamera)) return false;
            var player = inventoryUI.inventory.transform;
            if (corpse.transform == player) return false;
            Vector3 delta = corpse.PromptPosition - (player.position - Vector3.up * .65f);
            if (Mathf.Abs(delta.y) > maximumHeightDifference) return false;
            delta.y = 0;
            return delta.sqrMagnitude <= pickupDistance * pickupDistance
                && !Obstructed(player.position + Vector3.up * .1f, corpse.PromptPosition, player, corpse.transform)
                && (!checkCamera || !Obstructed(viewCamera.transform.position, corpse.PromptPosition, player, corpse.transform));
        }
        bool Obstructed(Vector3 from, Vector3 to, Transform player, Transform item)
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
                if (!hit || hit.transform.IsChildOf(player) || hit.transform.IsChildOf(item)) continue;
                if (hit.GetComponentInParent<ValleyWorldItem>()) continue;
                return true;
            }
            return false;
        }
        void HidePrompt() { if (prompt && prompt.gameObject.activeSelf) prompt.gameObject.SetActive(false); }
        void OnDisable() { CancelSearch(); Target = null; CorpseTarget = null; HidePrompt(); }
    }
}
