using System;
using System.Collections;
using UnityEngine;

namespace Arkeum.Production.Presentation.Audio
{
    [DisallowMultipleComponent]
    public sealed class MenuSoundscape : MonoBehaviour
    {
        [SerializeField] private AudioClip wind;
        [SerializeField] private AudioClip river;
        [SerializeField] private AudioClip highBell;
        [SerializeField] private AudioClip lowBell;
        [SerializeField, Range(0, 1)] private float windLevel = .85f;
        [SerializeField, Range(0, 1)] private float riverLevel = .42f;
        [SerializeField, Range(0, 1)] private float highBellLevel = .22f;
        [SerializeField, Range(0, 1)] private float lowBellLevel = .25f;
        [SerializeField, Range(0, 1)] private float ambientBellLevel = .075f;
        [SerializeField] private Vector2 bellInterval = new Vector2(18f, 35f);

        private readonly System.Random timing = new System.Random();
        private float nextBell;
        private bool settingsOpen;
        private AudioSource breeze, current, chime;
        private CanvasGroup menu;
        private float fade;
        private float bellFade = 1f;

        private static float Gain
        {
            get
            {
                var manager = AudioManager.Instance;
                return manager && !manager.IsMuted ? manager.MasterVolume * manager.SfxVolume : 0f;
            }
        }

        private void Start()
        {
            menu = GetComponent<CanvasGroup>();
            breeze = CreateLoop(wind);
            current = CreateLoop(river);
            chime = gameObject.AddComponent<AudioSource>();
            chime.playOnAwake = false;
            ScheduleBell();
        }

        private AudioSource CreateLoop(AudioClip clip)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.volume = 0f;
            source.clip = clip;
            if (clip) source.Play();
            return source;
        }

        private void LateUpdate()
        {
            fade = Mathf.MoveTowards(fade, 1f, Time.unscaledDeltaTime / 1.5f);
            float ambience = Gain * fade * (menu ? menu.alpha : 1f);
            breeze.volume = ambience * windLevel;
            current.volume = ambience * riverLevel;
            chime.volume = Gain * bellFade;
            if (settingsOpen || (menu && !menu.interactable) || Time.unscaledTime < nextBell)
                return;

            ScheduleBell();
            if (highBell && !chime.isPlaying && ambientBellLevel * Gain > 0f)
                chime.PlayOneShot(highBell, ambientBellLevel);
        }

        private void ScheduleBell()
        {
            float delay = Mathf.Lerp(bellInterval.x, bellInterval.y, (float)timing.NextDouble());
            nextBell = Time.unscaledTime + Mathf.Max(1f, delay);
        }

        public void PlaySettings(bool opening)
        {
            settingsOpen = opening;
            if (!opening) ScheduleBell();
            chime.Stop();
            chime.volume = Gain;
            chime.PlayOneShot(highBell, highBellLevel);
        }

        public void PlayDeparture()
        {
            // The persistent effects pool lets the bell ring across the scene change.
            chime.Stop();
            AudioManager.Instance?.PlaySfx(lowBell, lowBellLevel);
        }

        public bool PlayFarewell()
        {
            if (!lowBell || lowBellLevel * Gain <= 0f) return false;
            chime.Stop();
            chime.volume = Gain;
            chime.PlayOneShot(lowBell, lowBellLevel);
            return true;
        }

        public IEnumerator FinishFarewell(Action quit)
        {
            yield return new WaitForSecondsRealtime(.45f);
            for (float t = 0; t < .55f; t += Time.unscaledDeltaTime)
            {
                bellFade = 1f - t / .55f;
                yield return null;
            }
            chime.Stop();
            quit();
        }
    }
}
