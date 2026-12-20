using UnityEngine;
using UnityEngine.UI;
using Arkeum.Production.Presentation.World;

namespace Arkeum.Production.Presentation.UI
{
    // Both maps are schematic. Their artwork has different landmark spacing.
    internal sealed class HubMapView
    {
        private readonly RectTransform canvas;
        private readonly RectTransform corner;
        private readonly RectTransform overlay;
        private readonly RectTransform scroll;
        private readonly Marker small;
        private readonly Marker large;
        public bool Expanded => overlay.gameObject.activeSelf;

        public HubMapView(RectTransform parent, Sprite title, Sprite mini, Sprite full)
        {
            canvas = parent;
            corner = new GameObject("Hub navigation", typeof(RectTransform)).GetComponent<RectTransform>();
            corner.SetParent(parent, false);
            corner.anchorMin = corner.anchorMax = corner.pivot = Vector2.up;
            corner.sizeDelta = new Vector2(256, 480);
            Image heading = Art(corner, "Landing title", title);
            Place(heading, 0, 0, 256, 78);
            var shadow = heading.gameObject.AddComponent<Outline>();
            shadow.effectColor = new Color(.01f, .04f, .08f, .95f);
            shadow.effectDistance = new Vector2(2, -2);
            Image map = Art(corner, "Minimap", mini);
            Place(map, 0, 84, 252, 378);
            small = new Marker(map.rectTransform, false);
            Button open = MakeButton(map);
            open.onClick.AddListener(Open);

            Image shade = Art(canvas, "Map backdrop", null);
            shade.color = new Color(0, .025f, .06f, .88f);
            shade.raycastTarget = true;
            overlay = shade.rectTransform;
            var modal = overlay.gameObject.AddComponent<Canvas>();
            modal.overrideSorting = true;
            modal.sortingOrder = 40;
            overlay.gameObject.AddComponent<GraphicRaycaster>();
            overlay.anchorMin = Vector2.zero;
            overlay.anchorMax = Vector2.one;
            overlay.sizeDelta = Vector2.zero;

            scroll = Art(overlay, "Full map", full).rectTransform;
            scroll.sizeDelta = new Vector2(941, 1672);
            large = new Marker(scroll, true);
            Image close = Art(scroll, "Close map", null);
            Place(close, 280, 1420, 381, 128);
            close.color = Color.clear;
            MakeButton(close).onClick.AddListener(Close);
            Close();
        }

        private static Button MakeButton(Image image)
        {
            image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            return button;
        }

        private static Image Art(RectTransform parent, string name, Sprite sprite)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.gameObject.layer = parent.gameObject.layer;
            image.transform.SetParent(parent, false);
            image.raycastTarget = false;
            image.sprite = sprite;
            return image;
        }

        private static void Place(Image image, float x, float y, float width, float height)
        {
            RectTransform rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, -y);
        }

        private void Open()
        {
            overlay.SetAsLastSibling();
            overlay.gameObject.SetActive(true);
            corner.gameObject.SetActive(false);
        }

        public void Close()
        {
            overlay.gameObject.SetActive(false);
            corner.gameObject.SetActive(true);
        }

        public void SetVisible(bool visible)
        {
            Close();
            corner.gameObject.SetActive(visible);
        }

        public void Refresh(WorldPresenter world)
        {
            Vector2 size = canvas.rect.size;
            Rect safe = Screen.safeArea;
            Vector2 units = new Vector2(size.x / Mathf.Max(Screen.width, 1), size.y / Mathf.Max(Screen.height, 1));
            if (safe.width <= 0 || safe.height <= 0) safe = new Rect(0, 0, Screen.width, Screen.height);
            Vector2 area = safe.size * units;
            corner.anchoredPosition = new Vector2(20 + safe.xMin * units.x, safe.yMax * units.y - size.y - 20);
            if (Expanded)
            {
                scroll.anchoredPosition = safe.center * units - size * .5f;
                scroll.localScale = Vector3.one * Mathf.Min(area.x / 941, area.y / 1672);
            }
            (Expanded ? large : small).Track(world.HubPlayerPosition, world.WorldCamera);
        }

        private sealed class Marker
        {
            private readonly RectTransform cursor;
            private readonly RectTransform frame;
            private readonly bool full;
            private readonly Vector2 size;

            public Marker(RectTransform parent, bool expanded)
            {
                full = expanded;
                size = parent.sizeDelta;
                var tint = new Color(.14f, 1, .96f);
                Image area = Art(parent, "Camera area", null);
                area.color = new Color(0, .9f, .9f, .065f);
                frame = area.rectTransform;
                for (int i = 0; i < 4; i++)
                {
                    var edge = Art(frame, "View edge", null);
                    edge.color = new Color(0, .85f, .85f, .72f);
                    RectTransform r = edge.rectTransform;
                    bool vertical = i < 2;
                    float side = i % 2;
                    r.anchorMin = vertical ? new Vector2(side, 0) : new Vector2(0, side);
                    r.anchorMax = vertical ? new Vector2(side, 1) : new Vector2(1, side);
                    r.sizeDelta = (vertical ? Vector2.right : Vector2.up) * (full ? 3 : 2);
                }
                Image dot = Art(parent, "Current position", null);
                cursor = dot.rectTransform;
                cursor.sizeDelta = Vector2.one * (full ? 38 : 15);
                cursor.localRotation = Quaternion.Euler(0, 0, 45);
                dot.color = tint;
                var outline = dot.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(0, .27f, .36f, .94f);
                outline.effectDistance = Vector2.one * (full ? 3 : 1);
            }

            private Vector2 Project(Vector2 p)
            {
                float x = p.x * (full ? .055f : .061f);
                // Register the spawn, plaza, bell pavilion and upper junction independently.
                float y;
                if (full)
                    y = p.y < 0 ? -.048f + p.y * .013f : -.048f + p.y * .023f;
                else
                    y = p.y < 0 ? -.027f + p.y * .028f : -.027f + p.y * .023f;
                return new Vector2(Mathf.Clamp(x, -.44f, .44f), Mathf.Clamp(y, -.43f, .43f)) * size;
            }

            public void Track(Vector2 position, Camera camera)
            {
                cursor.anchoredPosition = Project(position);
                if (camera == null) return;
                Vector2 center = camera.transform.position;
                Vector2 radius = new Vector2(camera.aspect, 1) * camera.orthographicSize;
                Vector2 min = Project(center - radius);
                Vector2 max = Project(center + radius);
                frame.anchoredPosition = (min + max) * .5f;
                frame.sizeDelta = max - min;
            }
        }
    }
}