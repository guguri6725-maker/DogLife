using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DogLife
{
    [DisallowMultipleComponent, DefaultExecutionOrder(-310)]
    public sealed class ValleyShopWindow : MonoBehaviour
    {
        [SerializeField] RectTransform layout;
        [SerializeField] GameObject shopPanel, warehousePanel;
        [SerializeField] Button back;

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
            float scale = Mathf.Min(viewport.x * .975f / size.x, viewport.y * .975f / size.y);
            layout.localScale = Vector3.one * scale;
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
