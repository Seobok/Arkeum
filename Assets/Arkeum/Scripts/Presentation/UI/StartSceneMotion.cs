using UnityEngine;
using UnityEngine.UI;

namespace Arkeum.Production.Presentation.UI
{
    public sealed class StartSceneMotion : MonoBehaviour
    {
        [SerializeField] private RectTransform ferry;
        [SerializeField] private RectTransform[] bells;
        [SerializeField] private Image river;
        [SerializeField] private Shader riverShader;
        [SerializeField, Range(0, 12)] private float bobHeight = 5f;
        [SerializeField, Range(0, 2)] private float rollDegrees = 0.65f;
        [SerializeField, Range(0, 10)] private float bellDegrees = 4.5f;

        private static readonly int Seconds = Shader.PropertyToID("_Seconds");
        private Vector2 origin;
        private Quaternion rest;
        private Material originalMaterial;
        private Material water;
        private double start;

        private void OnEnable()
        {
            start = Time.unscaledTimeAsDouble;
            origin = ferry.anchoredPosition;
            rest = ferry.localRotation;
            originalMaterial = river.material;
            if (riverShader && riverShader.isSupported)
            {
                water = new Material(riverShader);
                river.material = water;
            }
        }

        private void Update() => Sample((float)(Time.unscaledTimeAsDouble - start));

        private void Sample(float t)
        {
            float swell = Mathf.Sin(t * 1.36f);
            float ripple = Mathf.Sin(t * 2.13f);
            ferry.anchoredPosition = origin + new Vector2(2.5f * Mathf.Sin(t * .81f),
                bobHeight * (.76f * swell + .24f * ripple));
            ferry.localRotation = rest * Quaternion.Euler(0, 0,
                rollDegrees * (.8f * Mathf.Sin(t * 1.36f + .7f) + .2f * ripple));

            // A gust travels down the rope. Each bell has its own free swing.
            for (int i = 0; i < bells.Length; i++)
            {
                float local = t - i * .115f;
                float gust = .62f + .38f * Mathf.Sin(local * .93f);
                float swing = .72f * Mathf.Sin(local * 2.85f) +
                    .28f * Mathf.Sin(t * (3.6f + .08f * i) + i * 1.7f);
                bells[i].localRotation = Quaternion.Euler(0, 0, bellDegrees * gust * swing);
            }
            if (water) water.SetFloat(Seconds, t);
        }

        private void OnDisable()
        {
            ferry.anchoredPosition = origin;
            ferry.localRotation = rest;
            foreach (var bell in bells) bell.localRotation = Quaternion.identity;
            if (!water) return;
            river.material = originalMaterial;
            Destroy(water);
        }
    }
}

