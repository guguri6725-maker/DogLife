using UnityEngine;

namespace DogLife
{
    // 메시, 재질, 먼지, 충격 링은 프리팹에서 연결하고 여기서는 재생만 담당합니다.
    [DisallowMultipleComponent]
    public sealed class ValleyShibaSummonVisual : MonoBehaviour
    {
        public MeshRenderer body;
        public ShibaSkeleton skeleton;
        public ParticleSystem dust, motes;
        public ParticleSystem impactFlash, impactSparks, impactCloud, impactHalo, impactEmbers;
        public LineRenderer impactRing;
        [Header("공중 발밑 빛길 (프리팹에서 연결)")]
        public LineRenderer skyPath;
        public TrailRenderer skyWake;
        readonly Matrix4x4[] skin = new Matrix4x4[29];
        static readonly int[,] Legs = { {9,10,11,12}, {14,15,16,17}, {21,22,23,24}, {25,26,27,28} };
        MaterialPropertyBlock properties;
        MaterialPropertyBlock pathProperties;
        Color[] motion;
        Color color;
        float lastDust;

        public void Configure(Color tint)
        {
            color = tint; properties = new MaterialPropertyBlock();
            // 털의 색상을 밝힌 빛길을 사용해 어두운 털도 같은 계열의 색으로 보이게 합니다.
            var hue = tint / Mathf.Max(.35f, Mathf.Max(tint.r, Mathf.Max(tint.g, tint.b)));
            var pathColor = Color.Lerp(hue, new Color(.90f, .84f, .69f), .40f); pathColor.a = .62f;
            pathProperties = new MaterialPropertyBlock();
            pathProperties.SetColor("_Color", pathColor);
            if (skyWake) { skyWake.emitting = false; skyWake.Clear(); skyWake.SetPropertyBlock(pathProperties); }
            if (skeleton && skeleton.motion && skeleton.motion.isReadable) motion = skeleton.motion.GetPixels();
            properties.SetVector("_CoatTint", new Vector4(tint.r, tint.g, tint.b, 1));
            if (impactRing) impactRing.enabled = false;
            if (dust) dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (motes) motes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (impactFlash) impactFlash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (impactSparks) impactSparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (impactCloud) impactCloud.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (impactHalo) impactHalo.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (impactEmbers) impactEmbers.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            Present(0, .7f, -1, false);
        }
        public void TakeOff(bool airborne = false)
        {
            Emit(airborne ? motes : dust, transform.position + Vector3.up * .08f, -transform.forward, airborne ? 7 : 10, airborne);
            if (skyWake) { skyWake.Clear(); skyWake.emitting = true; }
            lastDust = Time.time;
        }
        public void Land()
        {
            // 위쪽 소환체가 착지하는 순간에만 작은 먼지와 털빛 입자를 남깁니다.
            Emit(dust, transform.position + Vector3.up * .04f, -transform.forward, 12, false);
            Emit(motes, transform.position + Vector3.up * .06f, Vector3.up, 5, true);
            lastDust = Time.time;
        }
        public void Finish(bool hit, Vector3 point)
        {
            if (skyWake) skyWake.emitting = false;
            // 표면 안에 섬광이 묻히지 않도록 달려온 방향으로 조금 당깁니다.
            var contact = point - transform.forward * .28f;
            Emit(motes, hit ? contact : transform.position + Vector3.up * .65f,
                hit ? -transform.forward : Vector3.up, hit ? 24 : 12, true);
            if (hit)
            {
                // 둥근 화염 덩어리가 팽창한 뒤 연기와 불티로 흩어지는 전용 폭발입니다.
                var hot = Color.Lerp(color, new Color(1, .56f, .12f), .62f);
                var spark = Color.Lerp(color, new Color(1, .87f, .64f), .55f);
                var haze = new Color(.30f, .26f, .22f, .78f);
                Burst(impactFlash, contact, 1, 0, 0, 2.15f, 2.15f, .16f, .16f, hot);
                Burst(impactHalo, contact, 12, 2.6f, 5, .85f, 1.45f, .38f, .62f, hot);
                Burst(impactSparks, contact, 40, 4, 9, .025f, .055f, .25f, .48f, spark);
                Burst(impactEmbers, contact, 30, 1.4f, 3.6f, .025f, .05f, .65f, 1.12f, spark);
                Burst(impactCloud, contact, 10, 1.2f, 2.6f, .6f, 1.1f, .72f, 1.12f, haze);
            }
        }
        void Burst(ParticleSystem particles, Vector3 point, int count, float speedMin, float speedMax,
            float sizeMin, float sizeMax, float lifeMin, float lifeMax, Color tint)
        {
            if (!particles) return;
            for (int i = 0; i < count; i++)
            {
                // 고르게 흩어진 방향에 작은 편차를 더해 불꽃이 한쪽에 뭉치지 않게 합니다.
                float y = 1 - 2 * (i + .5f) / count;
                float angle = i * 2.399963f + Random.Range(-.16f, .16f);
                float radius = Mathf.Sqrt(1 - y * y);
                Vector3 direction = new Vector3(Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius);
                if (particles == impactEmbers || particles == impactCloud) direction.y = Mathf.Abs(direction.y) * .6f + .15f;
                var emit = new ParticleSystem.EmitParams {
                    position = point + direction * .06f, velocity = direction * Random.Range(speedMin, speedMax),
                    startSize = Random.Range(sizeMin, sizeMax), startLifetime = Random.Range(lifeMin, lifeMax),
                    startColor = tint, rotation = Random.Range(0, 360)
                };
                particles.Emit(emit, 1);
            }
        }
        public void Present(float age, float anticipation, float finishAge, bool impact, float airborne = 0, float landing = 0)
        {
            DrawSkyPath(age, anticipation, finishAge);
            if (!body || motion == null || properties == null) return;
            float runTime = Mathf.Max(0, (finishAge >= 0 ? finishAge : age) - anticipation);
            float run = Mathf.SmoothStep(0, 1, runTime / .09f) * (1 - airborne);
            float prepare = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.35f, anticipation, age));
            float frame = Mathf.Repeat(runTime * 50, 22);
            int first = 179 + Mathf.FloorToInt(frame), second = first + 1;
            for (int i = 0; i < skin.Length; i++)
            {
                skin[i] = Matrix4x4.identity;
                for (int row = 0; row < 3; row++)
                {
                    var rest = motion[289 * 128 + i * 3 + row];
                    var moving = Color.Lerp(motion[first * 128 + i * 3 + row], motion[second * 128 + i * 3 + row], frame % 1);
                    skin[i].SetRow(row, Color.Lerp(rest, moving, run));
                }
            }
            // 앞발은 바닥에 남기고 몸통·뒷다리를 낮춰 돌진 전 무게 이동을 만듭니다.
            float crouch = prepare * (1 - run) * (1 - airborne) + landing * .65f;
            var down = Matrix4x4.Translate(new Vector3(0, -.13f * crouch, -.10f * crouch));
            for (int i = 0; i < skin.Length; i++) skin[i] = down * skin[i];
            for (int leg = 0; leg < 4; leg++)
            {
                float side = leg % 2 == 0 ? 1 : -1;
                // 공중에서는 발을 모으고, 내려오면서 다시 뻗어 지면 보행으로 이어집니다.
                var tuck = new Vector3(-side * .035f, leg < 2 ? .17f : .13f, leg < 2 ? .10f : -.08f) * airborne;
                SolveLeg(Legs[leg,0], Legs[leg,1], Legs[leg,2], Legs[leg,3],
                    new Vector3(side * .04f, .13f, leg < 2 ? .09f : .04f) * crouch + tuck);
            }
            var neck = Around(Joint(6), Quaternion.Euler(Mathf.Lerp(27 * prepare, 22, run) * (1 - airborne * .7f), 0, 0));
            skin[6] = neck * skin[6]; skin[7] = neck * skin[7];
            float disperse = finishAge >= 0 ? Mathf.Clamp01((age - finishAge) / (impact ? .3f : .52f)) : 0;
            properties.SetMatrixArray("_SkinMatrices", skin);
            properties.SetFloat("_Assemble", Mathf.Clamp01(age / .45f));
            properties.SetFloat("_Disperse", disperse);
            properties.SetFloat("_Charge", prepare * (1 - run));
            properties.SetFloat("_Run", run * (1 - disperse));
            body.SetPropertyBlock(properties);
            if (run > .5f && finishAge < 0 && Time.time - lastDust > .07f)
            {
                // 공중 보행에는 흙먼지 대신 같은 털빛 입자를 발밑으로 흩뿌립니다.
                Emit(motes, transform.position + transform.up * .025f, -transform.forward, 2, true);
                lastDust = Time.time;
            }
        }
        void DrawSkyPath(float age, float anticipation, float finishAge)
        {
            if (!skyPath || pathProperties == null) return;
            float fade = finishAge < 0 ? 1 : 1 - Mathf.Clamp01((age - finishAge) / .3f);
            float appear = Mathf.SmoothStep(0, 1, age / Mathf.Max(.1f, anticipation * .6f));
            var foot = transform.position + transform.up * .01f;
            skyPath.enabled = fade * appear > .001f;
            skyPath.SetPosition(0, foot - transform.forward * .65f);
            skyPath.SetPosition(1, foot + transform.forward * .85f);
            pathProperties.SetFloat("_Visibility", fade * appear);
            skyPath.SetPropertyBlock(pathProperties);
        }
        void Emit(ParticleSystem particles, Vector3 point, Vector3 direction, int count, bool coloured)
        {
            if (!particles) return;
            for (int i = 0; i < count; i++)
            {
                var tint = coloured ? Color.Lerp(color, new Color(.90f, .84f, .69f), .48f) : new Color(.62f, .54f, .40f, .25f);
                var emit = new ParticleSystem.EmitParams {
                    position = point + Random.insideUnitSphere * .14f,
                    velocity = direction * Random.Range(.3f, 1.3f) + Random.insideUnitSphere * (coloured ? 1.6f : .35f),
                    startLifetime = Random.Range(.2f, .45f), startSize = coloured ? Random.Range(.012f, .03f) : Random.Range(.12f, .26f),
                    startColor = tint
                };
                particles.Emit(emit, 1);
            }
        }
        Vector3 Joint(int i) => skin[i].MultiplyPoint3x4(skeleton.joints[i]);
        static Matrix4x4 Around(Vector3 p, Quaternion r) => Matrix4x4.TRS(p, r, Vector3.one) * Matrix4x4.Translate(-p);
        void SolveLeg(int upper, int lower, int ankle, int toe, Vector3 offset)
        {
            if (offset.sqrMagnitude < .0000001f) return;
            var hip = Joint(upper); var knee = Joint(lower); var foot = Joint(ankle);
            float a = Vector3.Distance(hip, knee), b = Vector3.Distance(knee, foot);
            var delta = foot + offset - hip; float d = Mathf.Clamp(delta.magnitude, Mathf.Abs(a-b)+.001f, a+b-.001f);
            var direction = delta.normalized; var bend = Vector3.ProjectOnPlane(knee-hip, direction).normalized;
            if (a < .001f || b < .001f || bend.sqrMagnitude < .01f) return;
            float along = (a*a-b*b+d*d)/(2*d);
            var next = hip + direction*along + bend*Mathf.Sqrt(Mathf.Max(0,a*a-along*along));
            var top = Around(hip, Quaternion.FromToRotation(knee-hip, next-hip));
            var bottom = Around(next, Quaternion.FromToRotation(top.MultiplyPoint3x4(foot)-next, hip+direction*d-next))*top;
            skin[upper]=top*skin[upper]; skin[lower]=bottom*skin[lower];
            skin[ankle]=bottom*skin[ankle]; skin[toe]=bottom*skin[toe];
            // 무릎을 굽혀도 발끝이 들리지 않도록 발목 아래의 바닥 방향을 되돌립니다.
            var sole = Around(Joint(ankle), Quaternion.FromToRotation(skin[toe].MultiplyVector(Vector3.up), Vector3.up));
            skin[ankle]=sole*skin[ankle]; skin[toe]=sole*skin[toe];
        }
    }
}
