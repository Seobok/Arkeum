using UnityEngine;
using UnityEngine.UI;

namespace Arkeum.Production.Presentation.UI
{
    internal static class WeaponFrameView
    {
        public static void Bind(Image icon, Sprite frame)
        {
            Transform child = icon.transform.Find("RarityFrame");
            if (child == null && frame == null) return;
            if (child == null)
            {
                child = new GameObject("RarityFrame", typeof(RectTransform), typeof(Image)).transform;
                child.SetParent(icon.transform, false);
                var rect = (RectTransform)child;
                rect.anchorMin = new Vector2(-.15f, -.15f);
                rect.anchorMax = new Vector2(1.15f, 1.15f);
                rect.offsetMin = rect.offsetMax = Vector2.zero;
            }

            var image = child.GetComponent<Image>();
            image.raycastTarget = false;
            image.preserveAspect = true;
            image.sprite = frame;
            image.enabled = frame != null;
        }
    }
}
