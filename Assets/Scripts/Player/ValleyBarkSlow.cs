using UnityEngine;
using UnityEngine.AI;

namespace DogLife
{
    // 미리 배치한 발밑 표시와 이동 감속만 제어합니다. 공격 속도와 돌진은 바꾸지 않습니다.
    [DisallowMultipleComponent]
    public sealed class ValleyBarkSlow : MonoBehaviour
    {
        public CombatHealth health;
        public PlayerMotor motor;
        public NavMeshAgent agent;
        public ParticleSystem ankleSmoke;
        public ParticleSystemRenderer smokeRenderer;
        public Transform feet;
        public Vector3 visualScale = new Vector3(1.5f, .5f, 1.85f);
        float until, began, normalSpeed, appliedSpeed;
        bool agentSlowed, smoking;
        MaterialPropertyBlock properties;
        public float Remaining => health && !health.Dead ? Mathf.Max(0, until - Time.time) : 0;
        public float Multiplier { get; private set; } = 1;
        public bool Apply(float multiplier, float duration)
        {
            if (!isActiveAndEnabled || !health || health.Dead || !ValleyNetworkRules.CanDamage) return false;
            multiplier = Mathf.Min(Remaining > 0 ? Multiplier : 1, Mathf.Clamp(multiplier, .1f, 1));
            Multiplier = multiplier;
            until = Mathf.Max(until, Time.time + duration); began = Time.time;
            if (motor) motor.SetBarkMovementSlow(multiplier, Remaining);
            if (agent)
            {
                if (!agentSlowed) normalSpeed = agent.speed;
                appliedSpeed = normalSpeed * multiplier;
                agent.speed = appliedSpeed; agentSlowed = true;
            }
            return true;
        }
        // 클라이언트는 승인된 잔량으로 자기 이동과 발밑 연기만 재현합니다.
        internal void ApplyNetwork(float multiplier, float remaining)
        {
            remaining = health && !health.Dead ? Mathf.Max(0, remaining) : 0;
            if (remaining > Remaining + .1f) began = Time.time;
            until = Time.time + remaining;
            Multiplier = Mathf.Clamp(multiplier, .1f, 1);
            if (motor) motor.SetBarkMovementSlow(Multiplier, remaining);
        }
        void LateUpdate()
        {
            bool visible = Remaining > 0;
            if (!visible) RestoreSpeed();
            if (!ankleSmoke || !smokeRenderer) return;
            var anchor = feet ? feet : transform;
            // 월드 공간 입자는 발을 따라 생성되고, 이미 나온 연기는 짧게 뒤에 남습니다.
            ankleSmoke.transform.SetPositionAndRotation(anchor.position + Vector3.up * (visualScale.y * .4f + .08f), anchor.rotation);
            var parentScale = ankleSmoke.transform.parent ? ankleSmoke.transform.parent.lossyScale : Vector3.one;
            ankleSmoke.transform.localScale = new Vector3(visualScale.x / parentScale.x, visualScale.y / parentScale.y, visualScale.z / parentScale.z);
            if (properties == null) properties = new MaterialPropertyBlock();
            properties.SetFloat("_Strength", visible ? Mathf.Clamp01((Time.time - began) / .1f) * Mathf.Clamp01(Remaining / .3f) : 0);
            properties.SetFloat("_Age", Time.time - began);
            properties.SetFloat("_GroundY", anchor.position.y);
            smokeRenderer.SetPropertyBlock(properties);
            if (visible && !smoking) { ankleSmoke.Play(); smoking = true; }
            else if (!visible && smoking) StopSmoke();
        }
        void RestoreSpeed()
        {
            // 다른 행동이 별도로 속도를 바꿨다면 그 값을 덮어쓰지 않습니다.
            if (agentSlowed && agent && Mathf.Approximately(agent.speed, appliedSpeed)) agent.speed = normalSpeed;
            agentSlowed = false;
        }
        // 재적용 시 입자를 중복 재생하지 않고, 만료·사망 시 잔여 입자도 정리합니다.
        void StopSmoke()
        {
            if (ankleSmoke) ankleSmoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            smoking = false;
        }
        void Awake() { StopSmoke(); }
        void OnDisable() { until = 0; if (motor) motor.SetBarkMovementSlow(1, 0); RestoreSpeed(); StopSmoke(); }
    }
}
