using UnityEngine;
using Doodle.Characters;

namespace Doodle.Farm
{
    /// <summary>
    /// Coordinates creature target reservation so two creatures never target the same plot.
    /// </summary>
    public class FarmTaskBoard : MonoBehaviour
    {
        public FarmGrid farmGrid;

        public bool TryClaimWateringTask(CreatureWorker worker, Vector3 fromPosition, out FarmPlot claimedPlot)
        {
            claimedPlot = null;
            if (farmGrid == null || worker == null) return false;

            FarmPlot best = null;
            float bestDistSqr = float.MaxValue;

            for (int i = 0; i < farmGrid.plots.Count; i++)
            {
                FarmPlot plot = farmGrid.plots[i];
                if (plot == null || !plot.NeedsWatering || plot.IsReserved) continue;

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
