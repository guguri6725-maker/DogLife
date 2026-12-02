using UnityEngine;

namespace DogLife
{
    // Hierarchy의 도착 지점을 이용하는 보스 전투 테스트 단축키입니다.
    public sealed class GuardianBossShortcut : MonoBehaviour
    {
        [SerializeField] PlayerMotor player;
        [SerializeField] Transform arrival;
        [SerializeField] PlayerCamera gameplayCamera;
        [SerializeField] KeyCode shortcut = KeyCode.L;
        readonly Collider[] blockers = new Collider[32];

        public Transform NetworkArrival => arrival;
        void Update()
        {
            if (Input.GetKeyDown(shortcut)) TryTeleport();
        }

        public bool TryTeleport()
        {
            if(ValleyNetworkRules.Active) { var actor=ValleyNetworkActor.Local;return actor&&actor.Request(ValleyNetworkActor.Command.BossTravel); }
            if (!Application.isPlaying || !isActiveAndEnabled || !player || !arrival
                || !player.isActiveAndEnabled || !player.readInput || Time.timeScale <= 0
                || SkillWindow.BlocksGameplayInput) return false;
            var health = player.GetComponent<CombatHealth>();
            if (health && health.Dead) return false;
            var body = player.GetComponent<Rigidbody>();
            var capsule = player.GetComponent<CapsuleCollider>();
            if (!body || body.isKinematic || !capsule) return false;

            // 지면 높이를 확인하고 캡슐 전체가 비어 있을 때만 이동합니다.
            if (!Physics.Raycast(arrival.position + Vector3.up * 20, Vector3.down,
                out var ground, 40, player.groundMask, QueryTriggerInteraction.Ignore)) return false;
            var bounds = capsule.bounds;
            Vector3 destination = ground.point + Vector3.up * (player.transform.position.y - bounds.min.y + .08f);
            Vector3 center = destination + bounds.center - player.transform.position;
            float radius = Mathf.Max(bounds.extents.x, bounds.extents.z);
            float axis = Mathf.Max(0, bounds.extents.y - radius);
            int count = Physics.OverlapCapsuleNonAlloc(center + Vector3.up * axis,
                center - Vector3.up * axis, radius, blockers, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == blockers.Length) return false;
            for (int i = 0; i < count; i++)
                if (blockers[i] && !blockers[i].transform.IsChildOf(player.transform)) return false;

            var combat = player.GetComponent<BasicWeaponCombat>();
            var spirit = player.GetComponent<PlayerSpiritVisual>();
            var water = player.GetComponent<PlayerWaterMovement>();
            var feedback = player.GetComponent<CombatFeedback>();
            bool restoreSpirit = spirit && spirit.enabled;
            bool captured = Cursor.lockState == CursorLockMode.Locked;
            if (combat) combat.Cancel();
            CombatFeedback.CancelGlobalHitSlow();
            if (feedback) feedback.CancelHitStop();
            // 대시 입자 경로·관성·턱 오르기를 정리해 이전 위치로 끌려가지 않게 합니다.
            if (restoreSpirit) spirit.enabled = false;
            player.StopForAttack();
            player.enabled = false;
            if (water) water.Leave();
            body.position = destination;
            player.transform.position = destination;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
            player.enabled = true;
            player.Face(arrival.forward);
            if (restoreSpirit) spirit.enabled = true;

            // 카메라도 도착 위치에서 새로 추적하여 긴 이동 보간을 없앱니다.
            if (gameplayCamera && gameplayCamera.enabled)
            {
                gameplayCamera.enabled = false;
                gameplayCamera.yaw = arrival.eulerAngles.y;
                gameplayCamera.pitch = 12;
                var view = gameplayCamera.GetComponent<Camera>();
                gameplayCamera.BlendFromCinematic(0, view ? view.fieldOfView : 60);
                gameplayCamera.enabled = true;
                gameplayCamera.CaptureCursor(captured);
            }
            return true;
        }
    }
}
