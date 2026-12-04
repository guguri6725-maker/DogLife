using UnityEngine;

namespace DogLife
{
    // 모든 렌더러/파티클은 Hierarchy에 미리 배치하고 여기서는 재생 상태만 갱신합니다.
    [DefaultExecutionOrder(400)]
    public sealed class ValleyBarkVfx : MonoBehaviour
    {
        public Transform feet;
        public CombatShield shield;
        public MeshRenderer shell;
        public LineRenderer anticipationRing, shockwave, shockwaveEdge;
        public ParticleSystem gathering, releaseMotes, breakMotes;
        public LineRenderer pressureEcho;
        public MeshRenderer pressureVeil;
        public ParticleSystem airStreaks, impactMotes;
        public LayerMask groundMask = 1 << 8;
        public Vector3 shellOffset = new Vector3(0, .8f, 0);
        public Vector3 shellScale = new Vector3(1.85f, 2.1f, 2.65f);
        public float waveSeconds = .55f;
        readonly Vector3[] points = new Vector3[128];
        MaterialPropertyBlock shellProperties, airProperties, ribbonProperties;
        Vector3 waveOrigin;
        float windup, releaseAt = -100, radius = 4, seenEnd = -100, seenHit = -100;
        bool preparing;

        public void Begin()
        {
            preparing = true; windup = 0;
            if (gathering) { gathering.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); gathering.Play(); }
        }
        public void SetAnticipation(float progress) { windup = Mathf.Clamp01(progress); }
        public void Cancel()
        {
            preparing = false;
            if (anticipationRing) anticipationRing.enabled = false;
            if (gathering) gathering.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
        public void Release(float range, float age = 0)
        {
            Cancel(); releaseAt = Time.time - Mathf.Max(0, age); radius = range;
            waveOrigin = feet ? feet.position : transform.position;
            if (releaseMotes) releaseMotes.Play();
            if (airStreaks)
            { airStreaks.transform.position = waveOrigin + Vector3.up * .32f; airStreaks.Play(); }
        }
        void LateUpdate()
        {
            var anchor = feet ? feet : transform;
            if (gathering) gathering.transform.position = anchor.TransformPoint(new Vector3(0, .85f, .25f));
            if (releaseMotes) releaseMotes.transform.position = anchor.position + Vector3.up * .35f;
            if (anticipationRing)
            {
                anticipationRing.enabled = preparing;
                if (preparing) DrawRing(anticipationRing, anchor.position, .9f - windup * .25f,
                    .10f + windup * .05f, .08f + Mathf.Pow(windup, 3) * .3f, windup, 1);
            }
            float wave = (Time.time - releaseAt) / Mathf.Max(.1f, waveSeconds);
            bool spreading = wave >= 0 && wave <= 1;
            if (shockwave) shockwave.enabled = spreading;
            if (shockwaveEdge) shockwaveEdge.enabled = spreading;
            if (pressureVeil) pressureVeil.enabled = spreading;
            if (spreading)
            {
                float size = Mathf.Lerp(.65f, radius, 1 - Mathf.Pow(1 - wave, 2));
                float fade = Mathf.SmoothStep(0, 1, Mathf.Clamp01((1 - wave) / .45f));
                DrawRing(shockwave, waveOrigin, size, .42f + wave * .30f, fade * .62f, wave, 0);
                if (shockwaveEdge)
                {
                    // 같은 접지 결과를 재사용해 두 겹의 파동을 서로 맞춥니다.
                    shockwaveEdge.positionCount = points.Length; shockwaveEdge.SetPositions(points);
                    shockwaveEdge.widthMultiplier = .04f;
                    var color = new Color(1, .98f, .87f, fade * .5f);
                    shockwaveEdge.startColor = color; shockwaveEdge.endColor = color;
                    SetRibbonFlow(shockwaveEdge, wave, 2);
                }
                if (pressureVeil)
                {
                    // 낮게 펼쳐지는 공기층이 평면 원과 몸체 사이에 깊이를 줍니다.
                    pressureVeil.transform.SetPositionAndRotation(waveOrigin + Vector3.up * .12f, Quaternion.identity);
                    pressureVeil.transform.localScale = new Vector3(size * 2, .65f + wave * .8f, size * 2);
                    if (airProperties == null) airProperties = new MaterialPropertyBlock();
                    airProperties.SetFloat("_Age", wave);
                    airProperties.SetFloat("_Strength", fade * Mathf.Clamp01(wave / .06f));
                    pressureVeil.SetPropertyBlock(airProperties);
                }
            }
            float echo = (Time.time - releaseAt - .075f) / Mathf.Max(.1f, waveSeconds);
            if (pressureEcho)
            {
                pressureEcho.enabled = echo >= 0 && echo <= 1;
                if (pressureEcho.enabled)
                    DrawRing(pressureEcho, waveOrigin, Mathf.Lerp(.55f, radius * .94f, 1 - Mathf.Pow(1 - echo, 2)),
                        .24f + echo * .3f, Mathf.Sin(Mathf.PI * echo) * .32f, echo, 4);
            }
            if (!shell || !shield) return;
            if (shield.HitAt > seenHit)
            {
                seenHit = shield.HitAt;
                if (impactMotes)
                {
                    // 접촉점 방향의 보호막 표면에서만 작은 빛 조각이 흩어집니다.
                    var point = ShieldSurfacePoint(anchor, shield.HitPosition);
                    var direction = (point - anchor.TransformPoint(shellOffset)).normalized;
                    impactMotes.transform.SetPositionAndRotation(point, Quaternion.LookRotation(direction));
                    impactMotes.Play();
                }
            }
            if (shield.EndedAt > seenEnd)
            {
                seenEnd = shield.EndedAt;
                if (shield.WasBroken && breakMotes)
                { breakMotes.transform.position = anchor.TransformPoint(shellOffset); breakMotes.Play(); }
            }
            float ending = Time.time - shield.EndedAt;
            bool alive = shield.Amount > 0;
            float dissolve = alive ? 1 - Mathf.Clamp01(shield.Remaining / .38f) : Mathf.Clamp01(ending / .4f);
            float strength = alive ? Mathf.Clamp01((Time.time - shield.GrantedAt) / .075f)
                : Mathf.Clamp01(1 - ending / .4f) * (shield.WasBroken ? 1 : .3f);
            shell.enabled = strength > .001f;
            if (!shell.enabled) return;
            shell.transform.SetPositionAndRotation(anchor.TransformPoint(shellOffset), anchor.rotation);
            float emerge = 1 - Mathf.Exp(-Mathf.Max(0, Time.time - shield.GrantedAt) * 24);
            shell.transform.localScale = shellScale * (Mathf.Lerp(.88f, 1, emerge) + (!alive ? dissolve * .08f : 0));
            if (shellProperties == null) shellProperties = new MaterialPropertyBlock();
            shellProperties.SetFloat("_Strength", strength);
            shellProperties.SetFloat("_Age", Time.time - shield.GrantedAt);
            shellProperties.SetVector("_HitPosition", ShieldSurfacePoint(anchor, shield.HitPosition));
            shellProperties.SetFloat("_HitAge", Time.time - shield.HitAt);
            shellProperties.SetFloat("_Dissolve", dissolve);
            shell.SetPropertyBlock(shellProperties);
        }
        Vector3 ShieldSurfacePoint(Transform anchor, Vector3 contact)
        {
            // 몸통에 들어온 접촉점을 타원 보호막 표면으로 옮겨 파문이 몸 안에서 생기지 않게 합니다.
            var center = anchor.TransformPoint(shellOffset);
            var direction = anchor.InverseTransformDirection(contact - center);
            if (direction.sqrMagnitude < .001f) direction = Vector3.forward;
            direction.Normalize();
            var r = shellScale * .5f;
            float distance = 1 / Mathf.Sqrt(direction.x * direction.x / (r.x * r.x)
                + direction.y * direction.y / (r.y * r.y) + direction.z * direction.z / (r.z * r.z));
            return center + anchor.TransformDirection(direction) * distance;
        }
        void DrawRing(LineRenderer line, Vector3 center, float size, float width, float opacity, float age, float seed)
        {
            if (!line) return;
            for (int i = 0; i < points.Length; i++)
            {
                float angle = i * Mathf.PI * 2 / points.Length;
                float uneven = 1 + Mathf.Sin(angle * 7 + seed) * .008f + Mathf.Sin(angle * 13 - age * 3) * .005f;
                var p = center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * size * uneven;
                // 지면은 네 점마다 샘플링하고 그 사이를 이어 파동의 비용과 떨림을 줄입니다.
                if (i % 4 == 0 && Physics.Raycast(p + Vector3.up * 2, Vector3.down, out var hit, 5, groundMask, QueryTriggerInteraction.Ignore)) p.y = hit.point.y;
                points[i] = p + Vector3.up * .09f;
            }
            for (int i = 0; i < points.Length; i++)
                if (i % 4 != 0) points[i].y = Mathf.Lerp(points[i - i % 4].y, points[(i - i % 4 + 4) % points.Length].y, (i % 4) / 4f);
            line.positionCount = points.Length; line.SetPositions(points); line.widthMultiplier = width;
            var color = new Color(1, .94f, .76f, opacity); line.startColor = color; line.endColor = color;
            SetRibbonFlow(line, age, seed);
        }
        void SetRibbonFlow(LineRenderer line, float age, float seed)
        {
            if (ribbonProperties == null) ribbonProperties = new MaterialPropertyBlock();
            ribbonProperties.SetFloat("_Age", age); ribbonProperties.SetFloat("_Seed", seed);
            line.SetPropertyBlock(ribbonProperties);
        }
        void OnDisable()
        {
            Cancel(); releaseAt = -100;
            if (shell) shell.enabled = false;
            if (shockwave) shockwave.enabled = false;
            if (shockwaveEdge) shockwaveEdge.enabled = false;
            if (pressureEcho) pressureEcho.enabled = false;
            if (pressureVeil) pressureVeil.enabled = false;
            if (releaseMotes) releaseMotes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (breakMotes) breakMotes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (airStreaks) airStreaks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (impactMotes) impactMotes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }
}
