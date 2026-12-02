using UnityEngine;

namespace DogLife
{
    // The bow and its nocked arrow are a single reusable visual until release.
    public sealed class SpiritFloatingBow : MonoBehaviour
    {
        const int GrainCount = 72;
        readonly ParticleSystem.Particle[] grains = new ParticleSystem.Particle[GrainCount];
        Transform bow;
        LineRenderer bowstring;
        BowFlightVisual arrow;
        ParticleSystem dust;
        float appeared;

        internal Vector3 ArrowOrigin => arrow.transform.position;

        internal static SpiritFloatingBow Create(Transform owner, BowFlightVisual arrowPrefab, PlayerSpiritVisual spirit)
        {
            if (spirit.ArrowVisual) arrowPrefab = spirit.ArrowVisual;
            var model = Resources.Load<GameObject>("VFX/SpiritFloatingBow");
            if (!model || !arrowPrefab) return null;
            var root = new GameObject("Floating spirit bow");
            root.transform.SetParent(owner, false);
            var rig = root.AddComponent<SpiritFloatingBow>();
            rig.bow = Instantiate(model, root.transform, false).transform;
            rig.bow.GetComponent<EquippedBowString>().enabled = false;
            rig.bowstring = rig.bow.GetComponentInChildren<LineRenderer>();
            rig.bowstring.positionCount = 3;
            rig.bowstring.useWorldSpace = false;
            rig.bowstring.startWidth = rig.bowstring.endWidth = .017f;
            rig.arrow = Instantiate(arrowPrefab, root.transform, false);
            rig.arrow.StyleSpirit(spirit.GrainMaterial, 0f, false);
            rig.dust = CreateDust("Gathering embers", root.transform, spirit.GrainMaterial, false);
            return rig;
        }

        void OnEnable() { appeared = Time.time; }
        void OnDisable() { if (dust) dust.Clear(); }

        internal void Draw(PlayerWeapons weapons, Vector3 centre, float charge, bool drawing = true)
        {
            var camera = weapons.aimCamera;
            var right = camera ? camera.transform.right : Vector3.Cross(Vector3.up, weapons.AimDirection);
            var anchor = centre + right.normalized * 1.24f + Vector3.up * (.79f + .035f * Mathf.Sin(Time.time * 3f));
            anchor = weapons.SafeLaunchOrigin(anchor);
            var aim = weapons.GetProjectileDirection(anchor);
            var pose = Quaternion.LookRotation(aim, Vector3.up);
            transform.SetPositionAndRotation(anchor, pose);
            bow.localPosition = Vector3.zero;
            // 모델의 볼록한 면(-X)을 발사축(+Z)에 맞추고 시위는 뒤쪽에 둡니다.
            bow.localRotation = Quaternion.Euler(0f, 0f, -19f) * Quaternion.Euler(0f, 90f, 0f);
            float appear = Mathf.SmoothStep(.72f, 1f, (Time.time - appeared) / .09f);
            bow.localScale = Vector3.one * (.89f * appear);
            Vector3 top = new Vector3(.26f, .89f, 0f), bottom = new Vector3(.24f, -.89f, 0f);
            var middle = bow.TransformPoint((top + bottom) * .5f);
            var nock = middle - aim * Mathf.Lerp(.04f, .56f, charge);
            bowstring.SetPosition(0, top);
            bowstring.SetPosition(1, bow.InverseTransformPoint(nock));
            bowstring.SetPosition(2, bottom);
            bowstring.startColor = bowstring.endColor = Color.Lerp(Coral, Honey, charge);
            // The authored nock sits at local Z = -.8 on the shared flight model.
            arrow.transform.SetPositionAndRotation(nock + aim * (.8f * ArrowScale), pose);
            // 평소에는 활만 떠 있고 화살과 응축 입자는 실제로 당길 때만 표시합니다.
            if (arrow.gameObject.activeSelf != drawing) arrow.gameObject.SetActive(drawing);
            if (drawing)
                DrawGrains(transform.InverseTransformPoint(nock), transform.InverseTransformPoint(bow.TransformPoint(top)),
                    transform.InverseTransformPoint(bow.TransformPoint(bottom)), charge);
            else dust.Clear();
        }

        void DrawGrains(Vector3 nock, Vector3 top, Vector3 bottom, float charge)
        {
            int count = Mathf.RoundToInt(Mathf.Lerp(18, GrainCount, charge));
            float age = Time.time - appeared;
            for (int i = 0; i < count; i++)
            {
                float seed = Mathf.Repeat(i * .618034f, 1f);
                float t = Mathf.Repeat(age * (.71f + seed * .47f) + i * .381966f, 1f);
                float angle = i * 2.39996f + 2.7f * t;
                float radius = (.11f + .21f * seed) * Mathf.Sin(Mathf.PI * t);
                var limb = i % 2 == 0 ? top : bottom;
                var stream = Vector3.Lerp(limb, nock, t * t);
                var curl = new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, -.17f * Mathf.Sin(t * Mathf.PI));
                var color = Color.Lerp(Coral, Honey, t * .77f + seed * .22f);
                color.a = Mathf.Sin(t * Mathf.PI) * (.55f + .45f * charge);
                grains[i].position = stream + curl;
                grains[i].startColor = color;
                grains[i].startSize = (.022f + seed * .031f) * (.85f + .45f * charge);
                grains[i].startLifetime = grains[i].remainingLifetime = 1f;
            }
            dust.SetParticles(grains, count);
        }

        internal const float ArrowScale = .84f;
        internal static readonly Color Coral = new Color(1f, .32f, .22f);
        internal static readonly Color Honey = new Color(1f, .84f, .59f);

        internal static ParticleSystem CreateDust(string label, Transform parent, Material material, bool world)
        {
            var go = new GameObject(label);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = world ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
            main.maxParticles = 120;
            main.startSpeed = new ParticleSystem.MinMaxCurve(.12f, .52f);
            main.startSize = new ParticleSystem.MinMaxCurve(.023f, .058f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(.16f, .35f);
            main.startColor = new ParticleSystem.MinMaxGradient(Coral, Honey);
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = .045f;
            var size = ps.sizeOverLifetime;
            size.enabled = world;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.minParticleSize = .0015f;
            ps.Play();
            return ps;
        }

        internal static void Burst(Vector3 point, Vector3 forward, Material material, float charge, bool impact)
        {
            var ps = CreateDust(impact ? "Arrow impact embers" : "Bowstring embers", null, material, true);
            ps.transform.SetPositionAndRotation(point, Quaternion.LookRotation(forward));
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = impact ? 58f : 28f;
            var main = ps.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(.75f, impact ? 3.3f : 2.4f);
            ps.Emit(Mathf.RoundToInt(Mathf.Lerp(12, 32, charge)));
            Destroy(ps.gameObject, .42f);
        }
    }
}
