using UnityEngine;

namespace DogLife
{
    // 로비의 기존 영혼 메시를 제자리에서 재생합니다. UI와 씬 참조는 Inspector에서 연결합니다.
    [DisallowMultipleComponent, DefaultExecutionOrder(300)]
    public sealed class ValleyLobbyPresentation : MonoBehaviour
    {
        public MeshRenderer spiritRenderer;
        public ShibaParticleAnimation spiritAnimation;
        [SerializeField] ValleyCharacterCreator creatorPrefab;
        [SerializeField] UnityEngine.UI.Button characterButton;
        [SerializeField] UnityEngine.UI.Text nickname;
        [SerializeField] Camera lobbyCamera;
        MaterialPropertyBlock properties;

        void Start()
        {
            if (!creatorPrefab || !characterButton) return;
            var creator = Instantiate(creatorPrefab, characterButton.GetComponentInParent<Canvas>().transform, false);
            creator.Bind(characterButton, nickname, spiritRenderer, lobbyCamera);
        }

        void Awake() { properties = new MaterialPropertyBlock(); }

        void OnEnable()
        {
            // 재생 중 스크립트가 다시 로드돼도 머티리얼 상태를 안전하게 복원합니다.
            properties ??= new MaterialPropertyBlock();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        void LateUpdate()
        {
            if (!spiritRenderer || !spiritAnimation) return;
            spiritRenderer.GetPropertyBlock(properties);
            // 전투·대시 변형 없이 인게임과 같은 대기 및 기지개 동작만 사용합니다.
            properties.SetVector("_Motion", Vector4.zero);
            properties.SetVector("_Response", Vector4.zero);
            properties.SetVector("_Glide", Vector4.zero);
            properties.SetVector("_DashPath", Vector4.zero);
            properties.SetVector("_StrikePath", Vector4.zero);
            properties.SetFloat("_DashSurfaceHidden", 0);
            properties.SetFloat("_HitFlash", 0);
            spiritAnimation.Advance(properties, Vector3.zero, true, false, false, false, false);
            spiritRenderer.SetPropertyBlock(properties);
        }
    }
}
