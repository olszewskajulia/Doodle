using System.Collections;
using UnityEngine;
using Doodle.Characters;
using Doodle.Core;

namespace Doodle.Farm
{
    public enum PlotState
    {
        Empty,
        Tilled,
        Planted,
        Watered,
        Mature
    }

    public class FarmPlot : MonoBehaviour
    {
        [Header("Grid Coordinates")]
        public int gridX;
        public int gridY;

        [Header("Growth Timing")]
        public float growthDuration = 7.5f;

        [Header("Visual References")]
        public Renderer soilRenderer;
        public Transform soilTransform;
        public GameObject highlightRing;
        public GameObject seedsGroup;
        public GameObject sproutGroup;
        public GameObject leafyGroup;
        public GameObject matureGroup;

        [Header("Materials")]
        public Material emptyMat;
        public Material tilledMat;
        public Material wetMat;

        public PlotState State { get; private set; } = PlotState.Empty;
        public float GrowthProgress { get; private set; }
        public CreatureWorker ReservedBy { get; private set; }
        public bool IsReserved => ReservedBy != null;
        public bool NeedsWatering => State == PlotState.Planted;
        public bool NeedsPlanting => State == PlotState.Tilled;
        public bool CanTillAndPlant => State == PlotState.Empty || State == PlotState.Tilled;
        public bool NeedsHarvesting => State == PlotState.Mature;

        private Vector3 _soilBaseScale = Vector3.one;
        private Vector3 _cropBaseScale = Vector3.one;
        private Coroutine _popRoutine;

        private void Awake()
        {
            if (soilTransform != null)
            {
                _soilBaseScale = soilTransform.localScale;
            }
            if (matureGroup != null)
            {
                _cropBaseScale = matureGroup.transform.localScale;
            }
            SetHighlighted(false);
            RefreshVisuals();
        }

        private void Update()
        {
            if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
            {
                return;
            }

            if (State == PlotState.Watered)
            {
                GrowthProgress += Time.deltaTime / Mathf.Max(0.5f, growthDuration);
                if (GrowthProgress >= 1f)
                {
                    GrowthProgress = 1f;
                    State = PlotState.Mature;
                    RefreshVisuals();
                    PlayPop(matureGroup != null ? matureGroup.transform : soilTransform);
                    if (GameManager.Instance != null && GameManager.Instance.cozyVfx != null)
                    {
                        GameManager.Instance.cozyVfx.PlayHarvestBurst(transform.position + Vector3.up * 0.45f);
                    }
                }
                else
                {
                    UpdateGrowthStageVisual();
                }
            }
            else if (State == PlotState.Mature && matureGroup != null)
            {
                float gentlePulse = 1f + Mathf.Sin(Time.time * 3.1f + gridX + gridY) * 0.045f;
                matureGroup.transform.localScale = _cropBaseScale * gentlePulse;
            }
        }

        public void InitializeState(PlotState initialState)
        {
            State = initialState;
            GrowthProgress = initialState == PlotState.Mature ? 1f : 0f;
            ReservedBy = null;
            RefreshVisuals();
        }

        public bool TryReserve(CreatureWorker worker)
        {
            if (worker == null) return false;
            if (ReservedBy != null && ReservedBy != worker) return false;
            ReservedBy = worker;
            return true;
        }

        public void ReleaseReservation(CreatureWorker worker)
        {
            if (ReservedBy == worker)
            {
                ReservedBy = null;
            }
        }

        public void SetHighlighted(bool highlighted)
        {
            if (highlightRing != null && highlightRing.activeSelf != highlighted)
            {
                highlightRing.SetActive(highlighted);
            }
        }

        public bool InteractByPlayer()
        {
            switch (State)
            {
                case PlotState.Empty:
                    return Till();
                case PlotState.Tilled:
                    return Plant();
                case PlotState.Planted:
                    return Water(byCreature: false);
                case PlotState.Mature:
                    return Harvest();
                default:
                    return false;
            }
        }

        public bool Till()
        {
            if (State != PlotState.Empty) return false;
            State = PlotState.Tilled;
            GrowthProgress = 0f;
            RefreshVisuals();
            PlayPop(soilTransform);
            if (GameManager.Instance != null)
            {
                GameManager.Instance.cozyVfx?.PlaySoilBurst(transform.position + Vector3.up * 0.15f);
                GameManager.Instance.cozyAudio?.PlayTill(transform.position);
            }
            return true;
        }

        public bool Plant(bool byCreature = false)
        {
            if (State == PlotState.Empty && byCreature)
            {
                State = PlotState.Tilled;
            }
            if (State != PlotState.Tilled) return false;
            State = PlotState.Planted;
            GrowthProgress = 0f;
            ReservedBy = null;
            RefreshVisuals();
            PlayPop(seedsGroup != null ? seedsGroup.transform : soilTransform);
            if (GameManager.Instance != null)
            {
                GameManager.Instance.cozyVfx?.PlaySoilBurst(transform.position + Vector3.up * 0.2f);
                GameManager.Instance.cozyAudio?.PlayPlant(transform.position);
                if (byCreature)
                {
                    GameManager.Instance.NotifyCreaturePlanted(transform.position);
                }
            }
            return true;
        }

        public bool Water(bool byCreature)
        {
            if (State != PlotState.Planted) return false;
            State = PlotState.Watered;
            GrowthProgress = 0.05f;
            ReservedBy = null;
            RefreshVisuals();
            PlayPop(soilTransform);

            if (GameManager.Instance != null)
            {
                GameManager.Instance.cozyVfx?.PlayWaterSplash(transform.position + Vector3.up * 0.35f);
                GameManager.Instance.cozyAudio?.PlayWater(transform.position);
                if (byCreature)
                {
                    GameManager.Instance.NotifyCreatureWatered(transform.position);
                }
            }
            return true;
        }

        public bool Harvest(bool byCreature = false)
        {
            if (State != PlotState.Mature) return false;
            State = PlotState.Tilled;
            GrowthProgress = 0f;
            ReservedBy = null;
            RefreshVisuals();
            PlayPop(soilTransform);

            if (GameManager.Instance != null)
            {
                GameManager.Instance.cozyVfx?.PlayHarvestBurst(transform.position + Vector3.up * 0.45f);
                GameManager.Instance.cozyAudio?.PlayHarvest(transform.position);
                if (!byCreature)
                {
                    GameManager.Instance.cameraOrbit?.TriggerImpulse(0.08f);
                    GameManager.Instance.AddCarriedCrop(1, transform.position);
                }
                else
                {
                    GameManager.Instance.NotifyCreatureHarvested(transform.position);
                }
            }
            return true;
        }

        public string GetActionHint()
        {
            switch (State)
            {
                case PlotState.Empty:
                    return "[E / Click] Till soil";
                case PlotState.Tilled:
                    return "[E / Click] Plant Sunberry seeds";
                case PlotState.Planted:
                    return IsReserved
                        ? "Droplet is coming to water! ([E] water manually)"
                        : "[E / Click] Water (or let Droplet help)";
                case PlotState.Watered:
                    int pct = Mathf.RoundToInt(GrowthProgress * 100f);
                    return $"Sunberry growing... ({pct}%)";
                case PlotState.Mature:
                    return "[E / Click] Harvest ripe Sunberry!";
                default:
                    return string.Empty;
            }
        }

        private void RefreshVisuals()
        {
            if (soilRenderer != null)
            {
                switch (State)
                {
                    case PlotState.Empty:
                        if (emptyMat != null) soilRenderer.sharedMaterial = emptyMat;
                        break;
                    case PlotState.Tilled:
                    case PlotState.Planted:
                        if (tilledMat != null) soilRenderer.sharedMaterial = tilledMat;
                        break;
                    case PlotState.Watered:
                    case PlotState.Mature:
                        if (wetMat != null) soilRenderer.sharedMaterial = wetMat;
                        break;
                }
            }

            if (seedsGroup != null) seedsGroup.SetActive(State == PlotState.Planted);
            if (sproutGroup != null) sproutGroup.SetActive(false);
            if (leafyGroup != null) leafyGroup.SetActive(false);
            if (matureGroup != null) matureGroup.SetActive(State == PlotState.Mature);

            if (State == PlotState.Watered)
            {
                UpdateGrowthStageVisual();
            }
        }

        private void UpdateGrowthStageVisual()
        {
            bool showSprout = GrowthProgress < 0.52f;
            if (sproutGroup != null)
            {
                sproutGroup.SetActive(showSprout);
                if (showSprout)
                {
                    float s = Mathf.Lerp(0.55f, 1.15f, GrowthProgress / 0.52f);
                    sproutGroup.transform.localScale = Vector3.one * s;
                }
            }
            if (leafyGroup != null)
            {
                leafyGroup.SetActive(!showSprout);
                if (!showSprout)
                {
                    float s = Mathf.Lerp(0.75f, 1.15f, (GrowthProgress - 0.52f) / 0.48f);
                    leafyGroup.transform.localScale = Vector3.one * s;
                }
            }
        }

        private void PlayPop(Transform target)
        {
            if (target == null) return;
            if (_popRoutine != null)
            {
                StopCoroutine(_popRoutine);
                if (soilTransform != null) soilTransform.localScale = _soilBaseScale;
            }
            Vector3 baseScale = target == soilTransform ? _soilBaseScale : Vector3.one;
            _popRoutine = StartCoroutine(PopRoutine(target, baseScale));
        }

        private IEnumerator PopRoutine(Transform target, Vector3 baseScale)
        {
            yield return Ease.Tween(0.18f, v =>
            {
                if (target == null) return;
                float s = Mathf.Lerp(1f, 1.16f, Mathf.Sin(v * Mathf.PI));
                target.localScale = new Vector3(baseScale.x * s, baseScale.y * (1f + (s - 1f) * 1.4f), baseScale.z * s);
            }, Ease.OutBack, unscaled: false);

            if (target != null)
            {
                target.localScale = baseScale;
            }
            _popRoutine = null;
        }
    }
}
