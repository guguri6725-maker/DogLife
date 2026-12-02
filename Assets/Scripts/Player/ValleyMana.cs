using UnityEngine;

namespace DogLife
{
    // 새 계곡 게임의 마나입니다. 스킬 소모량은 각 스킬에서 TrySpend로 결정합니다.
    public sealed class ValleyMana : MonoBehaviour
    {
        [Min(1)] public float maximum = 100;
        [Min(0)] public float regeneration;
        public float Current { get; private set; }
        void Awake() { Current = maximum; }
        public void ApplyNetworkValue(float value) { Current = Mathf.Clamp(value, 0, maximum); }
        void Update() { if(!ValleyNetworkRules.CanDamage)return; Current = Mathf.Clamp(Current + regeneration * Time.deltaTime, 0, maximum); }
        public bool TrySpend(float amount)
        {
            if (amount < 0 || Current < amount) return false;
            Current -= amount; return true;
        }
        public void Restore(float amount) { Current = Mathf.Clamp(Current + Mathf.Max(0, amount), 0, maximum); }
    }
}
