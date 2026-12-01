using UnityEngine;

namespace DogLife
{
    // 숲 괴물 전용: 부위 반응, 목재 파편, 제한된 흔적 풀과 누적 무력화.
    [DefaultExecutionOrder(18000)]
    public sealed class ForestGuardianHitResponse : MonoBehaviour
    {
        public Transform body;
        public Transform[] reactionBones = new Transform[0];
        public Renderer[] scars = new Renderer[0];
        public ParticleSystem splinters;
        public ForestGuardianTargetSlam attack;
        public float staggerThreshold = 100, staggerSeconds = 1.1f;
        public float StaggerUntil { get; private set; }
        public bool Staggered => Time.time < StaggerUntil;
        public float Poise => poise;
        Transform hitBone, weapon;
        Quaternion hitBase, bodyBase, weaponBase;
        bool hitApplied, bodyApplied, weaponApplied;
        float hitAt = -100, weaponAt = -100, power, poise, lastHit, immuneUntil, staggerAt;
        Vector3 axis;
        int scarIndex;
        float[] scarEnds;
        Transform[] scarBones;
        Vector3[] scarPositions;
        Quaternion[] scarRotations;
        MaterialPropertyBlock block;

        void Awake()
        {
            int n = scars == null ? 0 : scars.Length;
            scarEnds = new float[n]; scarBones = new Transform[n];
            scarPositions = new Vector3[n]; scarRotations = new Quaternion[n];
            block = new MaterialPropertyBlock();
            foreach (var r in scars) if (r) r.enabled = false;
        }

        public void Receive(Vector3 point, Vector3 direction, float strength, Transform attacker, bool melee)
        {
            RestorePose();
            hitBone = body; float nearest = float.PositiveInfinity;
            foreach (var b in reactionBones)
                if (b && (b.position - point).sqrMagnitude < nearest)
                { nearest = (b.position - point).sqrMagnitude; hitBone = b; }
            power = Mathf.Clamp(strength, .5f, 1.8f); hitAt = Time.time;
            axis = Vector3.Cross(Vector3.up, direction.normalized);
            if (axis.sqrMagnitude < .01f) axis = transform.right;
            if (hitBone && hitBone.parent) axis = hitBone.parent.InverseTransformDirection(axis);
            if (Time.time - lastHit > 5) poise = 0;
            lastHit = Time.time;
            if (Time.time >= immuneUntil) poise = Mathf.Min(staggerThreshold, poise + (melee ? 18 : 8) * power);
            // 직접 근접 명중에만 무기 저항감을 더합니다. 소환체와 발사체에는 적용하지 않습니다.
            if (melee && attacker && attacker.TryGetComponent<PlayerWeapons>(out var weapons))
            { weapon = weapons.weaponSocket; weaponAt = Time.time; }
            if (splinters)
            {
                if (!splinters.isPlaying) splinters.Play(false);
                for (int i = 0; i < (power >= 1.4f ? 20 : 10); i++)
                {
                    var p = new ParticleSystem.EmitParams
                    {
                        position = point, velocity = -direction.normalized * Random.Range(.5f, 1.8f)
                            + Random.insideUnitSphere * 1.4f + Vector3.up,
                        startLifetime = Random.Range(.4f, .85f), startSize = Random.Range(.05f, .13f),
                        startColor = new Color(.55f, .34f, .16f, 1), rotation = Random.value * 360
                    };
                    splinters.Emit(p, 1);
                }
            }
            if (scars.Length > 0 && hitBone)
            {
                int i = scarIndex++ % scars.Length;
                Vector3 normal = direction.sqrMagnitude > .001f ? -direction.normalized : -transform.forward;
                var rotation = Quaternion.LookRotation(-normal, Vector3.up);
                scarBones[i] = hitBone;
                scarPositions[i] = hitBone.InverseTransformPoint(point + normal * .025f);
                scarRotations[i] = Quaternion.Inverse(hitBone.rotation) * rotation;
                scarEnds[i] = Time.time + 2.5f;
                scars[i].enabled = true;
            }
        }

        void RestorePose()
        {
            if (bodyApplied && body) body.localRotation = bodyBase;
            if (hitApplied && hitBone) hitBone.localRotation = hitBase;
            if (weaponApplied && weapon) weapon.localRotation = weaponBase;
            hitApplied = bodyApplied = weaponApplied = false;
        }
        void Update()
        {
            RestorePose();
            if (poise >= staggerThreshold && Time.time >= immuneUntil && (!attack || attack.CanStagger))
            {
                poise = 0; staggerAt = Time.time; StaggerUntil = Time.time + staggerSeconds;
                immuneUntil = StaggerUntil + 7;
                if (attack) attack.SuspendUntil(StaggerUntil);
            }
        }
        void LateUpdate()
        {
            float t = (Time.time - hitAt) / .24f;
            if (hitBone && t >= 0 && t < 1)
            {
                hitBase = hitBone.localRotation;
                float envelope = Mathf.Sin(Mathf.PI * Mathf.Sqrt(t)) * (1 - t);
                float resistance = attack && (attack.IsAttacking || (attack.charge && attack.charge.Active)
                    || (attack.roar && attack.roar.Active)) ? .25f : 1;
                hitBone.localRotation = Quaternion.AngleAxis(4 * power * envelope * resistance, axis) * hitBase;
                hitApplied = true;
            }
            if (Staggered && body)
            {
                bodyBase = body.localRotation;
                float u = (Time.time - staggerAt) / staggerSeconds;
                body.localRotation = Quaternion.AngleAxis(9 * Mathf.Sin(Mathf.PI * u), Vector3.right) * bodyBase;
                bodyApplied = true;
            }
            float w = (Time.time - weaponAt) / .14f;
            if (weapon && w >= 0 && w < 1)
            {
                weaponBase = weapon.localRotation;
                weapon.localRotation = weaponBase * Quaternion.Euler(-3 * Mathf.Sin(Mathf.PI * w), 0, 0);
                weaponApplied = true;
            }
            for (int i = 0; i < scars.Length; i++)
            {
                if (!scars[i] || !scarBones[i]) continue;
                float remaining = scarEnds[i] - Time.time;
                scars[i].enabled = remaining > 0;
                if (remaining <= 0) continue;
                scars[i].transform.SetPositionAndRotation(scarBones[i].TransformPoint(scarPositions[i]),
                    scarBones[i].rotation * scarRotations[i]);
                block.SetColor("_Color", new Color(.65f, .43f, .22f, Mathf.Clamp01(remaining / .7f)));
                scars[i].SetPropertyBlock(block);
            }
        }
        void OnDisable()
        {
            RestorePose(); poise = 0; StaggerUntil = 0;
            if (scars != null) foreach (var r in scars) if (r) r.enabled = false;
        }
    }
}
