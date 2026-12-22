using System.Collections;
using UnityEngine;
using Doodle.Characters;
using Doodle.Core;

namespace Doodle.Farm
{
    public class StorageChest : MonoBehaviour
    {
        public float interactRange = 2.65f;
        public Transform lidPivot;
        public GameObject highlightRing;
        public Transform storedPileRoot;

        private Coroutine _lidRoutine;
        private Vector3 _baseScale = Vector3.one;

        private void Awake()
        {
            _baseScale = transform.localScale;
            SetHighlighted(false);
            RefreshStoredPile(0);
        }

        public void SetHighlighted(bool active)
        {
            if (highlightRing != null && highlightRing.activeSelf != active)
            {
                highlightRing.SetActive(active);
            }
        }

        public bool IsInRange(Vector3 pos)
        {
            Vector3 d = transform.position - pos;
            d.y = 0f;
            return d.sqrMagnitude <= interactRange * interactRange;
        }

        public bool DepositFromPlayer(PlayerController player)
        {
            if (GameManager.Instance == null || player == null) return false;
            int count = GameManager.Instance.TakeAllCarriedCrops();
            if (count <= 0) return false;

            DepositCount(count);
            return true;
        }

        public void DepositFromCreature(int count)
        {
            if (GameManager.Instance == null || count <= 0) return;
            DepositCount(count);
        }

        private void DepositCount(int count)
        {
            GameManager.Instance.AddStoredCrops(count, transform.position);
            RefreshStoredPile(GameManager.Instance.StoredCrops);
            if (_lidRoutine != null) StopCoroutine(_lidRoutine);
            _lidRoutine = StartCoroutine(OpenLidPopRoutine());
        }

        public void RefreshStoredPile(int storedCount)
        {
            if (storedPileRoot == null) return;
            for (int i = 0; i < storedPileRoot.childCount; i++)
            {
                storedPileRoot.GetChild(i).gameObject.SetActive(i < storedCount);
            }
        }

        private IEnumerator OpenLidPopRoutine()
        {
            yield return Ease.Tween(0.22f, v =>
            {
                if (lidPivot != null)
                {
                    lidPivot.localRotation = Quaternion.Euler(-52f * v, 0f, 0f);
                }
                float pop = 1f + 0.14f * Mathf.Sin(v * Mathf.PI);
                transform.localScale = _baseScale * pop;
            }, Ease.OutBack, unscaled: false);

            yield return new WaitForSeconds(0.18f);

            yield return Ease.Tween(0.20f, v =>
            {
                if (lidPivot != null)
                {
                    lidPivot.localRotation = Quaternion.Euler(-52f * (1f - v), 0f, 0f);
                }
            }, Ease.OutCubic, unscaled: false);

            transform.localScale = _baseScale;
            if (lidPivot != null) lidPivot.localRotation = Quaternion.identity;
            _lidRoutine = null;
        }
    }
}
