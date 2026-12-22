using System.Collections.Generic;
using UnityEngine;

namespace Doodle.Farm
{
    public class FarmGrid : MonoBehaviour
    {
        public List<FarmPlot> plots = new List<FarmPlot>();

        private void Start()
        {
            // Seed a rich starting clearing so the player can immediately test all commands:
            // 2 dry planted plots (for Droplet to water on command),
            // 2 tilled plots (for Sproutling to plant on command),
            // 2 ripe Sunberry plots (for Sproutling or player to harvest on command).
            if (plots.Count >= 6)
            {
                plots[0].InitializeState(PlotState.Planted);
                plots[1].InitializeState(PlotState.Planted);
                plots[2].InitializeState(PlotState.Tilled);
                plots[3].InitializeState(PlotState.Tilled);
                plots[4].InitializeState(PlotState.Mature);
                plots[5].InitializeState(PlotState.Mature);
            }
        }

        public FarmPlot GetNearestPlot(Vector3 worldPos, float maxRange)
        {
            FarmPlot best = null;
            float bestSqr = maxRange * maxRange;

            for (int i = 0; i < plots.Count; i++)
            {
                FarmPlot plot = plots[i];
                if (plot == null) continue;
                Vector3 delta = plot.transform.position - worldPos;
                delta.y = 0f;
                float sqr = delta.sqrMagnitude;
                if (sqr <= bestSqr)
                {
                    bestSqr = sqr;
                    best = plot;
                }
            }

            return best;
        }

        public int CountPlotsInState(PlotState state)
        {
            int count = 0;
            for (int i = 0; i < plots.Count; i++)
            {
                if (plots[i] != null && plots[i].State == state)
                {
                    count++;
                }
            }
            return count;
        }
    }
}
