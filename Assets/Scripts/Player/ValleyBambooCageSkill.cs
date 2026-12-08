using UnityEngine;

namespace DogLife
{
    // 로비에서 장착한 Q/E로 조준하고, 멀티 설치는 방장의 지형 검증 후 확정합니다.
    [DisallowMultipleComponent, DefaultExecutionOrder(450)]
    public sealed class ValleyBambooCageSkill : MonoBehaviour
    {
        public PlayerWeapons weapons;
        public ValleyCastAnimationPreview state;
        public ValleyWhirlwindPreview whirlwind;
        public ValleySplitBlades splitBlades;
        public ValleyBambooCage preview, cagePrefab;
        public Fusion.NetworkObject networkCagePrefab;
        public bool sceneTestQ;
        [Min(0)] public float cooldown = 15;
        public LayerMask groundMask = 1 << 8;
        public bool IsAiming { get; private set; }
        public bool PlacementValid { get; private set; }
        public Vector3 PlacementPoint { get; private set; }
        public ValleyBambooCage PlacedCage { get; private set; }
        ValleyNetworkActor actor;
        bool awaitingPlacement;
        float requestedAt;
        float nextReady;
        public float CooldownRemaining => ValleyNetworkRules.Active
            ? actor && actor.Ready ? actor.BambooCageCooldownRemaining : 0 : Mathf.Max(0, nextReady - Time.time);
        internal bool BlocksInput => IsAiming || awaitingPlacement;
        internal int EquippedSlot => splitBlades ? splitBlades.EquippedSkills.SlotOf(ValleyActiveSkill.BambooCage) : -1;

        readonly RaycastHit[] aimHits = new RaycastHit[64];
        readonly RaycastHit[] floorHits = new RaycastHit[32];
        readonly Collider[] overlaps = new Collider[32];
        float[] heights;
        Quaternion rotation;
        bool SceneTest => sceneTestQ && !ValleyNetworkRules.Active
            && gameObject.scene.path == "Assets/Scenes/SpringValley/SpringValley.unity";
        void Awake() { actor = GetComponentInParent<ValleyNetworkActor>(); }
        internal bool CanBeginState => (SceneTest || EquippedSlot >= 0) && isActiveAndEnabled && CooldownRemaining <= 0
            && gameObject.scene.name != "ValleyLobby" && state && state.CanStartState(allowAirborne: true)
            && (!whirlwind || !whirlwind.IsPlaying) && (!splitBlades || !splitBlades.OwnsSwordVisual)
            && (!state.potionUse || !state.potionUse.IsHolding);
        // 대나무 조준·설치는 점프 중에도 유지하고, 다른 스킬의 착지 조건은 그대로 둡니다.
        bool CanAim => CanBeginState && state.CanStartSkill(allowAirborne: true) && weapons && weapons.readInput
            && Cursor.lockState == CursorLockMode.Locked && (!state.potionUse || !state.potionUse.IsHolding)
            && (!ValleyNetworkRules.Active || (actor && actor.Ready && actor.IsLocal && !actor.ReturningToLobby));

        internal bool HandleInput()
        {
            if (!isActiveAndEnabled) return false;
            if (awaitingPlacement) return true;
            return ProcessInput(SceneTest ? Input.GetKeyDown(KeyCode.Q) : ValleyActiveSkills.Pressed(EquippedSlot), Input.GetMouseButtonDown(0),
                Input.GetMouseButtonDown(1) || Input.GetKeyDown(KeyCode.Escape));
        }
        // 키보드와 마우스가 같은 확정/취소 경로를 사용합니다.
        internal bool ProcessInput(bool key, bool confirm, bool cancel)
        {
            if (IsAiming)
            {
                if (cancel || !CanAim)
                { CancelPreview(); return true; }
                UpdatePreview(weapons.WeaponAimRay);
                if (key || confirm) ConfirmPlacement();
                return true;
            }
            if (!key) return false;
            BeginPreview(); return true;
        }
        public bool BeginPreview()
        {
            if (awaitingPlacement || !isActiveAndEnabled || !CanAim || !preview || !cagePrefab) return false;
            heights = new float[preview.StemCount];
            IsAiming = true; UpdatePreview(weapons.WeaponAimRay);
            if (ValleyNetworkRules.Active) actor.SetBambooAiming(true, EquippedSlot);
            return true;
        }
        public void CancelPreview() { ClosePreview(true); }
        void ClosePreview(bool notify)
        {
            bool wasAiming = IsAiming;
            IsAiming = false; PlacementValid = false;
            if (preview) preview.HidePreview();
            if (notify && wasAiming && actor && actor.Ready && actor.IsLocal && actor.Runner.IsRunning)
                actor.SetBambooAiming(false, EquippedSlot);
        }
        internal void ResolveNetworkPlacement() { awaitingPlacement = false; ClosePreview(false); }
        void LateUpdate()
        {
            if (awaitingPlacement && Time.unscaledTime - requestedAt > 2) awaitingPlacement = false;
            if (!IsAiming) return;
            if (!CanAim) { CancelPreview(); return; }
            // 카메라가 움직인 뒤 미리보기도 갱신해 중앙 십자와 같은 위치를 가리킵니다.
            UpdatePreview(weapons.WeaponAimRay);
        }
        internal void UpdatePreview(Ray ray)
        {
            if (!IsAiming) return;
            bool found = TryAimGround(ray, out var point);
            Vector3 facing = Vector3.ProjectOnPlane(point - transform.position, Vector3.up);
            rotation = Quaternion.LookRotation(facing.sqrMagnitude > .01f ? facing : Vector3.forward);
            PlacementPoint = point;
            PlacementValid = found && ValidateLayout(point, rotation);
            preview.ShowPreview(point, rotation, heights, PlacementValid);
        }
        bool TryAimGround(Ray ray, out Vector3 point)
        {
            // 스킬 사거리는 제한하지 않고, 커서 광선에 실제로 보이는 표면을 선택합니다.
            // Ignore Raycast 레이어의 파괴 파편은 조준과 재설치를 막지 않습니다.
            int count = Physics.RaycastNonAlloc(ray, aimHits, Mathf.Infinity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var hits = count == aimHits.Length
                ? Physics.RaycastAll(ray, Mathf.Infinity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) : aimHits;
            if (hits != aimHits) count = hits.Length;
            float nearest = float.PositiveInfinity; RaycastHit selected = default;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.distance >= nearest || hit.transform.IsChildOf(transform)
                    || IsOwnCage(hit.collider)) continue;
                nearest = hit.distance; selected = hit;
            }
            Vector3 forward = Vector3.ProjectOnPlane(ray.direction, Vector3.up).normalized;
            point = float.IsPositiveInfinity(nearest) ? transform.position + forward * 8 : selected.point;
            bool found = !float.IsPositiveInfinity(nearest);
            // 적을 조준한 경우에는 적 아래의 바닥에 놓습니다. 벽을 조준한 경우는 설치 불가입니다.
            bool supported = found && (selected.normal.y >= .2f || selected.collider.GetComponentInParent<CombatHealth>());
            if (!supported || !TryFindFloor(point, 1, 6, out var ground)) return false;
            point = ground.point;
            return true;
        }
        bool IsOwnCage(Collider item)
        {
            var cage = item.GetComponentInParent<ValleyBambooCage>();
            if (!cage) return false;
            if (cage == preview || cage == PlacedCage) return true;
            var network = cage.GetComponent<ValleyNetworkBambooCage>();
            return network && network.Object && network.Object.IsValid && actor && actor.Ready
                && network.Owner == actor.Object.InputAuthority;
        }
        bool TryFindFloor(Vector3 point, float above, float below, out RaycastHit floor)
        {
            // 언덕·계단에서는 줄기마다 지면 높이를 찾고, 겹친 층은 목표 높이에 가까운 면을 고릅니다.
            var ray = new Ray(point + Vector3.up * above, Vector3.down);
            int count = Physics.RaycastNonAlloc(ray, floorHits, above + below, groundMask, QueryTriggerInteraction.Ignore);
            var hits = count == floorHits.Length
                ? Physics.RaycastAll(ray, above + below, groundMask, QueryTriggerInteraction.Ignore) : floorHits;
            if (hits != floorHits) count = hits.Length;
            float nearest = float.PositiveInfinity;
            floor = default;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.normal.y < .2f || IsOwnCage(hit.collider)
                    || hit.collider.GetComponentInParent<CombatHealth>()) continue;
                float distance = Mathf.Abs(hit.point.y - point.y);
                if (distance >= nearest) continue;
                nearest = distance; floor = hit;
            }
            return !float.IsPositiveInfinity(nearest);
        }
        bool ValidateLayout(Vector3 point, Quaternion orientation)
        {
            // 카메라 조준으로 가림을 이미 확인하므로 발밑에서 다시 쏘는 언덕 차단 검사는 생략합니다.
            bool valid = true;
            for (int i = 0; i < preview.StemCount; i++)
            {
                var stem = point + orientation * preview.StemOffset(i);
                heights[i] = 0;
                if (!TryFindFloor(stem, 6, 6, out var floor))
                { valid = false; continue; }
                heights[i] = floor.point.y - point.y;
                // 대나무가 생기는 자리만 확인하므로 원 안의 적은 가둘 수 있고, 몸을 관통해 솟지는 않습니다.
                int count = Physics.OverlapCapsuleNonAlloc(floor.point + Vector3.up * .6f,
                    floor.point + Vector3.up * 2.5f, .16f, overlaps, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                if (count == overlaps.Length) { valid = false; continue; }
                for (int j = 0; j < count; j++)
                    // 받침 지형 자체와 낮은 요철은 허용하고 별도 벽·몸통과의 충돌만 차단합니다.
                    if (overlaps[j] != floor.collider && !IsOwnCage(overlaps[j])) valid = false;
            }
            return valid;
        }
        public bool ConfirmPlacement()
        {
            if (!IsAiming || !CanAim || !PlacementValid || !ValidateLayout(PlacementPoint, rotation)) return false;
            if (ValleyNetworkRules.Active)
            {
                awaitingPlacement = true; requestedAt = Time.unscaledTime;
                actor.PlaceBamboo(EquippedSlot, PlacementPoint, rotation.eulerAngles.y);
                ClosePreview(false); return true;
            }
            // Hierarchy에서 만든 프리팹만 복제합니다. 확정 입력으로 기본 공격을 함께 시작하지 않습니다.
            var cage = Instantiate(cagePrefab, PlacementPoint, rotation);
            cage.Place(PlacementPoint, rotation, heights);
            if (PlacedCage) PlacedCage.Break();
            PlacedCage = cage;
            // 조준·취소에는 소모하지 않고 설치가 끝난 순간부터 재사용 시간을 셉니다.
            nextReady = Time.time + cooldown;
            CancelPreview(); return true;
        }
        internal bool ValidateNetworkPlacement(Vector3 point, float yaw, out Vector3 snapped, out Quaternion facing, out float[] floors)
        {
            snapped = point; facing = Quaternion.identity; floors = null;
            if (!CanBeginState || !preview || !cagePrefab || !float.IsFinite(point.x) || !float.IsFinite(point.y)
                || !float.IsFinite(point.z) || !float.IsFinite(yaw) || point.sqrMagnitude > 1e10f) return false;
            if (!TryFindFloor(point, 1, 6, out var floor) || Mathf.Abs(floor.point.y - point.y) > .5f) return false;
            snapped = floor.point; facing = Quaternion.Euler(0, yaw, 0);
            heights = new float[preview.StemCount];
            if (!ValidateLayout(snapped, facing)) return false;
            floors = (float[])heights.Clone(); return true;
        }
        void OnDisable() { awaitingPlacement = false; CancelPreview(); }
        void OnApplicationFocus(bool focus) { if (!focus) CancelPreview(); }
    }
}
