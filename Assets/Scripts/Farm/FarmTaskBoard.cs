using System;
using UnityEngine;
using Doodle.Characters;

namespace Doodle.Farm
{
    /// <summary>
    /// Coordinates creature target reservation across watering, planting, and harvesting jobs
    /// so two creatures never target the same plot simultaneously.
    /// </summary>
    public class FarmTaskBoard : MonoBehaviour
    {
        public FarmGrid farmGrid;

        public bool TryClaimWateringTask(CreatureWorker worker, Vector3 fromPosition, out FarmPlot claimedPlot)
        {
            return TryClaimMatching(worker, fromPosition, p => p.NeedsWatering, out claimedPlot);
        }

        public bool TryClaimPlantingTask(CreatureWorker worker, Vector3 fromPosition, out FarmPlot claimedPlot)
        {
            // Prefer already-tilled plots first; fall back to empty plots so planting orders always feel responsive
            if (TryClaimMatching(worker, fromPosition, p => p.NeedsPlanting, out claimedPlot))
                return true;
            return TryClaimMatching(worker, fromPosition, p => p.CanTillAndPlant, out claimedPlot);
        }

        public bool TryClaimHarvestingTask(CreatureWorker worker, Vector3 fromPosition, out FarmPlot claimedPlot)
        {
            return TryClaimMatching(worker, fromPosition, p => p.NeedsHarvesting, out claimedPlot);
        }

        private bool TryClaimMatching(CreatureWorker worker, Vector3 fromPosition, Func<FarmPlot, bool> predicate, out FarmPlot claimedPlot)
        {
            claimedPlot = null;
            if (farmGrid == null || worker == null) return false;

            FarmPlot best = null;
            float bestDistSqr = float.MaxValue;

            for (int i = 0; i < farmGrid.plots.Count; i++)
            {
                FarmPlot plot = farmGrid.plots[i];
                if (plot == null || plot.IsReserved || !predicate(plot)) continue;

                float distSqr = (plot.transform.position - fromPosition).sqrMagnitude;
                if (distSqr < bestDistSqr)
                {
                    bestDistSqr = distSqr;
                    best = plot;
                }
            }

            if (best != null && best.TryReserve(worker))
            {
                claimedPlot = best;
                return true;
            }

            return false;
        }

        public void ReleaseAllFor(CreatureWorker worker)
        {
            if (farmGrid == null || worker == null) return;
            for (int i = 0; i < farmGrid.plots.Count; i++)
            {
                farmGrid.plots[i]?.ReleaseReservation(worker);
            }
        }
    }
}
