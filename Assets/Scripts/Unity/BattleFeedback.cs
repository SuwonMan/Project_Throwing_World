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
        // 내구도 바 뒤에 깔리는 어두운 틀입니다. 틀이 있어야 줄어든 만큼이 눈에 보입니다.
        [SerializeField] private Color trackColor = new Color(0.1f, 0.1f, 0.1f, 0.85f);
        [SerializeField] private float barHeight = 14f;
        [SerializeField] private float trackPadding = 4f;
        private Image track;
        private bool displayingNumber;

        internal void ShowBar(float fraction)
        {
            transform.localPosition = Vector3.up * barOffset;
            number.enabled = false;
            var rect = bar.rectTransform;
            float width = rect.sizeDelta.x;
            EnsureTrack(width);
            track.enabled = true;
            bar.enabled = true;
            // 왼쪽 끝을 기준으로 줄어들게 해서 남은 비율을 한눈에 볼 수 있게 합니다.
            rect.pivot = new Vector2(0f, 0.5f);
            rect.sizeDelta = new Vector2(width, barHeight);
            rect.anchoredPosition = new Vector2(-width * 0.5f, 0f);
            rect.localScale = new Vector3(Mathf.Clamp01(fraction), 1, 1);
        }

        private void EnsureTrack(float width)
        {
            if (track != null) return;
            var go = new GameObject("DurabilityTrack", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(transform, false);
            go.transform.SetAsFirstSibling();
            track = go.GetComponent<Image>();
            track.color = trackColor;
            track.raycastTarget = false;
            track.rectTransform.sizeDelta = new Vector2(width + trackPadding * 2f, barHeight + trackPadding * 2f);
        }

        internal void ShowDamage(float amount, BattleManager session)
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

        private IEnumerator Animate(BattleManager session, float height)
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
