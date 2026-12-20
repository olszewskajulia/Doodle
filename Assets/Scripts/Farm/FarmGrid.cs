using System.Collections.Generic;
using UnityEngine;

namespace Doodle.Farm
{
    public class FarmGrid : MonoBehaviour
    {
        public List<FarmPlot> plots = new List<FarmPlot>();

        private void Start()
        {
            // Seed a living starting clearing: 2 dry planted plots (so Kropliki spring into action immediately),
            // 1 tilled plot ready to sow, and 1 watered sprout already growing.
            if (plots.Count >= 4)
            {
                plots[0].InitializeState(PlotState.Planted);
                plots[1].InitializeState(PlotState.Planted);
                plots[2].InitializeState(PlotState.Tilled);
                plots[3].InitializeState(PlotState.Watered);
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
