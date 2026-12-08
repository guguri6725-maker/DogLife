using UnityEngine;

namespace DogLife
{
    // 대나무와 꺾이는 윗부분은 Hierarchy에서 제작하고, 이 컴포넌트는 기존 파츠만 움직입니다.
    public sealed partial class ValleyBambooCage : MonoBehaviour
    {
        public CombatHealth health;
        public Transform[] stems, tops;
        public Material bambooMaterial, previewMaterial;
        [Min(.1f)] public float growSeconds = .45f, breakSeconds = 2.4f;
        [Min(.1f)] public float lifetime = 5;
        bool networkControlled;
        public bool IsPreview { get; private set; } = true;
        public bool IsBreaking { get; private set; }
        public float Health => health ? health.Current : 0;
        public int StemCount => stems == null ? 0 : stems.Length;
        public Vector3 StemOffset(int index) { Initialize(); return restPositions[index]; }

        Renderer[] renderers;
        Collider[] colliders;
        Vector3[] restPositions, restScales, topPositions;
        Quaternion[] restRotations, topRotations;
        MaterialPropertyBlock properties;
        Material shownMaterial;
        float started, brokenAt, hitAt = -100;
        bool initialized, collidable;

        void Awake() { Initialize(); }
        void Initialize()
        {
            if (initialized) return;
            initialized = true;
            // 줄기 재질 변경이 자식 파티클의 전용 재질까지 덮어쓰지 않도록 분리합니다.
            renderers = GetComponentsInChildren<MeshRenderer>(true);
            colliders = GetComponentsInChildren<Collider>(true);
            properties = new MaterialPropertyBlock();
            int count = StemCount;
            restPositions = new Vector3[count]; restScales = new Vector3[count];
            restRotations = new Quaternion[count]; topPositions = new Vector3[count];
            topRotations = new Quaternion[count];
            for (int i = 0; i < count; i++)
            {
                restPositions[i] = stems[i].localPosition; restScales[i] = stems[i].localScale;
                restRotations[i] = stems[i].localRotation;
                topPositions[i] = tops[i].localPosition; topRotations[i] = tops[i].localRotation;
            }
            InitializeFragments();
            SetColliders(false);
            if (health) health.enabled = false;
        }
        void OnEnable()
        {
            if (!health) return;
            health.Died += Break; health.Damaged += Hit; health.HitReceived += RememberImpact;
        }
        void OnDisable()
        {
            if (health)
            { health.Died -= Break; health.Damaged -= Hit; health.HitReceived -= RememberImpact; }
            CleanupFragments();
            ClearSummonEffects();
        }
        void OnDestroy() { CleanupFragments(); }
        void Hit(float amount) { hitAt = Time.time; }
        void SetColliders(bool enabled)
        {
            collidable = enabled;
            // 파편 충돌체는 부러진 뒤에만 켭니다. 설치 중에는 기존 줄기 충돌체만 사용합니다.
            foreach (var item in colliders)
            {
                if (!item) continue;
                bool fragment = fragmentColliders != null
                    && System.Array.IndexOf(fragmentColliders, item as CapsuleCollider) >= 0;
                item.enabled = enabled && !fragment;
            }
        }
        void SetMaterial(Material material)
        {
            if (shownMaterial == material) return;
            shownMaterial = material;
            foreach (var item in renderers)
            {
                if (!item) continue;
                item.sharedMaterial = material;
                // 반투명 배치 표시는 실체가 없으므로 바닥에 진한 그림자를 남기지 않습니다.
                item.shadowCastingMode = material == previewMaterial
                    ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
            }
        }

        public void ShowPreview(Vector3 point, Quaternion rotation, float[] heights, bool valid)
        {
            Initialize();
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            IsPreview = true; IsBreaking = false;
            if (collidable) SetColliders(false);
            if (health) health.enabled = false;
            SetMaterial(previewMaterial);
            SetLayout(point, rotation, heights);
            Paint(.34f, 0, valid ? new Color(.5f, 1f, .71f) : new Color(1, .24f, .17f));
        }
        public void HidePreview() { if (IsPreview) gameObject.SetActive(false); }
        public void Place(Vector3 point, Quaternion rotation, float[] heights, float age = 0, bool networked = false)
        {
            Initialize(); gameObject.SetActive(true);
            networkControlled = networked;
            IsPreview = false; IsBreaking = false; started = Time.time - age;
            SetMaterial(bambooMaterial); SetLayout(point, rotation, heights);
            if (health) { health.enabled = true; health.Restore(); }
            SetColliders(false); Paint(1, 0, Color.white);
            ResetSummonEffects(age);
            AnimateGrowth(age);
        }
        void SetLayout(Vector3 point, Quaternion rotation, float[] heights)
        {
            transform.SetPositionAndRotation(point, rotation);
            for (int i = 0; i < StemCount; i++)
            {
                stems[i].localPosition = restPositions[i] + Vector3.up * heights[i];
                stems[i].localRotation = restRotations[i]; stems[i].localScale = restScales[i];
                tops[i].localPosition = topPositions[i]; tops[i].localRotation = topRotations[i];
            }
        }
        void Paint(float alpha, float damage, Color tint)
        {
            properties.Clear(); properties.SetFloat("_Alpha", alpha);
            properties.SetFloat("_Damage", damage); properties.SetColor("_GhostTint", tint);
            properties.SetFloat("_Hit", Mathf.Clamp01(1 - (Time.time - hitAt) / .15f));
            foreach (var item in renderers) if (item) item.SetPropertyBlock(properties);
        }
        void AnimateGrowth(float age)
        {
            for (int i = 0; i < StemCount; i++)
            {
                float u = Mathf.Clamp01((age - (i % 4) * .025f) / growSeconds);
                float grow = Mathf.SmoothStep(.015f, 1, u);
                stems[i].localScale = Vector3.Scale(restScales[i], new Vector3(1, grow, 1));
            }
        }
        public void Break()
        {
            BreakAtAge(0);
        }
        internal void BreakAtAge(float age)
        {
            if (IsPreview || IsBreaking) return;
            IsBreaking = true; brokenAt = Time.time - Mathf.Max(0, age);
            // 파괴 즉시 길을 열고, 파편은 캐릭터를 밀지 않는 별도 충돌체로 떨어집니다.
            SetColliders(false);
            // 시간 만료도 체력 파괴와 같은 종료 상태로 남깁니다.
            if (health) { health.ExpireSummon(); health.enabled = false; }
            PrepareFracture();
            if (age < .3f) PlayBreakEffects();
        }
        void Update()
        {
            if (IsPreview) return;
            // 솔로는 소환 확정부터 5초, 멀티는 방장이 공유한 종료 틱에서 같은 파괴 경로를 사용합니다.
            if (!networkControlled && !IsBreaking && Time.time - started >= lifetime) Break();
            if (IsBreaking)
            {
                float age = Time.time - brokenAt;
                AnimateFracture(age);
                Paint(1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(breakSeconds - .55f, breakSeconds, age)), 1, Color.white);
                if (age >= breakSeconds && !networkControlled) Destroy(gameObject);
                return;
            }
            AnimateGrowth(Time.time - started);
            UpdateSummonEffects(Time.time - started);
            AnimateHitSway();
            if (!collidable && Time.time - started >= growSeconds * .65f) SetColliders(true);
            float damage = health ? 1 - health.Current / Mathf.Max(1, health.maxHealth) : 0;
            Paint(1, damage, Color.white);
        }
    }
}
