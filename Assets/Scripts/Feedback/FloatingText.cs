using System;
using System.Collections;
using TMPro;
using UnityEngine;
using Doodle.Core;

namespace Doodle.Feedback
{
    public class FloatingText : MonoBehaviour
    {
        private TextMeshPro _tmp;
        private Coroutine _routine;

        private void EnsureText()
        {
            if (_tmp != null) return;
            _tmp = gameObject.AddComponent<TextMeshPro>();
            _tmp.alignment = TextAlignmentOptions.Center;
            _tmp.fontSize = 5.4f;
            _tmp.fontStyle = FontStyles.Bold;
            _tmp.characterSpacing = 2.5f;
            _tmp.outlineWidth = 0.26f;
            _tmp.outlineColor = Palette.UiTextDark;
            _tmp.sortingOrder = 50;
        }

        public void Show(string message, Vector3 startPos, Color tint, Action<FloatingText> onComplete)
        {
            EnsureText();
            gameObject.SetActive(true);
            transform.position = startPos;
            _tmp.text = message;
            _tmp.color = tint;

            if (_routine != null) StopCoroutine(_routine);
            _routine = StartCoroutine(AnimateRoutine(startPos, tint, onComplete));
        }

        private IEnumerator AnimateRoutine(Vector3 startPos, Color tint, Action<FloatingText> onComplete)
        {
            Vector3 endPos = startPos + Vector3.up * 0.95f;
            yield return Ease.Tween(0.72f, v =>
            {
                transform.position = Vector3.Lerp(startPos, endPos, v);
                if (Camera.main != null)
                {
                    transform.forward = Camera.main.transform.forward;
                }
                float alpha = v < 0.6f ? 1f : Mathf.Lerp(1f, 0f, (v - 0.6f) / 0.4f);
                _tmp.color = Palette.WithAlpha(tint, alpha);
            }, Ease.OutCubic, unscaled: false);

            _routine = null;
            onComplete?.Invoke(this);
        }
    }
}
