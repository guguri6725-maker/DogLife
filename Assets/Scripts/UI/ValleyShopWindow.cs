using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DogLife
{
    [DisallowMultipleComponent, DefaultExecutionOrder(-310)]
    public sealed class ValleyShopWindow : MonoBehaviour
    {
        [System.Serializable] public sealed class Category
        {
            public string title;
            public Button button;
            public ValleyLobbyButtonFeedback feedback;
            public GameObject selection;
            public GameObject[] products;
        }
        [SerializeField] RectTransform layout;
        [SerializeField] GameObject shopPanel, warehousePanel;
        [SerializeField] Button back;
        public Category[] categories;
        public Text categoryTitle;
        public Camera previewCamera;
        public MeshRenderer previewModel;
        int selectedCategory;
        Vector3 cameraPosition;
        float cameraFov;
        bool previewFramed;

        static ValleyShopWindow active;
        static int escapeFrame = -1;
        public static bool BlocksSettingsShortcut => active || escapeFrame == Time.frameCount;

        readonly List<GameObject> hiddenControls = new List<GameObject>();
        Button launcher;

        public void Open(Button source)
        {
            if (active || GameSettingsWindow.IsOpen || ValleyCustomLobbyWindow.IsOpen ||
                ValleyCharacterCreator.BlocksSettingsShortcut) return;

            active = this;
            launcher = source;
            foreach (Transform sibling in transform.parent)
            {
                if (sibling == transform || !sibling.gameObject.activeSelf || !sibling.TryGetComponent<Graphic>(out _)) continue;
                hiddenControls.Add(sibling.gameObject);
                sibling.gameObject.SetActive(false);
            }

            shopPanel.SetActive(true);
            warehousePanel.SetActive(true);
            transform.SetAsLastSibling();
            gameObject.SetActive(true);
            BeginPreview();
            SelectCategory(selectedCategory);
            Fit();
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(back.gameObject);
        }

        void OnRectTransformDimensionsChange()
        {
            if (layout && isActiveAndEnabled) Fit();
        }

        void Fit()
        {
            var viewport = ((RectTransform)transform).rect.size;
            var size = layout.sizeDelta;
            float scale = Mathf.Min(1, viewport.x * .975f / size.x, viewport.y * .975f / size.y);
            layout.localScale = Vector3.one * scale;
            FramePreview();
        }

        public void SelectCategory(int index)
        {
            if (categories == null || index < 0 || index >= categories.Length) return;
            selectedCategory = index;
            // 상품 행과 분류 버튼은 씬에서 만들고, 선택한 분류의 행만 보여 줍니다.
            foreach (var category in categories)
                if (category.products != null)
                    foreach (var product in category.products)
                        if (product) product.SetActive(false);
            for (int i = 0; i < categories.Length; i++)
            {
                var category = categories[i];
                if (category.selection) category.selection.SetActive(i == index);
                if (category.feedback) category.feedback.SetEmphasis(i == index);
            }
            var selected = categories[index];
            if (selected.products != null)
                foreach (var product in selected.products)
                    if (product) product.SetActive(true);
            if (categoryTitle) categoryTitle.text = selected.title;
        }

        void BeginPreview()
        {
            if (previewFramed || !previewCamera || !previewModel) return;
            cameraPosition = previewCamera.transform.position;
            cameraFov = previewCamera.fieldOfView;
            previewFramed = true;
        }

        void FramePreview()
        {
            if (!previewFramed || !previewCamera || !previewModel) return;
            // 양쪽 패널 사이에 선택 캐릭터를 비추고, 창을 닫으면 원래 로비 구도로 복원합니다.
            var cam = previewCamera.transform;
            var focus = previewModel.transform.TransformPoint(new Vector3(0, .76f, 0));
            float depth = Vector3.Dot(focus - cameraPosition, cam.forward);
            previewCamera.fieldOfView = 45;
            float halfHeight = depth * Mathf.Tan(previewCamera.fieldOfView * .5f * Mathf.Deg2Rad);
            cam.position = focus - cam.forward * depth + cam.right * (.05f * halfHeight * previewCamera.aspect)
                + cam.up * (.04f * halfHeight);
        }

        public void CloseShop() => ClosePanel(shopPanel);
        public void CloseWarehouse() => ClosePanel(warehousePanel);

        void ClosePanel(GameObject panel)
        {
            panel.SetActive(false);
            if (!shopPanel.activeSelf && !warehousePanel.activeSelf) Close();
            else if (EventSystem.current) EventSystem.current.SetSelectedGameObject(back.gameObject);
        }

        void Update()
        {
            if (!Input.GetKeyDown(KeyCode.Escape)) return;
            escapeFrame = Time.frameCount;
            Close();
        }

        public void Close() => gameObject.SetActive(false);

        void OnDisable()
        {
            if (previewFramed && previewCamera)
            {
                previewCamera.transform.position = cameraPosition;
                previewCamera.fieldOfView = cameraFov;
            }
            previewFramed = false;
            if (active != this) return;
            active = null;
            foreach (var control in hiddenControls)
                if (control) control.SetActive(true);
            hiddenControls.Clear();
            if (launcher && launcher.isActiveAndEnabled && EventSystem.current)
                EventSystem.current.SetSelectedGameObject(launcher.gameObject);
        }
    }
}
