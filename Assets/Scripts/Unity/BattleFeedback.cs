using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    public sealed class BattleFeedback : MonoBehaviour
    {
        [SerializeField] private Image bar;
        [SerializeField] private Text number;
        [SerializeField] private float barOffset = -0.65f;
        [SerializeField] private float rise = 0.8f;
        [SerializeField, Min(0.01f)] private float duration = 0.65f;
        [SerializeField] private float heightSpacing = 0.25f;
        private bool displayingNumber;

        internal void ShowBar(float fraction)
        {
            transform.localPosition = Vector3.up * barOffset;
            number.enabled = false;
            bar.enabled = true;
            bar.rectTransform.localScale = new Vector3(fraction, 1, 1);
        }

        internal void ShowDamage(float amount, BattleSessionInitializer session)
        {
            int count = 0;
            foreach (Transform child in transform.parent)
                if (child.TryGetComponent<BattleFeedback>(out var effect) && effect.displayingNumber) count++;
            displayingNumber = true;
            bar.enabled = false;
            number.enabled = true;
            number.text = Math.Round(amount, MidpointRounding.AwayFromZero).ToString("0");
            StartCoroutine(Animate(session, 2.3f + count * heightSpacing));
        }

        private IEnumerator Animate(BattleSessionInitializer session, float height)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                float progress = elapsed / duration;
                transform.localPosition = Vector3.up * (height + rise * progress);
                number.color = new Color(1, 1, 1, 1 - progress);
                yield return null;
                if (!session.EffectsPaused) elapsed += Time.deltaTime;
            }
            Destroy(gameObject);
        }
    }
}
