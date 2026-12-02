using System.Collections.Generic;
using Fusion;
using UnityEngine;

namespace DogLife
{
    // 수량과 소유자를 방장이 저장해 다른 접속자의 F 입력으로 가져갈 수 없게 합니다.
    public sealed class ValleyNetworkDrop : NetworkBehaviour
    {
        public ValleyWorldItem item;
        public InventoryWeapon weapon;
        [Networked] public Vector3 Placement { get; set; }
        [Networked] public Quaternion Orientation { get; set; }
        [Networked] public int Owner { get; set; }
        [Networked] public int Count { get; set; }
        [Networked] public NetworkString<_64> InstanceId { get; set; }
        static readonly List<ValleyNetworkDrop> active = new List<ValleyNetworkDrop>();
        public override void Spawned()
        {
            transform.SetPositionAndRotation(Placement,Orientation);
            active.Add(this); item.Initialize(weapon, InstanceId.ToString(), Count, transform.position);
        }
        public override void Despawned(NetworkRunner runner, bool hasState) { active.Remove(this); }
        void OnDestroy() { active.Remove(this); }
        public static ValleyNetworkDrop Find(int id) => active.Find(p => p && p.Object && (int)p.Object.Id.Raw == id);
        public bool IsOwner(ValleyNetworkActor actor) => actor && actor.Ready && actor.Object.InputAuthority.PlayerId == Owner;
        public bool CanRecover(ValleyNetworkActor actor)
        {
            if (!IsOwner(actor) || actor.Health.Dead || !item.Available) return false;
            var from = actor.motor.transform.position;
            if (Mathf.Abs(from.y - transform.position.y) > 1.3f || Vector3.ProjectOnPlane(from - transform.position, Vector3.up).sqrMagnitude > 2.3f * 2.3f) return false;
            foreach (var hit in Physics.RaycastAll(from + Vector3.up * .65f, (item.PromptPosition - from - Vector3.up * .65f).normalized,
                Vector3.Distance(from + Vector3.up * .65f, item.PromptPosition), ~0, QueryTriggerInteraction.Ignore))
                if (!hit.transform.IsChildOf(actor.motor.transform) && !hit.transform.IsChildOf(transform) && !hit.collider.GetComponentInParent<ValleyWorldItem>()) return false;
            return true;
        }
        public void Remove() { if (HasStateAuthority) Runner.Despawn(Object); }
        public override void Render()
        {
            if (HasStateAuthority) Count = item.PotionCount;
            else item.ApplyNetworkCount(Count);
        }
    }
}
