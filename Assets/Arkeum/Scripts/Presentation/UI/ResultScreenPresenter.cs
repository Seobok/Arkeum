using Arkeum.Production.Core;
using Arkeum.Production.Gameplay.Progression;
using Arkeum.Production.Gameplay.Run;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Arkeum.Production.Presentation.UI
{
    [DisallowMultipleComponent]
    public sealed class ResultScreenPresenter : MonoBehaviour
    {
        [SerializeField] private Sprite victory;
        [SerializeField] private Sprite defeat;
        [SerializeField] private Sprite records;
        [SerializeField] private Sprite floorUnit;
        [SerializeField] private Sprite hubButton;
        [SerializeField] private Sprite lowerFrame;
        [SerializeField] private Sprite sideFrame;
        [SerializeField] private GameObject resultCanvas;
        [SerializeField] private Transform titleRoot;
        [SerializeField] private Transform turnCountRoot;
        [SerializeField] private Transform highFloorRoot;
        [SerializeField] private Transform totalScoreRoot;
        [SerializeField] private Transform continueButtonRoot;

        private Image illustration;
        private ResultWeather weather;
        private RectTransform panel;
        private Rect lastSafeArea;
        private Vector2 lastSize;
        private Vector2 lastCanvasSize;
        private TMP_Text turnCountText;
        private TMP_Text highFloorText;
        private TMP_Text totalScoreText;
        private Button continueButton;
        private GameDirector gameDirector;

        public void Initialize(GameDirector director)
        {
            gameDirector = director;
            ResolveComponents();

            if (continueButton != null)
            {
                continueButton.onClick.RemoveListener(ReturnToHub);
                continueButton.onClick.AddListener(ReturnToHub);
            }

            Hide();
        }

        public void Show(RunState runState, SaveProfile profile)
        {
            if (runState == null)
            {
                return;
            }

            ResolveComponents();

            if (illustration == null)
            {
                BuildLayout();
            }

            bool lost = runState.EndReason == RunEndReason.Death;
            illustration.sprite = lost ? defeat : victory;
            weather.Play(lost);
            turnCountText.text = runState.PlayerTurnCount.ToString();
            highFloorText.text = runState.CurrentFloor.ToString();
            totalScoreText.text = (profile?.Gold ?? 0).ToString();
            resultCanvas.SetActive(true);
            FitPanel();
        }

        private void BuildLayout()
        {
            panel = (RectTransform)titleRoot.parent;
            titleRoot.gameObject.SetActive(false);
            var backdrop = panel.GetComponent<Image>();
            backdrop.sprite = null;
            backdrop.color = new Color32(2, 15, 29, 255);
            var shade = resultCanvas.GetComponent<Image>() ?? resultCanvas.AddComponent<Image>();
            shade.color = backdrop.color;

            illustration = AddArt("Outcome", victory, 0, 0, 665, 711);
            weather = new GameObject("Weather", typeof(RectTransform), typeof(CanvasRenderer), typeof(ResultWeather)).GetComponent<ResultWeather>();
            weather.gameObject.layer = panel.gameObject.layer;
            weather.transform.SetParent(illustration.transform, false);
            weather.rectTransform.anchorMin = Vector2.zero;
            weather.rectTransform.anchorMax = Vector2.one;
            weather.rectTransform.sizeDelta = Vector2.zero;
            AddArt("Records", records, 26, 707, 612, 284);
            AddArt("Floor Unit", floorUnit, 542, 823, 38, 48);
            AddArt("Left Edge", sideFrame, 0, 711, 23, 426);
            AddArt("Right Edge", sideFrame, 642, 711, 23, 426).transform.localScale = new Vector3(-1, 1, 1);
            AddArt("Bottom Edge", lowerFrame, 0, 1137, 665, 45);

            SetValue(turnCountText, 741, 575);
            SetValue(highFloorText, 819, 542);
            SetValue(totalScoreText, 898, 575);

            var image = continueButton.GetComponent<Image>();
            image.sprite = hubButton;
            image.type = Image.Type.Simple;
            image.color = Color.white;
            Place(image.rectTransform, 34, 999, 597, 137);
            var label = continueButton.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.enabled = false;
        }

        private Image AddArt(string name, Sprite sprite, float x, float y, float width, float height)
        {
            var art = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            art.gameObject.layer = panel.gameObject.layer;
            art.transform.SetParent(panel, false);
            art.sprite = sprite;
            art.raycastTarget = false;
            Place(art.rectTransform, x, y, width, height);
            return art;
        }

        private static void SetValue(TMP_Text value, float top, float right)
        {
            value.transform.SetAsLastSibling();
            Place(value.rectTransform, 345, top, right - 345, 58);
            value.color = new Color32(255, 236, 192, 255);
            value.alignment = TextAlignmentOptions.MidlineRight;
            value.margin = Vector4.zero;
            value.enableAutoSizing = true;
            value.fontSizeMin = 18;
            value.fontSizeMax = 39;
            value.textWrappingMode = TextWrappingModes.NoWrap;
            value.raycastTarget = false;
        }

        // Coordinates in the portrait artwork, measured from its top left.
        private static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = Vector2.up;
            rect.pivot = Vector2.one * .5f;
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x + width / 2, -y - height / 2);
            rect.localScale = Vector3.one;
        }

        private void LateUpdate()
        {
            if (panel != null && resultCanvas.activeInHierarchy &&
                (lastCanvasSize != ((RectTransform)panel.parent).rect.size ||
                 lastSafeArea != Screen.safeArea || lastSize != new Vector2(Screen.width, Screen.height)))
                FitPanel();
        }

        private void FitPanel()
        {
            lastSafeArea = Screen.safeArea;
            lastSize = new Vector2(Screen.width, Screen.height);
            var safe = lastSafeArea.size.sqrMagnitude > 0 ? lastSafeArea : new Rect(Vector2.zero, lastSize);
            lastCanvasSize = ((RectTransform)panel.parent).rect.size;
            var units = new Vector2(lastCanvasSize.x / Mathf.Max(1, lastSize.x), lastCanvasSize.y / Mathf.Max(1, lastSize.y));
            safe = new Rect(safe.position * units, safe.size * units);
            float scale = Mathf.Min(safe.width / 665f, safe.height / 1182f);
            panel.anchorMin = panel.anchorMax = panel.pivot = Vector2.one * .5f;
            panel.sizeDelta = new Vector2(665, 1182);
            panel.anchoredPosition = safe.center - lastCanvasSize * .5f;
            panel.localScale = Vector3.one * scale;
        }

        public void Hide()
        {
            if (resultCanvas != null)
            {
                resultCanvas.SetActive(false);
            }
        }

        private void OnDestroy()
        {
            if (continueButton != null)
            {
                continueButton.onClick.RemoveListener(ReturnToHub);
            }
        }

        private void ReturnToHub()
        {
            gameDirector?.EnterHub("The echo of return fades, and you stand before the altar again.");
        }

        private void ResolveComponents()
        {
            turnCountText = ResolveComponent(turnCountRoot, turnCountText);
            highFloorText = ResolveComponent(highFloorRoot, highFloorText);
            totalScoreText = ResolveComponent(totalScoreRoot, totalScoreText);
            continueButton = ResolveComponent(continueButtonRoot, continueButton);
        }

        private static T ResolveComponent<T>(Transform root, T current) where T : Component
        {
            if (current != null || root == null)
            {
                return current;
            }

            return root.GetComponent<T>() ?? root.GetComponentInChildren<T>(true);
        }
    }
}
