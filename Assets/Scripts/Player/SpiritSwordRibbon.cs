using UnityEngine;
using UnityEngine.Rendering;

namespace DogLife
{
    // 펼쳐진 검격의 중심선과 단면 폭을 렌더링·피해 판정이 함께 사용합니다.
    internal sealed class SpiritSwordRibbon : MonoBehaviour
    {
        static readonly int Sweep = Shader.PropertyToID("_Sweep");
        static readonly int Coral = Shader.PropertyToID("_Coral");
        static readonly int Glint = Shader.PropertyToID("_Glint");
        MaterialPropertyBlock properties;
        LineRenderer hit;
        MeshRenderer ribbon;
        Mesh mesh;
        PlayerSpiritVisual owner;
        ValleySwordEnhancement enhancement;
        ParticleSystem sparks;
        Vector3[] points;
        float[] hitRadii;
        Color coral, glint;
        float width, initialAlpha;
        int step, emitted, grainCount;
        int sweepBurstsEmitted;
        bool guided;
        bool groundPulseEmitted;
        internal const float EntryU = .115f;
        internal bool BladeAtEnd => bladeU >= 1f;
        float bladeU;

        internal static Vector3 FanPoint(Vector3 point, Vector3 centre, bool finisher)
            => point + Vector3.ClampMagnitude((point - centre) * (finisher ? .20f : .14f), .45f);

        public static SpiritSwordRibbon Play(PlayerSpiritVisual spirit, ParticleSystem sparks, Material material, LineRenderer arc, int step, bool guided = false)
        {
            var go = new GameObject("Spirit sword ribbon");
            go.transform.SetParent(arc.transform, false);
            var fx = go.AddComponent<SpiritSwordRibbon>();
            fx.owner = spirit;
            fx.enhancement = spirit.GetComponent<ValleySwordEnhancement>();
            fx.properties = new MaterialPropertyBlock();
            fx.sparks = sparks;
            fx.hit = arc;
            fx.step = step;
            fx.guided = guided;
            // 마지막 검격은 폭을 넓혀 앞선 타격과 실루엣을 구분합니다.
            fx.width = arc.widthMultiplier * (step == 2 ? 3.65f : 2.10f);
            fx.initialAlpha = Mathf.Max(.01f, arc.startColor.a);
            fx.grainCount = step == 2 ? 112 : 43;
            fx.coral = material.GetColor(Coral);
            fx.glint = material.GetColor(Glint);
            fx.BuildStrip(arc);
            fx.ribbon = go.AddComponent<MeshRenderer>();
            fx.ribbon.sharedMaterial = material;
            fx.ribbon.shadowCastingMode = ShadowCastingMode.Off;
            fx.ribbon.receiveShadows = false;
            arc.enabled = false;
            fx.Draw(0f);
            return fx;
        }

        void BuildStrip(LineRenderer arc)
        {
            points = new Vector3[arc.positionCount];
            hitRadii = new float[arc.positionCount];
            arc.GetPositions(points);
            var centre = Vector3.zero;
            foreach (var p in points) centre += p;
            centre /= points.Length;
            transform.position = centre;
            for (int i = 0; i < points.Length; i++)
                points[i] = FanPoint(points[i], centre, step == 2);

            const int rows = 5;
            var verts = new Vector3[points.Length * rows];
            var uv = new Vector2[verts.Length];
            var tris = new int[(points.Length - 1) * (rows - 1) * 6];
            Vector3 planeNormal = Vector3.zero;
            for (int i = 1; i < points.Length; i++)
                planeNormal += Vector3.Cross(points[i - 1] - centre, points[i] - centre);
            if (planeNormal.y < 0) planeNormal = -planeNormal;
            planeNormal = planeNormal.sqrMagnitude > .0001f ? planeNormal.normalized : Vector3.up;
            var widthCurve = arc.widthCurve;
            for (int i = 0; i < points.Length; i++)
            {
                float u = i / (float)(points.Length - 1);
                var tangent = (points[Mathf.Min(i + 1, points.Length - 1)] - points[Mathf.Max(0, i - 1)]).normalized;
                var outward = Vector3.Cross(planeNormal, tangent);
                if (Vector3.Dot(outward, points[i] - centre) < 0) outward = -outward;
                float section = width * widthCurve.Evaluate(u);
                // 아래 단면의 가장 먼 모서리(.455, .275)를 포함하는 작은 판정 여유입니다.
                hitRadii[i] = section * .54f;
                for (int j = 0; j < rows; j++)
                {
                    float v = j / (float)(rows - 1);
                    float cross = v - .5f;
                    var offset = outward * (cross * .91f) + planeNormal * (cross * .55f + .14f * (1f - 4f * cross * cross));
                    int k = i * rows + j;
                    verts[k] = transform.InverseTransformPoint(points[i] + offset * section);
                    uv[k] = new Vector2(u, v);
                    if (i == points.Length - 1 || j == rows - 1) continue;
                    int triangle = (i * (rows - 1) + j) * 6;
                    tris[triangle] = k; tris[triangle + 1] = k + rows; tris[triangle + 2] = k + 1;
                    tris[triangle + 3] = k + 1; tris[triangle + 4] = k + rows; tris[triangle + 5] = k + rows + 1;
                }
            }
            mesh = new Mesh { name = "Spirit sword crescent", vertices = verts, uv = uv, triangles = tris };
            mesh.UploadMeshData(true);
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        }

        internal void GetHitSegment(int index, out Vector3 from, out Vector3 to, out float radius)
        {
            from = points[index - 1]; to = points[index];
            // 플레이어 검의 가장자리에 기존보다 15cm 여유를 더해 살짝 걸친 적도 맞습니다.
            radius = Mathf.Max(hitRadii[index - 1], hitRadii[index]) + .175f;
        }

        void LateUpdate()
        {
            if (!owner || !owner.isActiveAndEnabled || !hit)
            {
                gameObject.SetActive(false);
                return;
            }
            Draw(Mathf.Clamp01(1f - hit.startColor.a / initialAlpha));
        }

        void Draw(float age)
        {
            // The shader reveals its leading edge during the first .29 of its lifetime.
            // Give the flying blade time to traverse that edge before the original wake fades.
            if (guided) age = age < .55f ? age * (.29f / .55f) : Mathf.Lerp(.29f, 1f, (age - .55f) / .45f);
            properties.SetVector(Sweep, new Vector4(0f, step * 1.73f, step == 2 ? 1f : 0f, age));
            float enhanced = enhancement ? enhancement.VisualStrength : 0;
            ribbon.SetPropertyBlock(properties);
            float head = .18f + 1.07f * Mathf.SmoothStep(0f, 1f, age / .29f);
            bladeU = Mathf.Clamp01(EntryU + (head - .18f));
            // 실제 칼끝이 통과한 경로에만 작은 폭발을 순서대로 남깁니다. 추가 피해는 없습니다.
            int burstCount = step == 2 ? 6 : 4;
            while (sweepBurstsEmitted < burstCount)
            {
                float u = Mathf.Lerp(.17f, .94f, sweepBurstsEmitted / (float)(burstCount - 1));
                if (bladeU < u) break;
                float sample = u * (points.Length - 1);
                int i = Mathf.Min((int)sample, points.Length - 2);
                if (enhanced > 0)
                    ValleySwordImpactVfx.SpawnSweep(Vector3.Lerp(points[i], points[i + 1], sample - i));
                sweepBurstsEmitted++;
            }
            // 막타 검 끝이 내려오는 시점에 한 번만 바닥 파동을 방출합니다.
            if (guided && step == 2 && !groundPulseEmitted && bladeU >= .92f)
            {
                groundPulseEmitted = true;
                owner.EmitSwordGroundPulse(points[points.Length - 1],
                    Mathf.Clamp(Vector3.Distance(points[0], points[points.Length - 1]) * .5f, .65f, 1.5f));
            }
            while (emitted < grainCount)
            {
                float seed = Mathf.Repeat(emitted * .618034f + step * .217f, 1f);
                float u = (emitted + .22f + .55f * seed) / grainCount;
                if (u > head - .04f) break;
                float pathIndex = u * (points.Length - 1);
                int segment = Mathf.Min((int)pathIndex, points.Length - 2);
                Vector3 a = points[segment], b = points[segment + 1];
                Vector3 tangent = (b - a).normalized;
                Vector3 radial = Vector3.Cross(Vector3.up, tangent);
                float variation = Mathf.Sin(emitted * 4.13f + step);
                float thickness = width * Mathf.Sin(Mathf.PI * u);
                var grain = new ParticleSystem.EmitParams
                {
                    position = Vector3.Lerp(a, b, pathIndex - segment) +
                               (Vector3.up * variation + radial * (seed - .5f)) * (.28f * thickness),
                    velocity = tangent * (.36f + 1.05f * seed) + radial * (.62f * variation) +
                               Vector3.up * (.24f + .60f * seed),
                    startColor = step == 2 ? Color.Lerp(new Color(1f,.57f,.12f), new Color(1f,.94f,.72f),seed) : Color.Lerp(coral, glint, seed * seed),
                    startSize = Mathf.Lerp(.025f, step == 2 ? .11f : .073f, seed * seed),
                    startLifetime = Mathf.Lerp(.20f, .46f, seed)
                };
                sparks.Emit(grain, 1);
                emitted++;
            }
        }

        internal bool TryGetBladeHead(out Vector3 tip, out Vector3 tangent)
        {
            float sample = bladeU * (points.Length - 1);
            int i = Mathf.Min((int)sample, points.Length - 2);
            tangent = points[i + 1] - points[i];
            tip = points[i] + tangent * (sample - i);
            return tangent.sqrMagnitude > .000001f;
        }

        void OnDestroy() { if (mesh) Destroy(mesh); }
    }
}
