using UnityEngine;
using UnityEngine.UI;

namespace DogLife
{
    // 공유 머티리얼을 복제하지 않고 정점에 버튼별 반사광 상태를 전달합니다.
    [DisallowMultipleComponent]
    public sealed class ValleyLobbyMetalSheen : BaseMeshEffect
    {
        Vector4 state;
        Vector2 pointer = new Vector2(.5f, .5f);

        public void SetState(float focus, float sweep, float press, Vector2 cursor)
        {
            Vector4 next = new Vector4(focus, sweep, press, cursor.x);
            if ((state - next).sqrMagnitude < .0000001f && (pointer - cursor).sqrMagnitude < .0000001f) return;
            state = next;
            pointer = cursor;
            if (graphic) graphic.SetVerticesDirty();
        }

        public override void ModifyMesh(VertexHelper vertices)
        {
            if (!IsActive()) return;
            Rect rect = graphic.rectTransform.rect;
            float width = Mathf.Max(1, rect.width), height = Mathf.Max(1, rect.height);
            UIVertex vertex = default;
            for (int i = 0; i < vertices.currentVertCount; i++)
            {
                vertices.PopulateUIVertex(ref vertex, i);
                vertex.uv1 = state;
                vertex.uv2 = new Vector4((vertex.position.x - rect.xMin) / width,
                    (vertex.position.y - rect.yMin) / height, pointer.y, width / height);
                vertices.SetUIVertex(vertex, i);
            }
        }
    }
}
