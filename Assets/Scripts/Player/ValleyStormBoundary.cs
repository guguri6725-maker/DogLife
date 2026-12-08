using UnityEngine;

namespace DogLife
{
    // Hierarchy의 렌더러에 지형 높이를 따르는 장막 메시만 갱신합니다. 충돌체는 사용하지 않습니다.
    public sealed class ValleyStormBoundary : MonoBehaviour
    {
        public ValleyStormZone zone;
        public Terrain terrain;
        public MeshFilter surface;
        public MeshRenderer display;
        [Range(64, 512)] public int segments = 256;
        public float wallHeight = 95;
        Mesh mesh;
        Vector3[] vertices;
        MaterialPropertyBlock properties;
        Vector3 lastCenter = Vector3.positiveInfinity;
        float lastRadius = -1;
        float visibility;
        void Awake()
        {
            if (!surface || !display) return;
            mesh = new Mesh { name = "SpringValley Storm Runtime Surface" }; mesh.MarkDynamic();
            vertices = new Vector3[(segments + 1) * 2];
            var uv = new Vector2[vertices.Length]; var triangles = new int[segments * 6];
            for (int i = 0; i <= segments; i++)
            {
                uv[i * 2] = new Vector2((float)i / segments, 0); uv[i * 2 + 1] = new Vector2((float)i / segments, 1);
                if (i == segments) continue;
                int j = i * 6, v = i * 2;
                triangles[j] = v; triangles[j + 1] = v + 1; triangles[j + 2] = v + 2;
                triangles[j + 3] = v + 2; triangles[j + 4] = v + 1; triangles[j + 5] = v + 3;
            }
            mesh.vertices = vertices; mesh.uv = uv; mesh.triangles = triangles; surface.sharedMesh = mesh;
            properties = new MaterialPropertyBlock();
        }
        void LateUpdate()
        {
            if (!zone || !mesh) return;
            var state = zone.Current;
            display.enabled = zone.ClockReady && zone.Elapsed >= 0;
            if (!display.enabled) { visibility = 0; return; }
            if ((lastCenter - state.center).sqrMagnitude > .0025f || Mathf.Abs(lastRadius - state.radius) > .02f)
            {
                for (int i = 0; i <= segments; i++)
                {
                    float angle = i * Mathf.PI * 2 / segments;
                    var point = state.center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * state.radius;
                    point.y = terrain ? terrain.SampleHeight(point) + terrain.transform.position.y - .3f : state.center.y;
                    vertices[i * 2] = surface.transform.InverseTransformPoint(point);
                    vertices[i * 2 + 1] = surface.transform.InverseTransformPoint(point + Vector3.up * wallHeight);
                }
                mesh.vertices = vertices; mesh.RecalculateBounds(); lastCenter = state.center; lastRadius = state.radius;
            }
            // 등장과 유예 종료 때 농도가 튀지 않도록 약 0.6초에 걸쳐 붉은 장막을 드러냅니다.
            visibility = Mathf.MoveTowards(visibility, state.grace ? .35f : 1, Time.unscaledDeltaTime / .6f);
            properties.SetFloat("_FlowTime", Time.unscaledTime); properties.SetFloat("_Strength", visibility);
            properties.SetFloat("_WallHeight", wallHeight);
            display.SetPropertyBlock(properties);
        }
        void OnDestroy() { if (mesh) Destroy(mesh); }
    }
}
