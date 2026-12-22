using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Doodle.Core;

namespace Doodle.AI
{
    /// <summary>
    /// Cozy billboarded world-space speech bubble floating above a creature's head.
    /// Pops in with Ease.OutBack and fades cleanly after a duration.
    /// </summary>
    public class CreatureSpeechBubble : MonoBehaviour
    {
        public Canvas worldCanvas;
        public RectTransform bubbleRect;
        public Image backgroundImage;
        public TextMeshProUGUI speakerLabel;
        public TextMeshProUGUI messageText;
        public float hoverHeight = 1.95f;

        private Coroutine _displayRoutine;
        private Vector3 _baseScale = Vector3.one;

        public bool IsShowing => bubbleRect != null && bubbleRect.gameObject.activeSelf;
        public string CurrentText => messageText != null ? messageText.text : string.Empty;

        private void Awake()
        {
            if (bubbleRect != null)
            {
                _baseScale = bubbleRect.localScale;
                bubbleRect.gameObject.SetActive(false);
            }
        }

        private void LateUpdate()
        {
            if (Camera.main == null) return;
            transform.forward = Camera.main.transform.forward;
            float bob = Mathf.Sin(Time.time * 2.8f) * 0.045f;
            Vector3 lp = transform.localPosition;
            transform.localPosition = new Vector3(lp.x, hoverHeight + bob, lp.z);
        }

        public void Show(string speaker, string message, bool fromLlm, float duration = 4.6f)
        {
            if (bubbleRect == null || messageText == null) return;

            if (speakerLabel != null)
            {
                speakerLabel.text = fromLlm ? $"{speaker} • Raon" : speaker;
                speakerLabel.color = fromLlm ? Palette.CreatureCrest : Palette.UiTextMuted;
            }
            messageText.text = message;
            if (backgroundImage != null)
            {
                backgroundImage.color = Palette.WithAlpha(Palette.UiCard, 0.96f);
            }

            bubbleRect.gameObject.SetActive(true);
            if (_displayRoutine != null) StopCoroutine(_displayRoutine);
            _displayRoutine = StartCoroutine(ShowRoutine(duration));
        }

        public void HideImmediate()
        {
            if (_displayRoutine != null)
            {
                StopCoroutine(_displayRoutine);
                _displayRoutine = null;
            }
            if (bubbleRect != null)
            {
                bubbleRect.localScale = _baseScale;
                bubbleRect.gameObject.SetActive(false);
            }
        }

        private IEnumerator ShowRoutine(float duration)
        {
            yield return Ease.Tween(0.22f, v =>
            {
                if (bubbleRect != null)
                {
                    bubbleRect.localScale = _baseScale * Mathf.Lerp(0.1f, 1f, v);
                }
            }, Ease.OutBack, unscaled: false);

            yield return new WaitForSeconds(duration);

            yield return Ease.Tween(0.18f, v =>
            {
                if (bubbleRect != null)
                {
                    bubbleRect.localScale = _baseScale * Mathf.Lerp(1f, 0.05f, v);
                }
            }, Ease.OutCubic, unscaled: false);

            if (bubbleRect != null)
            {
                bubbleRect.localScale = _baseScale;
                bubbleRect.gameObject.SetActive(false);
            }
            _displayRoutine = null;
        }
    }
}
